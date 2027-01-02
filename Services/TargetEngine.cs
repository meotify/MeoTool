using System.Collections.Concurrent;
using System.Numerics;
using FromCam.Core;
using FromCam.Memory;

namespace FromCam.Services;

public readonly record struct ResistReading(string Name, string ColorHex, float Current, float Max, bool IsFloat, bool IsImmune);

public sealed class TargetTelemetry
{
    public bool HasTarget { get; init; }
    public nint TargetAddress { get; init; }
    public int Hp { get; init; }
    public int MaxHp { get; init; }
    public string PoiseLabel { get; init; } = "POISE";
    public float Poise { get; init; }
    public float MaxPoise { get; init; }
    public float PoiseTimer { get; init; }
    public bool HasPoiseTimer { get; init; }
    public float Speed { get; init; } = 1.0f;
    public int LastAct { get; init; }
    public int ForceAct { get; init; }
    public bool IsAiDisabled { get; init; }
    public bool IsNoAttack { get; init; }
    public bool IsLookAtDisabled { get; init; }
    public ResistReading[] Resists { get; init; } = [];
}

public sealed class TargetEngine
{
    private readonly MemoryClient _memory;
    private GameProfile _profile = GameProfile.EldenRing;
    private ResolvedAddresses _addresses = new();

    private static readonly byte[] Ds2SetCurrentActOrigBytes =
        [0x83, 0x89, 0x50, 0x03, 0x00, 0x00, 0x01, 0x89, 0x91, 0x5C, 0x03, 0x00, 0x00, 0xC3];
    private static readonly byte[] Ds2DisableAiOrigBytes =
        [0x48, 0x8B, 0xD7, 0x48, 0x8B, 0xCB];
    private static readonly int[] Ds2ChrAiOffsets = [0xE8, 0x18, 0x20];
    private const int Ds2MaxDisabledAi = 20;

    private nint _lockedTargetCave;
    private nint _lockedTargetPtrAddr;
    private nint _dsrLastTarget;
    private nint _ds2ActCave;
    private nint _ds2RepeatFlagAddr;
    private nint _ds2LastActAddr;
    private nint _ds2NoAttackFlagAddr;
    private bool _ds2NoAttackEnabled;
    private nint _ds2DisableAiCave;
    private nint _ds2DisableAiCountAddr;
    private nint _ds2DisableAiListAddr;
    private readonly record struct FrozenTargetState(Vector3 Pos, byte[]? Orientation32, float? YawRad = null);
    private readonly List<nint> _ds2DisabledAiList = new();
    private readonly ConcurrentDictionary<nint, FrozenTargetState> _frozenTargets = new();
    private readonly HashSet<nint> _frozenAddedAi = new();
    private readonly HashSet<nint> _frozenAddedNoMove = new();
    private readonly HashSet<nint> _frozenAddedNoGravity = new();
    private readonly HashSet<nint> _frozenAddedDisableLookAt = new();
    private readonly HashSet<nint> _ds3AiDisabledTargets = new();
    private readonly HashSet<nint> _ds3NoAttackTargets = new();
    private readonly List<nint> _bbLookAtDisabledList = new();
    private nint _bbLookAtCave;
    private byte[]? _origBbLookAt;
    private const long BbLookAtHookRva = 0x1A1B613L;
    private const int BbMaxDisabledLookAt = 16;
    private readonly List<nint> _ds2LookAtDisabledList = new();
    private nint _ds2LookAtCave;
    private byte[]? _origDs2LookAt;
    private readonly object _freezeSync = new();
    private int _freezePinLoopRunning;
    private long _sekiroPulseVersion;
    private long _ds3NoMovePulseVersion;
    private int _targetStepping;
    private volatile nint _steppingTargetPtr;
    private byte[]? _origLockedTarget;
    private byte[]? _origDs2Act;
    private byte[]? _origDs2DisableAi;
    private readonly Dictionary<nint, float> _ds2SavedGravityScale = [];

    private int _frozenHp = -1;
    private nint _frozenHpTarget;
    private int _loopActId;
    private nint _loopActTarget;

    public bool IsTargetHookEnabled { get; private set; }
    public bool IsFreezeHpEnabled { get; private set; }
    public bool IsRepeatLastActEnabled { get; private set; }
    public int LoopActId => _loopActId;
    public bool IsCurrentTargetFrozen => GetTargetPtr() is var t && t != 0 && _frozenTargets.ContainsKey(t);
    public bool HasFrozenTargets => !_frozenTargets.IsEmpty;
    public event Action? FrozenTargetsChanged;

    public bool SupportsTargetHook =>
        (_profile.Id == "ds3" || _profile.IsBbPortEngine)
            ? (_addresses.LockTgtMan != 0 && _addresses.WorldChrMan != 0)
            : (_profile.Target?.LockedTargetHookPattern != null && _addresses.LockedTargetHook != 0);
    public bool SupportsAiControl => _profile.Target != null && (_profile.Target.DisableAiOffsets.Length > 0 || _profile.Target.Ds2DisableTargetAiPattern != null);
    public bool SupportsNoAttack => _profile.Target != null && (_profile.Target.NoAttackOffsets.Length > 0 || _profile.Target.Ds2SetCurrentActPattern != null);
    public bool SupportsDisableLookAt =>
        _profile.Id == GameProfile.DarkSouls3.Id ||
        _profile.Id == GameProfile.Sekiro.Id ||
        _profile.Id == GameProfile.EldenRing.Id ||
        _profile.Id == GameProfile.Nightreign.Id ||
        _profile.IsBbPortEngine ||
        (_profile.IsDs2Engine && _addresses.Ds2EnemyLookAtUpdateHook != 0);
    public bool SupportsActionControl => _profile.Target != null && (_profile.Target.AiThinkOffsets.Length > 0 || _profile.Target.Ds2SetCurrentActPattern != null);
    public bool SupportsSpeed => _profile.Target != null && _profile.Target.SpeedOffsets.Length > 0;
    public bool SupportsTransform =>
        _profile.Id == GameProfile.EldenRing.Id ||
        _profile.Id == GameProfile.Nightreign.Id ||
        _profile.Id == GameProfile.Sekiro.Id ||
        _profile.Id == GameProfile.DarkSouls3.Id ||
        _profile.Id == GameProfile.DarkSoulsRemastered.Id ||
        _profile.IsBbPortEngine ||
        _profile.IsDs2Engine;

    private bool UsesDs3StyleBehaviorFlags =>
        _profile.Id == GameProfile.DarkSouls3.Id ||
        _profile.Id == GameProfile.Sekiro.Id ||
        _profile.Id == GameProfile.EldenRing.Id ||
        _profile.Id == GameProfile.Nightreign.Id;

    private byte BehaviorNoAttackBit =>
        (_profile.Id == GameProfile.EldenRing.Id || _profile.Id == GameProfile.Nightreign.Id) ? (byte)0x10 : (byte)0x40;

    private byte BehaviorNoMoveBit =>
        (_profile.Id == GameProfile.EldenRing.Id || _profile.Id == GameProfile.Nightreign.Id) ? (byte)0x20 : (byte)0x80;

    private int EulerYawOffset =>
        (_profile.Id == GameProfile.Sekiro.Id || _profile.Id == GameProfile.DarkSouls3.Id) ? 0x74 :
        _profile.Id == GameProfile.DarkSoulsRemastered.Id ? 0x04 :
        _profile.IsBbPortEngine ? 0x1D4 : -1;

    public TargetEngine(MemoryClient memory)
    {
        _memory = memory;
    }

    public void SetProfile(GameProfile profile) => _profile = profile;

    public void Configure(GameProfile profile, ResolvedAddresses addresses)
    {
        _profile = profile;
        _addresses = addresses;

        if (_addresses.LockedTargetHook != 0 && _profile.Target != null && _profile.Target.LockedTargetOrigBytes.Length >= 5)
        {
            var cur = _memory.ReadBytes(_addresses.LockedTargetHook, _profile.Target.LockedTargetOrigBytes.Length);
            _origLockedTarget = cur.Length > 0 && cur[0] != 0xE9 ? cur : _profile.Target.LockedTargetOrigBytes;
        }
        if (_addresses.Ds2SetCurrentActHook != 0)
        {
            var cur = _memory.ReadBytes(_addresses.Ds2SetCurrentActHook, 14);
            _origDs2Act = cur.Length == 14 && cur[0] != 0xE9 ? cur : Ds2SetCurrentActOrigBytes;
        }
        if (_addresses.Ds2DisableTargetAiHook != 0)
        {
            var cur = _memory.ReadBytes(_addresses.Ds2DisableTargetAiHook, 6);
            _origDs2DisableAi = cur.Length == 6 && cur[0] != 0xE9 ? cur : Ds2DisableAiOrigBytes;
        }
    }

    public void ResetState()
    {
        _lockedTargetCave = 0;
        _lockedTargetPtrAddr = 0;
        _dsrLastTarget = 0;
        if (_bbLookAtDisabledList.Count > 0)
        {
            _bbLookAtDisabledList.Clear();
            SyncBbDisabledLookAtList();
        }
        if (_ds2LookAtDisabledList.Count > 0)
        {
            _ds2LookAtDisabledList.Clear();
            SyncDs2DisabledLookAtList();
        }
        _ds2ActCave = 0;
        _ds2RepeatFlagAddr = 0;
        _ds2LastActAddr = 0;
        _ds2NoAttackFlagAddr = 0;
        _ds2NoAttackEnabled = false;
        _ds2DisableAiCave = 0;
        _ds2DisableAiCountAddr = 0;
        _ds2DisableAiListAddr = 0;
        _ds2DisabledAiList.Clear();
        _frozenTargets.Clear();
        _frozenAddedAi.Clear();
        _frozenAddedNoMove.Clear();
        _frozenAddedNoGravity.Clear();
        _frozenAddedDisableLookAt.Clear();
        _ds3AiDisabledTargets.Clear();
        _ds3NoAttackTargets.Clear();
        _bbLookAtDisabledList.Clear();
        _bbLookAtCave = 0;
        _origBbLookAt = null;
        _ds2LookAtDisabledList.Clear();
        _ds2LookAtCave = 0;
        _origDs2LookAt = null;
        Interlocked.Exchange(ref _targetStepping, 0);
        _steppingTargetPtr = 0;
        _origLockedTarget = null;
        _origDs2Act = null;
        _origDs2DisableAi = null;
        IsTargetHookEnabled = false;
        IsFreezeHpEnabled = false;
        IsRepeatLastActEnabled = false;
        _frozenHp = -1;
        _frozenHpTarget = 0;
        _loopActId = 0;
        _loopActTarget = 0;
    }

    public void OnWorldUnloaded()
    {
        lock (_freezeSync)
        {
            var frozenNoMoveCopy = _frozenAddedNoMove.ToArray();
            _frozenTargets.Clear();
            _frozenAddedAi.Clear();
            _frozenAddedNoMove.Clear();
            _frozenAddedDisableLookAt.Clear();
            _frozenAddedNoGravity.Clear();
            _ds2SavedGravityScale.Clear();
            if (_memory.IsAttached && UsesDs3StyleBehaviorFlags)
            {
                foreach (nint t in frozenNoMoveCopy)
                    SyncDs3ChrBehaviorFlags(t);
            }
            Interlocked.Exchange(ref _targetStepping, 0);
            _steppingTargetPtr = 0;
        }
        IsFreezeHpEnabled = false;
        _frozenHp = -1;
        _frozenHpTarget = 0;
        _dsrLastTarget = 0;
        if (_bbLookAtDisabledList.Count > 0)
        {
            _bbLookAtDisabledList.Clear();
            SyncBbDisabledLookAtList();
        }
        if (_ds2LookAtDisabledList.Count > 0)
        {
            _ds2LookAtDisabledList.Clear();
            SyncDs2DisabledLookAtList();
        }
        if (_memory.IsAttached && _lockedTargetPtrAddr != 0)
            _memory.Write<nint>(_lockedTargetPtrAddr, 0);
        FrozenTargetsChanged?.Invoke();
    }

    public void Cleanup()
    {
        if (!_memory.IsAttached)
        {
            ResetState();
            return;
        }

        if (IsRepeatLastActEnabled || _loopActId > 0)
            ClearActionOverrides();
        UnfreezeAllTargets();

        UninstallBbLookAtHook();
        UninstallDs2LookAtHook();
        UninstallDs2DisableAiHook();
        UninstallDs2ActHook();
        UninstallLockedTargetHook();
        ResetState();
    }

    public void ToggleTargetHook(bool enable)
    {
        if (!_memory.IsAttached || _profile.Target == null || !SupportsTargetHook) return;
        if (enable)
        {
            if (InstallLockedTargetHook())
            {
                IsTargetHookEnabled = true;
                if (_profile.IsDs2Engine && _addresses.Ds2SetCurrentActHook != 0)
                    InstallDs2ActHook();
            }
        }
        else
        {
            if (IsRepeatLastActEnabled || _loopActId > 0)
                ClearActionOverrides();
            UnfreezeAllTargets();
            IsFreezeHpEnabled = false;
            _frozenHp = -1;
            _frozenHpTarget = 0;
            _dsrLastTarget = 0;
            UninstallBbLookAtHook();
            UninstallDs2DisableAiHook();
            UninstallDs2ActHook();
            UninstallLockedTargetHook();
            IsTargetHookEnabled = false;
        }
    }

    public nint GetTargetPtr()
    {
        if (!_memory.IsAttached || !IsTargetHookEnabled) return 0;

        nint ptr;
        if (_profile.Id == "dsr")
        {
            nint live = ReadDsrLockedTarget();
            if (live >= 0x10000) _dsrLastTarget = live;
            ptr = _dsrLastTarget;
        }
        else if (_profile.Id == "ds3" || _profile.IsBbPortEngine)
        {
            nint live = ReadDs3LockedTarget();
            if (live >= 0x10000) _dsrLastTarget = live;
            ptr = _dsrLastTarget;
        }
        else
        {
            if (_lockedTargetPtrAddr == 0) return 0;
            ptr = _memory.Read<nint>(_lockedTargetPtrAddr);
        }

        if (ptr < 0x10000) return 0;
        // Validate pointer is still readable (avoid reading freed enemy)
        var spec = _profile.Target;
        if (spec == null || spec.MaxHpOffsets.Length == 0) return ptr;
        nint maxHpAddr = _memory.FollowFromPointer(ptr, spec.MaxHpOffsets, false);
        if (maxHpAddr == 0) return 0;
        int maxHp = _memory.Read<int>(maxHpAddr);
        return maxHp > 0 && maxHp < 10_000_000 ? ptr : 0;
    }

    public Vector3? GetTargetPosition() => GetPositionForChr(GetTargetPtr());

    public bool IsCurrentlyLockedOn()
    {
        if (!_memory.IsAttached || !IsTargetHookEnabled) return false;
        if (_profile.IsDs2Engine)
        {
            if (_addresses.WorldChrMan == 0) return false;
            nint player = _memory.FollowPointer(_addresses.WorldChrMan, _profile.PlayerInsOffset, true);
            if (player < 0x10000) return false;
            nint targetCtrl = _memory.Read<nint>(player + 0x3A0);
            if (targetCtrl < 0x10000) return false;
            return _memory.Read<byte>(targetCtrl + 0x40) != 0;
        }
        if ((_profile.Id == "ds3" || _profile.IsBbPortEngine) && _addresses.LockTgtMan != 0)
        {
            nint ltm = _memory.Read<nint>(_addresses.LockTgtMan);
            return ltm >= 0x10000 && _memory.Read<byte>(ltm + 0x2820) != 0;
        }
        if ((_profile.Id == "sekiro" || _profile.Id == "nightreign" || _profile.Id == "elden_ring") && _addresses.LockTgtMan != 0)
        {
            nint ltm = _memory.Read<nint>(_addresses.LockTgtMan);
            return ltm >= 0x10000 && _memory.Read<byte>(ltm + 0x2830) != 0;
        }
        if (_profile.Id == "dsr")
            return ReadDsrLockedTarget() >= 0x10000;
        return GetTargetPtr() != 0;
    }

    public Vector3? GetLiveLockedTargetPosition() =>
        IsCurrentlyLockedOn() ? GetTargetPosition() : null;

    public Vector3? GetPositionForChr(nint chrPtr)
    {
        if (!_memory.IsAttached || chrPtr < 0x10000) return null;
        nint phys = _profile.IsDs2Engine
            ? chrPtr
            : _profile.ChrModulesInline
                ? _memory.FollowFromPointer(chrPtr, _profile.ChrPhysicsModuleOffset, true)
                : _memory.FollowFromPointer(chrPtr, _profile.ChrModulesOffset, _profile.ChrPhysicsModuleOffset, true);
        if (phys == 0) return null;
        return _memory.Read<Vector3>(phys + _profile.ChrPhysicsCoordsOffset);
    }

    private nint ReadDs3LockedTarget()
    {
        if (_addresses.LockTgtMan == 0 || _addresses.WorldChrMan == 0) return 0;
        nint ltm = _memory.Read<nint>(_addresses.LockTgtMan);
        if (ltm < 0x10000) return 0;
        if (_memory.Read<byte>(ltm + 0x2820) == 0) return 0;

        nint node = _memory.Read<nint>(ltm + 0x08);
        for (int i = 0; i < 64 && node >= 0x10000; i++)
        {
            if ((_memory.Read<byte>(node + 0x90) & 0x20) != 0)
            {
                nint tgtInfo = _memory.Read<nint>(node + 0x88);
                if (tgtInfo < 0x10000) return 0;
                uint handle = _memory.Read<uint>(tgtInfo + 0x64);
                if ((handle & 0xF0000000u) != 0x10000000u) return 0;
                return ResolveDs3ChrHandle(handle);
            }
            node = _memory.Read<nint>(node + 0x80);
        }
        return 0;
    }

    private nint ResolveDs3ChrHandle(uint handle)
    {
        nint wcm = _memory.Read<nint>(_addresses.WorldChrMan);
        if (wcm < 0x10000) return 0;
        int setIdx = (int)((handle >> 14) & 0x3F);
        int entryIdx = (int)(handle & 0x3FFF);
        int chrSetBase = _profile.IsBbPortEngine ? 0x850 : 0x518;
        nint chrSet = _memory.Read<nint>(wcm + chrSetBase + setIdx * 8);
        if (chrSet < 0x10000) return 0;
        int count = _memory.Read<int>(chrSet);
        if (entryIdx >= count) return 0;
        nint entries = _memory.Read<nint>(chrSet + 0x08);
        if (entries < 0x10000) return 0;
        return _memory.Read<nint>(entries + entryIdx * 0x38);
    }

    private nint ReadDsrLockedTarget()
    {
        if (_addresses.LockedTargetHook == 0 || _addresses.WorldChrMan == 0) return 0;
        nint ltm = _memory.Read<nint>(_addresses.LockedTargetHook);
        if (ltm < 0x10000) return 0;
        if (_memory.Read<byte>(ltm + 0x1430) == 0) return 0;

        nint node = _memory.Read<nint>(ltm + 0x10);
        for (int i = 0; i < 64 && node >= 0x10000; i++)
        {
            byte flags = _memory.Read<byte>(node + 0x40);
            if ((flags & 0x20) != 0)
            {
                nint owner = _memory.Read<nint>(node + 0x38);
                if (owner < 0x10000) return 0;
                uint handle = _memory.Read<uint>(owner + 0x14);
                return ResolveDsrChrHandle(handle);
            }
            node = _memory.Read<nint>(node + 0x30);
        }
        return 0;
    }

    private nint ResolveDsrChrHandle(uint handle)
    {
        if (handle == 0 || handle == 0xFFFFFFFF) return 0;
        nint wcm = _memory.Read<nint>(_addresses.WorldChrMan);
        if (wcm < 0x10000) return 0;
        int setIdx = (int)((handle >> 14) & 0x3F);
        int entryIdx = (int)(handle & 0x3FFF);
        nint chrSet = _memory.Read<nint>(wcm + 0x440 + setIdx * 8);
        if (chrSet < 0x10000) return 0;
        nint entries = _memory.Read<nint>(chrSet + 0x08);
        if (entries < 0x10000) return 0;
        return _memory.Read<nint>(entries + entryIdx * 0x38);
    }

    private float FrozenSpeedValue => _profile.IsDs2Engine ? 0.00001f : 0f;

    private void PulseFrozenVisual(nint target)
    {
        if ((_profile.Id != GameProfile.Sekiro.Id && _profile.Id != GameProfile.DarkSouls3.Id && _profile.Id != GameProfile.DarkSoulsRemastered.Id && !_profile.IsBbPortEngine) || !_frozenTargets.ContainsKey(target)) return;
        var spec = _profile.Target;
        if (spec == null || spec.SpeedOffsets.Length == 0) return;

        long ver = Interlocked.Increment(ref _sekiroPulseVersion);
        _steppingTargetPtr = target;
        if (_frozenAddedAi.Contains(target))
            ToggleDisableAiForTarget(target, false);
        bool clearDs3NoMove = (_profile.Id == GameProfile.DarkSouls3.Id || _profile.Id == GameProfile.Sekiro.Id) && _profile.ChrFlagsOffset != 0;
        if (clearDs3NoMove)
            _memory.SetBit(target + _profile.ChrFlagsOffset, 0x80, false);
        nint spAddr = _memory.FollowFromPointer(target, spec.SpeedOffsets, false);
        if (spAddr != 0) _memory.Write(spAddr, 0.05f);

        _ = Task.Run(() =>
        {
            Thread.Sleep(35);
            if (Interlocked.Read(ref _sekiroPulseVersion) != ver) return;
            lock (_freezeSync)
            {
                if (Interlocked.Read(ref _sekiroPulseVersion) != ver) return;
                if (_steppingTargetPtr == target) _steppingTargetPtr = 0;
                if (_memory.IsAttached && _frozenTargets.ContainsKey(target))
                {
                    nint addr = _memory.FollowFromPointer(target, spec.SpeedOffsets, false);
                    if (addr != 0) _memory.Write(addr, FrozenSpeedValue);
                    if (_frozenAddedAi.Contains(target))
                        ToggleDisableAiForTarget(target, true);
                    if (clearDs3NoMove)
                        SyncDs3ChrBehaviorFlags(target);
                }
                else if (clearDs3NoMove && _memory.IsAttached)
                {
                    SyncDs3ChrBehaviorFlags(target);
                }
            }
        });
    }

    private void TriggerDs3ChrWarp(nint target, nint phys, Vector3 pos)
    {
        bool restoreNoMove = _profile.ChrFlagsOffset != 0 && _ds3AiDisabledTargets.Contains(target) && !_frozenTargets.ContainsKey(target);
        long ver = Interlocked.Increment(ref _ds3NoMovePulseVersion);
        if (restoreNoMove)
            _memory.SetBit(target + _profile.ChrFlagsOffset, 0x80, false);

        _memory.Write(phys + 0x80, pos);
        _memory.Write(phys + 0x90, pos);
        _memory.Write(phys + 0x170, pos);
        _memory.Write(phys + 0xA1, (byte)1);
        _memory.Write(phys + 0x1E1, (byte)1);

        // SyncFromHavok (0x9DC55D) clears [phys+0x1E1] every frame, while only PrePhysicsUpdate -> ApplyWarp (0x9D8940)
        // clears [phys+0xA1]. Keep [phys+0x1E1]=1 until ApplyWarp consumes [phys+0xA1] so single-click teleport never races.
        _ = Task.Run(() =>
        {
            for (int i = 0; i < 25; i++)
            {
                Thread.Sleep(4);
                if (Interlocked.Read(ref _ds3NoMovePulseVersion) != ver || !_memory.IsAttached) return;
                if (_memory.Read<byte>(phys + 0xA1) == 0)
                    break;
                _memory.Write(phys + 0x80, pos);
                _memory.Write(phys + 0x90, pos);
                _memory.Write(phys + 0x170, pos);
                _memory.Write(phys + 0x1E1, (byte)1);
            }
            if (restoreNoMove)
            {
                Thread.Sleep(16);
                if (Interlocked.Read(ref _ds3NoMovePulseVersion) != ver) return;
                lock (_freezeSync)
                {
                    if (Interlocked.Read(ref _ds3NoMovePulseVersion) != ver) return;
                    if (_memory.IsAttached)
                        SyncDs3ChrBehaviorFlags(target);
                }
            }
        });
    }

    private void PulseDs3NoMoveForTransform(nint target)
    {
        if (!UsesDs3StyleBehaviorFlags || _profile.ChrFlagsOffset == 0) return;
        if (!_ds3AiDisabledTargets.Contains(target)) return;

        long ver = Interlocked.Increment(ref _ds3NoMovePulseVersion);
        _memory.SetBit(target + _profile.ChrFlagsOffset, 0x80, false);

        _ = Task.Run(() =>
        {
            Thread.Sleep(45);
            if (Interlocked.Read(ref _ds3NoMovePulseVersion) != ver) return;
            lock (_freezeSync)
            {
                if (Interlocked.Read(ref _ds3NoMovePulseVersion) != ver) return;
                if (_memory.IsAttached)
                    SyncDs3ChrBehaviorFlags(target);
            }
        });
    }

    public void TickFrozenTargets()
    {
        if (!_memory.IsAttached || !IsTargetHookEnabled || _frozenTargets.IsEmpty) return;
        lock (_freezeSync)
        {
            if (!_memory.IsAttached || !IsTargetHookEnabled || _frozenTargets.IsEmpty) return;
            var specF = _profile.Target;
            float frozenSpd = FrozenSpeedValue;
            foreach (var kv in _frozenTargets)
            {
                if (kv.Key == _steppingTargetPtr) continue;
                PinFrozenChr(kv.Key, kv.Value);
                if (specF != null && specF.SpeedOffsets.Length > 0)
                {
                    nint spAddr = _memory.FollowFromPointer(kv.Key, specF.SpeedOffsets, false);
                    if (spAddr != 0) _memory.Write(spAddr, frozenSpd);
                }
            }
        }
    }

    public void Tick()
    {
        if (!_memory.IsAttached || !IsTargetHookEnabled) return;
        TickFrozenTargets();

        nint target = GetTargetPtr();
        if (target == 0) return;

        if (IsFreezeHpEnabled && _frozenHp >= 0 && _frozenHpTarget != 0 && ResolveHpTarget(target) == _frozenHpTarget)
            WriteHp(target, _frozenHp);

        var spec = _profile.Target;
        if (spec != null && spec.AiThinkOffsets.Length > 0 && (IsRepeatLastActEnabled || _loopActId > 0))
        {
            nint aiThink = _memory.FollowFromPointer(target, spec.AiThinkOffsets, true);
            if (aiThink != 0)
            {
                if (_loopActId > 0)
                {
                    _memory.Write(aiThink + spec.ForceActOffset, (byte)Compat.Clamp(_loopActId, 0, 255));
                }
                else if (IsRepeatLastActEnabled)
                {
                    byte last = _memory.Read<byte>(aiThink + spec.LastActOffset);
                    if (last > 0) _memory.Write(aiThink + spec.ForceActOffset, last);
                }
            }
        }
    }

    public TargetTelemetry ReadTelemetry()
    {
        var spec = _profile.Target;
        if (!_memory.IsAttached || spec == null || !IsTargetHookEnabled)
            return new TargetTelemetry { PoiseLabel = spec?.PoiseLabel ?? "POISE" };

        nint target = GetTargetPtr();
        if (target == 0)
            return new TargetTelemetry { PoiseLabel = spec.PoiseLabel };

        nint hpTarget = ResolveHpTarget(target);
        int hp = ReadIntChain(hpTarget, spec.HpOffsets);
        int maxHp = ReadIntChain(hpTarget, spec.MaxHpOffsets);

        float poise = spec.PoiseIsInt ? ReadIntChain(target, spec.PoiseOffsets) : ReadFloatChain(target, spec.PoiseOffsets);
        float maxPoise = spec.PoiseIsInt ? ReadIntChain(target, spec.MaxPoiseOffsets) : ReadFloatChain(target, spec.MaxPoiseOffsets);
        bool hasTimer = spec.PoiseTimerOffsets.Length > 0;
        float poiseTimer = hasTimer ? ReadFloatChain(target, spec.PoiseTimerOffsets) : 0f;

        float speed = spec.SpeedOffsets.Length > 0 ? ReadFloatChain(target, spec.SpeedOffsets) : 1.0f;
        if (speed < 0f || float.IsNaN(speed) || speed > 20f) speed = 1.0f;

        bool aiDisabled = false;
        if (UsesDs3StyleBehaviorFlags)
        {
            aiDisabled = _ds3AiDisabledTargets.Contains(target);
        }
        else if (spec.DisableAiOffsets.Length > 0)
        {
            nint addr = _memory.FollowFromPointer(target, spec.DisableAiOffsets, false);
            if (addr != 0) aiDisabled = (_memory.Read<byte>(addr) & spec.DisableAiBit) == spec.DisableAiBit;
        }
        else if (_profile.IsDs2Engine && _ds2DisabledAiList.Count > 0)
        {
            nint chrAi = GetDs2ChrAi(target);
            aiDisabled = chrAi != 0 && _ds2DisabledAiList.Contains(chrAi);
        }

        bool noAttack = false;
        if (UsesDs3StyleBehaviorFlags)
        {
            noAttack = _ds3NoAttackTargets.Contains(target);
        }
        else if (spec.NoAttackOffsets.Length > 0)
        {
            nint addr = _memory.FollowFromPointer(target, spec.NoAttackOffsets, false);
            if (addr != 0) noAttack = (_memory.Read<byte>(addr) & spec.NoAttackBit) != 0;
        }
        else if (_profile.IsDs2Engine && _ds2NoAttackFlagAddr != 0)
        {
            noAttack = _ds2NoAttackEnabled;
        }

        bool lookAtDisabled = IsTargetLookAtDisabled(target);

        int lastAct = 0, forceAct = 0;
        if (spec.AiThinkOffsets.Length > 0)
        {
            nint aiThink = _memory.FollowFromPointer(target, spec.AiThinkOffsets, true);
            if (aiThink != 0)
            {
                lastAct = _memory.Read<byte>(aiThink + spec.LastActOffset);
                forceAct = _memory.Read<byte>(aiThink + spec.ForceActOffset);
            }
        }
        else if (_profile.IsDs2Engine && _ds2LastActAddr != 0)
        {
            lastAct = _memory.Read<int>(_ds2LastActAddr);
            forceAct = _loopActId > 0 ? _loopActId : (IsRepeatLastActEnabled ? lastAct : 0);
        }

        var resists = new ResistReading[spec.Resists.Length];
        nint resBase = spec.ResistBaseOffsets.Length > 0
            ? _memory.FollowFromPointer(target, spec.ResistBaseOffsets, true)
            : target;
        nint npcParam = spec.NpcParamOffsets.Length > 0
            ? _memory.FollowFromPointer(target, spec.NpcParamOffsets, true)
            : 0;

        if (resBase != 0)
        {
            for (int i = 0; i < spec.Resists.Length; i++)
            {
                var r = spec.Resists[i];
                bool immune = false;
                if (npcParam != 0 && r.ImmuneOffset >= 0)
                {
                    int spId = _memory.Read<int>(npcParam + r.ImmuneOffset);
                    if (r.ImmuneMinValue >= 0 && spId >= r.ImmuneMinValue)
                    {
                        immune = true;
                    }
                    else if (r.ImmuneIds is { Length: > 0 })
                    {
                        for (int k = 0; k < r.ImmuneIds.Length; k++)
                        {
                            if (spId == r.ImmuneIds[k]) { immune = true; break; }
                        }
                    }
                }
                float cur = r.IsFloat ? _memory.Read<float>(resBase + r.CurrentOffset) : _memory.Read<int>(resBase + r.CurrentOffset);
                float max = r.IsFloat ? _memory.Read<float>(resBase + r.MaxOffset) : _memory.Read<int>(resBase + r.MaxOffset);
                if (float.IsNaN(cur) || cur < 0f) cur = 0f;
                if (float.IsNaN(max) || max < 0f) max = 0f;
                if (max <= 0.01f || max >= spec.MaxImmuneThreshold) immune = true;
                resists[i] = new ResistReading(r.Name, r.ColorHex, cur, max, r.IsFloat, immune);
            }
        }

        return new TargetTelemetry
        {
            HasTarget = true,
            TargetAddress = target,
            Hp = hp,
            MaxHp = maxHp,
            PoiseLabel = spec.PoiseLabel,
            Poise = poise,
            MaxPoise = maxPoise,
            PoiseTimer = poiseTimer,
            HasPoiseTimer = hasTimer,
            Speed = speed,
            LastAct = lastAct,
            ForceAct = forceAct,
            IsAiDisabled = aiDisabled,
            IsNoAttack = noAttack,
            IsLookAtDisabled = lookAtDisabled,
            Resists = resists
        };
    }

    public void SetHp(int hp)
    {
        nint target = GetTargetPtr();
        if (target == 0) return;
        int clamped = Math.Max(0, hp);
        WriteHp(target, clamped);
        if (IsFreezeHpEnabled) _frozenHp = clamped;
    }

    public void SetHpPercent(float pct)
    {
        nint target = GetTargetPtr();
        if (target == 0 || _profile.Target == null) return;
        nint hpTarget = ResolveHpTarget(target);
        int maxHp = ReadIntChain(hpTarget, _profile.Target.MaxHpOffsets);
        if (maxHp <= 0) return;
        int hp = Math.Max(1, (int)Math.Round(maxHp * pct));
        SetHp(hp);
    }

    public void KillTarget()
    {
        IsFreezeHpEnabled = false;
        _frozenHp = -1;
        _frozenHpTarget = 0;
        SetHp(0);
    }

    public void ToggleFreezeHp(bool enable)
    {
        if (enable)
        {
            nint target = GetTargetPtr();
            nint hpTarget = target != 0 ? ResolveHpTarget(target) : 0;
            int hp = hpTarget != 0 && _profile.Target != null ? ReadIntChain(hpTarget, _profile.Target.HpOffsets) : -1;
            if (hpTarget == 0 || hp < 0)
            {
                IsFreezeHpEnabled = false;
                _frozenHp = -1;
                _frozenHpTarget = 0;
                return;
            }
            _frozenHpTarget = hpTarget;
            _frozenHp = hp;
            IsFreezeHpEnabled = true;
        }
        else
        {
            IsFreezeHpEnabled = false;
            _frozenHp = -1;
            _frozenHpTarget = 0;
        }
    }

    private void SyncDs3ChrBehaviorFlags(nint target)
    {
        if (!_memory.IsAttached || target == 0 || _profile.ChrFlagsOffset == 0) return;
        nint addr = target + _profile.ChrFlagsOffset;
        bool wantNoAttack = _ds3NoAttackTargets.Contains(target) || _ds3AiDisabledTargets.Contains(target);
        bool wantNoMove = _ds3AiDisabledTargets.Contains(target) || _frozenTargets.ContainsKey(target);
        _memory.SetBit(addr, BehaviorNoAttackBit, wantNoAttack);
        _memory.SetBit(addr, BehaviorNoMoveBit, wantNoMove);
    }

    public void ToggleDisableAi(bool enable)
    {
        nint target = GetTargetPtr();
        var spec = _profile.Target;
        if (target == 0 || spec == null) return;
        if (UsesDs3StyleBehaviorFlags)
        {
            if (enable) _ds3AiDisabledTargets.Add(target);
            else _ds3AiDisabledTargets.Remove(target);
            SyncDs3ChrBehaviorFlags(target);
            return;
        }
        if (spec.DisableAiOffsets.Length > 0)
        {
            nint addr = _memory.FollowFromPointer(target, spec.DisableAiOffsets, false);
            if (addr != 0) _memory.SetBit(addr, spec.DisableAiBit, enable);
        }
        else if (_profile.IsDs2Engine && _addresses.Ds2DisableTargetAiHook != 0)
        {
            nint chrAi = GetDs2ChrAi(target);
            if (chrAi == 0) return;

            if (enable)
            {
                if (!InstallDs2DisableAiHook()) return;
                if (!_ds2DisabledAiList.Contains(chrAi))
                {
                    if (_ds2DisabledAiList.Count >= Ds2MaxDisabledAi)
                        _ds2DisabledAiList.RemoveAt(0);
                    _ds2DisabledAiList.Add(chrAi);
                }
            }
            else
            {
                _ds2DisabledAiList.Remove(chrAi);
            }

            SyncDs2DisabledAiList();
        }
    }

    private bool IsTargetLookAtDisabled(nint target)
    {
        if (target == 0) return false;
        if (_profile.Id == GameProfile.DarkSouls3.Id)
        {
            nint bdm = _memory.FollowFromPointer(target, [0x1F90, 0xB8], true);
            return bdm >= 0x10000 && _memory.Read<byte>(bdm + 0x300) != 0;
        }
        if (_profile.Id == GameProfile.Sekiro.Id)
        {
            nint bdm = _memory.FollowFromPointer(target, [0x1FF8, 0xB8], true);
            return bdm >= 0x10000 && _memory.Read<byte>(bdm + 0x3B0) != 0;
        }
        if (_profile.Id == GameProfile.EldenRing.Id)
        {
            nint bdm = _memory.FollowFromPointer(target, [0x190, 0xC0], true);
            return bdm >= 0x10000 && _memory.Read<byte>(bdm + 0x32B) != 0;
        }
        if (_profile.Id == GameProfile.Nightreign.Id)
        {
            nint bdm = _memory.FollowFromPointer(target, [0x1B8, 0xC0], true);
            return bdm >= 0x10000 && _memory.Read<byte>(bdm + 0x32B) != 0;
        }
        if (_profile.IsBbPortEngine)
            return _bbLookAtDisabledList.Contains(target);
        if (_profile.IsDs2Engine)
            return _ds2LookAtDisabledList.Contains(target);
        return false;
    }

    private void SetTargetLookAtDisabled(nint target, bool disable)
    {
        if (target == 0) return;
        if (_profile.Id == GameProfile.DarkSouls3.Id)
        {
            nint bdm = _memory.FollowFromPointer(target, [0x1F90, 0xB8], true);
            if (bdm >= 0x10000) _memory.Write(bdm + 0x300, disable ? (byte)1 : (byte)0);
        }
        else if (_profile.Id == GameProfile.Sekiro.Id)
        {
            nint bdm = _memory.FollowFromPointer(target, [0x1FF8, 0xB8], true);
            if (bdm >= 0x10000) _memory.Write(bdm + 0x3B0, disable ? (byte)1 : (byte)0);
        }
        else if (_profile.Id == GameProfile.EldenRing.Id)
        {
            nint bdm = _memory.FollowFromPointer(target, [0x190, 0xC0], true);
            if (bdm >= 0x10000) _memory.Write(bdm + 0x32B, disable ? (byte)1 : (byte)0);
        }
        else if (_profile.Id == GameProfile.Nightreign.Id)
        {
            nint bdm = _memory.FollowFromPointer(target, [0x1B8, 0xC0], true);
            if (bdm >= 0x10000) _memory.Write(bdm + 0x32B, disable ? (byte)1 : (byte)0);
        }
        else if (_profile.IsBbPortEngine)
        {
            if (disable)
            {
                if (!InstallBbLookAtHook()) return;
                if (!_bbLookAtDisabledList.Contains(target))
                {
                    if (_bbLookAtDisabledList.Count >= BbMaxDisabledLookAt)
                        _bbLookAtDisabledList.RemoveAt(0);
                    _bbLookAtDisabledList.Add(target);
                }
            }
            else
            {
                _bbLookAtDisabledList.Remove(target);
            }
            SyncBbDisabledLookAtList();
        }
        else if (_profile.IsDs2Engine && _addresses.Ds2EnemyLookAtUpdateHook != 0)
        {
            if (disable)
            {
                if (!InstallDs2LookAtHook()) return;
                if (!_ds2LookAtDisabledList.Contains(target))
                {
                    if (_ds2LookAtDisabledList.Count >= BbMaxDisabledLookAt)
                        _ds2LookAtDisabledList.RemoveAt(0);
                    _ds2LookAtDisabledList.Add(target);
                }
            }
            else
            {
                _ds2LookAtDisabledList.Remove(target);
            }
            SyncDs2DisabledLookAtList();
        }
    }

    private bool InstallDs2LookAtHook()
    {
        if (_ds2LookAtCave != 0) return true;
        if (!_memory.IsAttached || !_profile.IsDs2Engine || _addresses.Ds2EnemyLookAtUpdateHook == 0) return false;

        nint hookAddr = _addresses.Ds2EnemyLookAtUpdateHook;
        byte[] expected = [0x40, 0x53, 0x48, 0x83, 0xEC, 0x30]; // push rbx; sub rsp, 0x30
        if (!_memory.TryReadBytes(hookAddr, expected.Length, out var cur) || !cur.SequenceEqual(expected))
            return false;

        nint cave = _memory.AllocateNear(hookAddr, 256);
        if (cave == 0) return false;

        nint tableAddr = cave + 0x60;
        _memory.WriteBytes(tableAddr, new byte[BbMaxDisabledLookAt * 8]);

        // EnemyLookAtCtrl::Update (0x3AA300): rcx = EnemyLookAtCtrl*, [rcx+0x08] = ChrCtrl*
        // tableAddr = cave+0x60 (nint[16]), modesAddr = cave+0xE0 (byte[16]: 0 = reset straight ahead, 1 = freeze current angle).
        var asm = new List<byte>(80);
        asm.AddRange([0x48, 0x8B, 0x41, 0x08]);                     // mov rax, [rcx+0x08]
        asm.AddRange([0x48, 0x85, 0xC0]);                           // test rax, rax
        asm.AddRange([0x74, 0x37]);                                 // jz orig (+55 bytes)
        asm.Add(0x52);                                              // push rdx
        asm.AddRange([0x41, 0x50]);                                 // push r8
        int leaPos = asm.Count;
        asm.AddRange([0x48, 0x8D, 0x15, 0, 0, 0, 0]);               // lea rdx, [rip + tableAddr]
        asm.AddRange([0x45, 0x31, 0xC0]);                           // xor r8d, r8d
        asm.AddRange([0x4A, 0x39, 0x04, 0xC2]);                     // loop: cmp [rdx+r8*8], rax
        asm.AddRange([0x75, 0x18]);                                 // jne next (+24)
        asm.AddRange([0x42, 0x80, 0xBC, 0x02, 0x80, 0x00, 0x00, 0x00, 0x00]); // cmp byte ptr [rdx+r8+0x80], 0
        asm.AddRange([0x75, 0x09]);                                 // jne skip_reset (+9)
        asm.AddRange([0x0F, 0x28, 0x41, 0x10]);                     // movaps xmm0, [rcx+0x10]
        asm.AddRange([0x66, 0x0F, 0x7F, 0x41, 0x20]);               // movdqa [rcx+0x20], xmm0
        asm.AddRange([0x41, 0x58]);                                 // skip_reset: pop r8
        asm.Add(0x5A);                                              // pop rdx
        asm.Add(0xC3);                                              // ret
        asm.AddRange([0x49, 0xFF, 0xC0]);                           // next: inc r8
        asm.AddRange([0x49, 0x83, 0xF8, BbMaxDisabledLookAt]);      // cmp r8, 16
        asm.AddRange([0x72, 0xD9]);                                 // jb loop (-39)
        asm.AddRange([0x41, 0x58]);                                 // pop r8
        asm.Add(0x5A);                                              // pop rdx
        asm.AddRange(expected);                                     // orig: push rbx; sub rsp, 0x30
        int jmpBackPos = asm.Count;
        asm.AddRange([0xE9, 0, 0, 0, 0]);                           // jmp hookAddr + 6

        var code = asm.ToArray();
        PatchRel32(code, cave, leaPos, 7, leaPos + 3, tableAddr);
        PatchRel32(code, cave, jmpBackPos, 5, jmpBackPos + 1, hookAddr + expected.Length);
        _memory.WriteBytes(cave, code);

        byte[] patch = [0xE9, 0, 0, 0, 0, 0x90];
        Buffer.BlockCopy(BitConverter.GetBytes((int)((long)cave - ((long)hookAddr + 5))), 0, patch, 1, 4);
        _memory.WriteBytes(hookAddr, patch, protect: true);

        _origDs2LookAt = expected;
        _ds2LookAtCave = cave;
        return true;
    }

    private void SyncDs2DisabledLookAtList()
    {
        if (!_memory.IsAttached || _ds2LookAtCave == 0) return;
        nint tableAddr = _ds2LookAtCave + 0x60;
        nint modesAddr = _ds2LookAtCave + 0xE0;
        var buf = new byte[BbMaxDisabledLookAt * 8];
        var modes = new byte[BbMaxDisabledLookAt];
        int n = Math.Min(_ds2LookAtDisabledList.Count, BbMaxDisabledLookAt);
        for (int i = 0; i < n; i++)
        {
            nint t = _ds2LookAtDisabledList[i];
            Buffer.BlockCopy(BitConverter.GetBytes((long)t), 0, buf, i * 8, 8);
            modes[i] = _frozenTargets.ContainsKey(t) ? (byte)1 : (byte)0;
        }
        _memory.WriteBytes(modesAddr, modes);
        _memory.WriteBytes(tableAddr, buf);
    }

    private void UninstallDs2LookAtHook()
    {
        if (_memory.IsAttached && _profile.IsDs2Engine && _addresses.Ds2EnemyLookAtUpdateHook != 0 && _origDs2LookAt != null)
            _memory.WriteBytes(_addresses.Ds2EnemyLookAtUpdateHook, _origDs2LookAt, protect: true);
        _ds2LookAtDisabledList.Clear();
        if (_ds2LookAtCave == 0) return;
        Thread.Sleep(20);
        _memory.FreeMemory(_ds2LookAtCave);
        _ds2LookAtCave = 0;
        _origDs2LookAt = null;
    }

    private bool InstallBbLookAtHook()
    {
        if (_bbLookAtCave != 0) return true;
        if (!_memory.IsAttached || !_profile.IsBbPortEngine || _profile.FixedCodeBase == 0) return false;

        nint hookAddr = (nint)((long)_profile.FixedCodeBase + BbLookAtHookRva);
        byte[] expected = [0x41, 0x8A, 0x80, 0x90, 0x01, 0x00, 0x00]; // mov al, [r8+0x190]
        if (!_memory.TryReadBytes(hookAddr, expected.Length, out var cur) || !cur.SequenceEqual(expected))
            return false;

        nint cave = _memory.AllocateNear(hookAddr, 256);
        if (cave == 0) return false;

        nint tableAddr = cave + 0x60;
        _memory.WriteBytes(tableAddr, new byte[BbMaxDisabledLookAt * 8]);

        // SprjHkBehLookAtTwistAdapter (0x1A1B613): mov al, [r8+0x190]
        // If rdi (ChrIns) is in tableAddr[0..15], force al = 0 (disables head/torso Look-At cleanly).
        var asm = new List<byte>(64);
        asm.AddRange(expected);                                     // mov al, [r8+0x190]
        asm.AddRange([0x84, 0xC0]);                                 // test al, al
        asm.AddRange([0x74, 0x21]);                                 // jz done (+33 bytes)
        asm.Add(0x51);                                              // push rcx
        asm.Add(0x52);                                              // push rdx
        int leaPos = asm.Count;
        asm.AddRange([0x48, 0x8D, 0x0D, 0, 0, 0, 0]);               // lea rcx, [rip + tableAddr]
        asm.AddRange([0xBA, BbMaxDisabledLookAt, 0x00, 0x00, 0x00]); // mov edx, 16
        asm.AddRange([0x48, 0x39, 0x39]);                           // loop: cmp [rcx], rdi
        asm.AddRange([0x75, 0x04]);                                 // jne next (+4)
        asm.AddRange([0x30, 0xC0]);                                 // xor al, al
        asm.AddRange([0xEB, 0x08]);                                 // jmp pop_done (+8)
        asm.AddRange([0x48, 0x83, 0xC1, 0x08]);                     // next: add rcx, 8
        asm.AddRange([0xFF, 0xCA]);                                 // dec edx
        asm.AddRange([0x75, 0xEF]);                                 // jnz loop (-17)
        asm.Add(0x5A);                                              // pop_done: pop rdx
        asm.Add(0x59);                                              // pop rcx
        int jmpBackPos = asm.Count;
        asm.AddRange([0xE9, 0, 0, 0, 0]);                           // done: jmp hookAddr + 7

        var code = asm.ToArray();
        PatchRel32(code, cave, leaPos, 7, leaPos + 3, tableAddr);
        PatchRel32(code, cave, jmpBackPos, 5, jmpBackPos + 1, hookAddr + expected.Length);
        _memory.WriteBytes(cave, code);

        byte[] patch = [0xE9, 0, 0, 0, 0, 0x90, 0x90];
        Buffer.BlockCopy(BitConverter.GetBytes((int)((long)cave - ((long)hookAddr + 5))), 0, patch, 1, 4);
        _memory.WriteBytes(hookAddr, patch, protect: true);

        _origBbLookAt = expected;
        _bbLookAtCave = cave;
        return true;
    }

    private void SyncBbDisabledLookAtList()
    {
        if (!_memory.IsAttached || _bbLookAtCave == 0) return;
        nint tableAddr = _bbLookAtCave + 0x60;
        var buf = new byte[BbMaxDisabledLookAt * 8];
        int n = Math.Min(_bbLookAtDisabledList.Count, BbMaxDisabledLookAt);
        for (int i = 0; i < n; i++)
            Buffer.BlockCopy(BitConverter.GetBytes((long)_bbLookAtDisabledList[i]), 0, buf, i * 8, 8);
        _memory.WriteBytes(tableAddr, buf);
    }

    private void UninstallBbLookAtHook()
    {
        if (_memory.IsAttached && _profile.IsBbPortEngine && _profile.FixedCodeBase != 0 && _origBbLookAt != null)
        {
            nint hookAddr = (nint)((long)_profile.FixedCodeBase + BbLookAtHookRva);
            _memory.WriteBytes(hookAddr, _origBbLookAt, protect: true);
        }
        _bbLookAtDisabledList.Clear();
        if (_bbLookAtCave == 0) return;
        Thread.Sleep(20);
        _memory.FreeMemory(_bbLookAtCave);
        _bbLookAtCave = 0;
        _origBbLookAt = null;
    }

    public void ToggleDisableLookAt(bool disable)
    {
        nint target = GetTargetPtr();
        if (target == 0 || !SupportsDisableLookAt) return;
        SetTargetLookAtDisabled(target, disable);
    }

    public void ToggleNoAttack(bool enable)
    {
        nint target = GetTargetPtr();
        var spec = _profile.Target;
        if (target == 0 || spec == null) return;
        if (UsesDs3StyleBehaviorFlags)
        {
            if (enable) _ds3NoAttackTargets.Add(target);
            else _ds3NoAttackTargets.Remove(target);
            SyncDs3ChrBehaviorFlags(target);
            return;
        }
        if (spec.NoAttackOffsets.Length > 0)
        {
            nint addr = _memory.FollowFromPointer(target, spec.NoAttackOffsets, false);
            if (addr != 0) _memory.SetBit(addr, spec.NoAttackBit, enable);
        }
        else if (_profile.IsDs2Engine && _ds2NoAttackFlagAddr != 0)
        {
            _ds2NoAttackEnabled = enable;
            _memory.Write(_ds2NoAttackFlagAddr, enable ? (byte)1 : (byte)0);
        }
    }

    private void WriteSekiroModelTransform(nint target, Vector3 pos, float yawRad)
    {
        float c = MathF.Cos(yawRad);
        float s = MathF.Sin(yawRad);
        var buf = new byte[0x60];
        // +0xA0: (cos, 0, sin, pos.X)
        Buffer.BlockCopy(BitConverter.GetBytes(c), 0, buf, 0x00, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(s), 0, buf, 0x08, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(pos.X), 0, buf, 0x0C, 4);
        // +0xB0: (0, 1, 0, pos.Y)
        Buffer.BlockCopy(BitConverter.GetBytes(1.0f), 0, buf, 0x14, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(pos.Y), 0, buf, 0x1C, 4);
        // +0xC0: (-sin, 0, cos, pos.Z)
        Buffer.BlockCopy(BitConverter.GetBytes(-s), 0, buf, 0x20, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(c), 0, buf, 0x28, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(pos.Z), 0, buf, 0x2C, 4);
        // +0xD0: (pos.X, pos.Y, pos.Z, 1.0)
        Buffer.BlockCopy(BitConverter.GetBytes(pos.X), 0, buf, 0x30, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(pos.Y), 0, buf, 0x34, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(pos.Z), 0, buf, 0x38, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(1.0f), 0, buf, 0x3C, 4);
        // +0xE0: prevPos
        Buffer.BlockCopy(buf, 0x30, buf, 0x40, 16);
        // +0xF0: (0, yawRad, 0, 0)
        Buffer.BlockCopy(BitConverter.GetBytes(yawRad), 0, buf, 0x54, 4);
        _memory.WriteBytes(target + 0xA0, buf);
    }

    private void TriggerSekiroChrWarp(nint target, nint phys, Vector3 pos, float yawRad)
    {
        nint ctrl = _memory.Read<nint>(target + 0x50);
        if (ctrl >= 0x10000)
        {
            var pos4 = new byte[16];
            Buffer.BlockCopy(BitConverter.GetBytes(pos.X), 0, pos4, 0, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(pos.Y), 0, pos4, 4, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(pos.Z), 0, pos4, 8, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(1.0f), 0, pos4, 12, 4);
            var rot4 = new byte[16];
            Buffer.BlockCopy(BitConverter.GetBytes(yawRad), 0, rot4, 4, 4);
            _memory.WriteBytes(ctrl + 0x1A0, pos4);
            _memory.WriteBytes(ctrl + 0x1B0, rot4);
            _memory.Write(ctrl + 0x1C0, (byte)0);
            _memory.Write(ctrl + 0x19C, (byte)1);
        }
        _memory.Write(phys + 0x80, pos);
        _memory.Write(phys + 0x90, pos);
        _memory.Write(phys + 0x74, yawRad);
        WriteSekiroModelTransform(target, pos, yawRad);
    }

    private void WriteDs2ChrTransform(nint target, Vector3 pos, float yawRad)
    {
        float s = MathF.Sin(yawRad);
        float c = MathF.Cos(yawRad);
        float half = yawRad * 0.5f;
        float qy = MathF.Sin(half);
        float qw = MathF.Cos(half);

        var mat64 = new byte[64];
        // Row 0 (+0x00): Right = (cos, 0, -sin, 0)
        Buffer.BlockCopy(BitConverter.GetBytes(c), 0, mat64, 0x00, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(-s), 0, mat64, 0x08, 4);
        // Row 1 (+0x10): Up = (0, 1, 0, 0)
        Buffer.BlockCopy(BitConverter.GetBytes(1.0f), 0, mat64, 0x14, 4);
        // Row 2 (+0x20): Forward = (sin, 0, cos, 0)
        Buffer.BlockCopy(BitConverter.GetBytes(s), 0, mat64, 0x20, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(c), 0, mat64, 0x28, 4);
        // Row 3 (+0x30): Position = (x, y, z, 1)
        Buffer.BlockCopy(BitConverter.GetBytes(pos.X), 0, mat64, 0x30, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(pos.Y), 0, mat64, 0x34, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(pos.Z), 0, mat64, 0x38, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(1.0f), 0, mat64, 0x3C, 4);

        var quat16 = new byte[16];
        Buffer.BlockCopy(BitConverter.GetBytes(qy), 0, quat16, 4, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(qw), 0, quat16, 12, 4);

        var fwd16 = new byte[16];
        Buffer.BlockCopy(BitConverter.GetBytes(s), 0, fwd16, 0, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(c), 0, fwd16, 8, 4);

        _memory.WriteBytes(target + 0x60, mat64);
        _memory.Write(target + 0xA0, pos);

        nint p18 = _memory.Read<nint>(target + 0x18);
        if (p18 >= 0x10000)
        {
            _memory.Write(p18 + 0x120, pos);
            _memory.Write(p18 + 0x130, pos);
        }
        nint pC8 = _memory.Read<nint>(target + 0xC8);
        if (pC8 >= 0x10000)
            _memory.Write(pC8 + 0x170, pos);

        nint pF0 = _memory.Read<nint>(target + 0xF0);
        if (pF0 >= 0x10000)
        {
            _memory.WriteBytes(pF0 + 0x20, mat64);
            _memory.WriteBytes(pF0 + 0x160, mat64);
        }
        nint pF8 = _memory.Read<nint>(target + 0xF8);
        if (pF8 >= 0x10000)
        {
            _memory.Write(pF8 + 0x50, pos);
            _memory.WriteBytes(pF8 + 0x60, fwd16);
            _memory.Write(pF8 + 0x90, pos);
            _memory.WriteBytes(pF8 + 0xA0, quat16);
            _memory.Write(pF8 + 0xB0, pos);
            _memory.WriteBytes(pF8 + 0xC0, quat16);
            nint pF8_28 = _memory.Read<nint>(pF8 + 0x28);
            if (pF8_28 >= 0x10000)
                _memory.Write(pF8_28 + 0xA0, pos);
        }
        WriteDs2HavokPhantomPos(target, pos);
    }

    private void WriteDs2HavokPhantomPos(nint target, Vector3 pos)
    {
        // Enemy/Chr Havok proxy wrapper: [ChrCtrl+0x100] -> +0x10 -> +0x10
        // +0x1A4: accumulated vertical fall velocity (grows to -1500+ and clamps to -50 m/s if not zeroed)
        // +0x1D0 -> +0x20: hkpSimpleShapePhantom (+0x1A0/+0x1B0/+0x1C0 pos, +0x230 linearVelocity)
        nint eWrap = _memory.FollowFromPointer(target, [0x100, 0x10, 0x10], true);
        if (eWrap < 0x10000) return;
        _memory.Write(eWrap + 0x1A4, 0f);
        nint ePhantom = _memory.FollowFromPointer(eWrap, [0x1D0, 0x20], true);
        if (ePhantom < 0x10000) return;
        var hkPos = new Vector3(pos.X, pos.Y + 0.05f, pos.Z);
        _memory.Write(ePhantom + 0x1A0, hkPos);
        _memory.Write(ePhantom + 0x1B0, hkPos);
        _memory.Write(ePhantom + 0x1C0, hkPos);
        _memory.Write(ePhantom + 0x230, Vector3.Zero);
    }

    private void WriteBbBehaviorTransform(nint target, Vector3 pos, float yawRad)
    {
        nint m30 = _memory.FollowFromPointer(target, [0x3B0, 0x30], true);
        if (m30 < 0x10000) return;
        float s = MathF.Sin(yawRad);
        float c = MathF.Cos(yawRad);
        var buf = new byte[0x50];
        // +0x320: Right = (-cos, 0, sin, 0)
        Buffer.BlockCopy(BitConverter.GetBytes(-c), 0, buf, 0x00, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(s), 0, buf, 0x08, 4);
        // +0x330: Up = (0, 1, 0, 0)
        Buffer.BlockCopy(BitConverter.GetBytes(1.0f), 0, buf, 0x14, 4);
        // +0x340: Forward = (-sin, 0, -cos, 0)
        Buffer.BlockCopy(BitConverter.GetBytes(-s), 0, buf, 0x20, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(-c), 0, buf, 0x28, 4);
        // +0x350: Pos
        Buffer.BlockCopy(BitConverter.GetBytes(pos.X), 0, buf, 0x30, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(pos.Y), 0, buf, 0x34, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(pos.Z), 0, buf, 0x38, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(1.0f), 0, buf, 0x3C, 4);
        // +0x360: Look-at target straight ahead along frozen facing (stops head/torso tracking player)
        Buffer.BlockCopy(BitConverter.GetBytes(pos.X - s * 5f), 0, buf, 0x40, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(pos.Y), 0, buf, 0x44, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(pos.Z - c * 5f), 0, buf, 0x48, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(1.0f), 0, buf, 0x4C, 4);
        _memory.WriteBytes(m30 + 0x320, buf);
    }

    public bool TeleportTargetTo(Vector3 pos)
    {
        if (!_memory.IsAttached || !SupportsTransform) return false;
        nint target = GetTargetPtr();
        if (target < 0x10000) return false;

        if (_profile.IsDs2Engine)
        {
            lock (_freezeSync)
            {
                float yaw = _frozenTargets.TryGetValue(target, out var stD) && stD.YawRad.HasValue
                    ? stD.YawRad.Value
                    : MathF.Atan2(_memory.Read<float>(target + 0x80), _memory.Read<float>(target + 0x88));
                WriteDs2ChrTransform(target, pos, yaw);
                if (_frozenTargets.TryGetValue(target, out var stD2))
                    _frozenTargets[target] = stD2 with { Pos = pos };
                return true;
            }
        }

        nint phys = _profile.ChrModulesInline
            ? _memory.FollowFromPointer(target, _profile.ChrPhysicsModuleOffset, true)
            : _memory.FollowFromPointer(target, _profile.ChrModulesOffset, _profile.ChrPhysicsModuleOffset, true);
        if (phys < 0x10000) return false;

        lock (_freezeSync)
        {
            if (_profile.Id == GameProfile.Sekiro.Id)
            {
                if (!_frozenTargets.ContainsKey(target) && _ds3AiDisabledTargets.Contains(target))
                    PulseDs3NoMoveForTransform(target);
                float yaw = _frozenTargets.TryGetValue(target, out var stS) && stS.YawRad.HasValue
                    ? stS.YawRad.Value
                    : _memory.Read<float>(phys + 0x74);
                TriggerSekiroChrWarp(target, phys, pos, yaw);
                if (_frozenTargets.TryGetValue(target, out var stS2))
                {
                    _frozenTargets[target] = stS2 with { Pos = pos };
                    PulseFrozenVisual(target);
                }
                return true;
            }

            if (_profile.IsBbPortEngine)
            {
                float yaw = _frozenTargets.TryGetValue(target, out var stB) && stB.YawRad.HasValue
                    ? stB.YawRad.Value
                    : _memory.Read<float>(phys + 0x1D4);
                _memory.Write(phys + 0x1C0, pos);
                _memory.Write(phys + 0x1E0, pos);
                _memory.Write(phys + 0x1F0, pos);
                _memory.Write(phys + 0x1D4, yaw);
                _memory.Write(phys + 0x210, (ushort)0x0101);
                _memory.Write(phys + 0x32A, (byte)1);
                WriteBbBehaviorTransform(target, pos, yaw);
                if (_frozenTargets.TryGetValue(target, out var stB2))
                {
                    _frozenTargets[target] = stB2 with { Pos = pos };
                    PulseFrozenVisual(target);
                }
                return true;
            }

            if (_profile.Id == GameProfile.DarkSouls3.Id)
            {
                TriggerDs3ChrWarp(target, phys, pos);
                if (_frozenTargets.TryGetValue(target, out var st3))
                {
                    _frozenTargets[target] = st3 with { Pos = pos };
                    PulseFrozenVisual(target);
                }
                return true;
            }

            _memory.Write(phys + _profile.ChrPhysicsCoordsOffset, pos);
            if (_profile.ChrPhysicsCoordsOffset == 0x70)
                _memory.Write(phys + 0x80, pos);
            else if (_profile.ChrPhysicsCoordsOffset == 0x80)
                _memory.Write(phys + 0x90, pos);
            else if (_profile.ChrPhysicsCoordsOffset == 0x10)
                _memory.Write(phys + 0x20, pos);
            if (_profile.HavokCoordsOffsets != null)
            {
                nint havokPtr = _memory.FollowFromPointer(phys, _profile.HavokCoordsOffsets, false);
                if (havokPtr != 0) _memory.Write(havokPtr, pos);
            }
            if (_frozenTargets.TryGetValue(target, out var st))
            {
                _frozenTargets[target] = st with { Pos = pos };
                if (_profile.Id == GameProfile.DarkSoulsRemastered.Id)
                    PulseFrozenVisual(target);
            }
            return true;
        }
    }

    public float? GetTargetYawDegrees()
    {
        if (!_memory.IsAttached || !SupportsTransform) return null;
        nint target = GetTargetPtr();
        if (target < 0x10000) return null;

        if (_profile.IsDs2Engine)
        {
            float fx = _memory.Read<float>(target + 0x80);
            float fz = _memory.Read<float>(target + 0x88);
            if (float.IsNaN(fx) || float.IsNaN(fz)) return null;
            float d = MathF.Atan2(fx, fz) * (180f / (float)Math.PI);
            d %= 360f;
            if (d < 0f) d += 360f;
            return d;
        }

        nint phys = _profile.ChrModulesInline
            ? _memory.FollowFromPointer(target, _profile.ChrPhysicsModuleOffset, true)
            : _memory.FollowFromPointer(target, _profile.ChrModulesOffset, _profile.ChrPhysicsModuleOffset, true);
        if (phys < 0x10000) return null;

        float deg;
        if (EulerYawOffset >= 0)
        {
            float rad = _memory.Read<float>(phys + EulerYawOffset);
            if (float.IsNaN(rad)) return null;
            deg = rad * (180f / (float)Math.PI);
        }
        else
        {
            float qy = _memory.Read<float>(phys + 0x54);
            float qw = _memory.Read<float>(phys + 0x5C);
            if (float.IsNaN(qy) || float.IsNaN(qw)) return null;
            deg = 2f * MathF.Atan2(qy, qw) * (180f / (float)Math.PI);
        }
        deg %= 360f;
        if (deg < 0f) deg += 360f;
        return deg;
    }

    public void SetTargetYawDegrees(float degrees)
    {
        if (!_memory.IsAttached || !SupportsTransform) return;
        nint target = GetTargetPtr();
        if (target < 0x10000) return;

        if (_profile.IsDs2Engine)
        {
            lock (_freezeSync)
            {
                float rad = degrees * ((float)Math.PI / 180f);
                Vector3 curPos = _frozenTargets.TryGetValue(target, out var stD)
                    ? stD.Pos
                    : _memory.Read<Vector3>(target + 0x90);
                WriteDs2ChrTransform(target, curPos, rad);
                if (_frozenTargets.TryGetValue(target, out var stD2))
                    _frozenTargets[target] = stD2 with { YawRad = rad };
            }
            return;
        }

        nint phys = _profile.ChrModulesInline
            ? _memory.FollowFromPointer(target, _profile.ChrPhysicsModuleOffset, true)
            : _memory.FollowFromPointer(target, _profile.ChrModulesOffset, _profile.ChrPhysicsModuleOffset, true);
        if (phys < 0x10000) return;

        lock (_freezeSync)
        {
            if (EulerYawOffset >= 0)
            {
                float normDeg = ((degrees % 360f) + 360f) % 360f;
                if (normDeg > 180f) normDeg -= 360f;
                float rad = normDeg * ((float)Math.PI / 180f);
                if (_profile.Id == GameProfile.Sekiro.Id)
                {
                    if (!_frozenTargets.ContainsKey(target) && _ds3AiDisabledTargets.Contains(target))
                        PulseDs3NoMoveForTransform(target);
                    Vector3 curPos = _frozenTargets.TryGetValue(target, out var stS)
                        ? stS.Pos
                        : _memory.Read<Vector3>(phys + 0x80);
                    TriggerSekiroChrWarp(target, phys, curPos, rad);
                }
                else if (_profile.IsBbPortEngine)
                {
                    Vector3 curPos = _frozenTargets.TryGetValue(target, out var stB)
                        ? stB.Pos
                        : _memory.Read<Vector3>(phys + 0x1C0);
                    _memory.Write(phys + 0x1E0, curPos);
                    _memory.Write(phys + 0x1F0, curPos);
                    _memory.Write(phys + 0x1D4, rad);
                    _memory.Write(phys + 0x210, (ushort)0x0101);
                    _memory.Write(phys + 0x32A, (byte)1);
                    WriteBbBehaviorTransform(target, curPos, rad);
                }
                else
                {
                    if (_profile.Id == GameProfile.DarkSouls3.Id && !_frozenTargets.ContainsKey(target) && _ds3AiDisabledTargets.Contains(target))
                        PulseDs3NoMoveForTransform(target);
                    _memory.Write(phys + EulerYawOffset, rad);
                }
                if (_frozenTargets.TryGetValue(target, out var st))
                {
                    _frozenTargets[target] = st with { YawRad = rad };
                    if (_profile.Id == GameProfile.Sekiro.Id || _profile.Id == GameProfile.DarkSouls3.Id || _profile.Id == GameProfile.DarkSoulsRemastered.Id || _profile.IsBbPortEngine)
                        PulseFrozenVisual(target);
                }
                return;
            }

            float halfRad = degrees * ((float)Math.PI / 180f) * 0.5f;
            float qy = MathF.Sin(halfRad);
            float qw = MathF.Cos(halfRad);
            var orient32 = new byte[32];
            Buffer.BlockCopy(BitConverter.GetBytes(qy), 0, orient32, 4, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(qw), 0, orient32, 12, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(qy), 0, orient32, 20, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(qw), 0, orient32, 28, 4);

            _memory.WriteBytes(phys + 0x50, orient32);
            if (_frozenTargets.TryGetValue(target, out var st2))
                _frozenTargets[target] = st2 with { Orientation32 = orient32 };
        }
    }

    private void SetTargetNoGravity(nint target, bool enable)
    {
        if (!_memory.IsAttached || target < 0x10000 || _profile.NoGravityOffset < 0) return;
        if (_profile.IsDs2Engine)
        {
            // DS2 [target+0x100]+0x134 is Player-only (crashes EnemyIns at 0x231650).
            // Instead zero the Havok proxy wrapper gravityScale float ([target+0x100]->+0x10->+0x10 + 0x1B0, default 2.0f).
            nint eWrap = _memory.FollowFromPointer(target, [0x100, 0x10, 0x10], true);
            if (eWrap < 0x10000) return;
            if (enable)
            {
                if (!_ds2SavedGravityScale.ContainsKey(target))
                {
                    float orig = _memory.Read<float>(eWrap + 0x1B0);
                    _ds2SavedGravityScale[target] = orig > 0.01f ? orig : 2.0f;
                }
                _memory.Write(eWrap + 0x1B0, 0f);
                _memory.Write(eWrap + 0x1A4, 0f);
            }
            else
            {
                float restore = _ds2SavedGravityScale.TryGetValue(target, out float saved) ? saved : 2.0f;
                _ds2SavedGravityScale.Remove(target);
                _memory.Write(eWrap + 0x1B0, restore);
            }
            return;
        }
        if (_profile.NoGravityOnPlayerIns)
        {
            _memory.SetBit(target + _profile.NoGravityOffset, (byte)_profile.NoGravityBit, enable);
        }
        else
        {
            nint phys = _profile.ChrModulesInline
                ? _memory.FollowFromPointer(target, _profile.ChrPhysicsModuleOffset, true)
                : _memory.FollowFromPointer(target, _profile.ChrModulesOffset, _profile.ChrPhysicsModuleOffset, true);
            if (phys >= 0x10000) _memory.Write(phys + _profile.NoGravityOffset, enable ? (byte)1 : (byte)0);
        }
    }

    private nint GetTargetNoMoveFlagsAddr(nint target, out byte bit)
    {
        if (_profile.IsBbPortEngine)
        {
            bit = 0x60; // ChrDataModule+0x200: 0x20 = NoAttack | 0x40 = NoMove
            return _memory.FollowFromPointer(target, [0x3B0, 0x20, 0x200], false);
        }
        if (UsesDs3StyleBehaviorFlags && _profile.ChrFlagsOffset != 0)
        {
            bit = BehaviorNoMoveBit;
            return target + _profile.ChrFlagsOffset;
        }
        if (_profile.Id == GameProfile.DarkSoulsRemastered.Id &&
            _profile.ChrFlagsOffset != 0 && _profile.ChrNoMoveBit != 0)
        {
            bit = (byte)_profile.ChrNoMoveBit;
            return target + _profile.ChrFlagsOffset;
        }
        bit = 0;
        return 0;
    }

    public void SetTargetSpeed(float speed)
    {
        nint target = GetTargetPtr();
        var spec = _profile.Target;
        if (target == 0 || spec == null || spec.SpeedOffsets.Length == 0) return;
        float clamped = Compat.Clamp(speed, 0f, 10f);
        lock (_freezeSync)
        {
            if (clamped > 0.001f)
            {
                bool wasTracked = _frozenTargets.TryRemove(target, out _);
                if (_frozenAddedAi.Remove(target))
                    ToggleDisableAiForTarget(target, false);
                if (_frozenAddedNoMove.Remove(target))
                {
                    if (UsesDs3StyleBehaviorFlags)
                        SyncDs3ChrBehaviorFlags(target);
                    else
                    {
                        nint nmAddr = GetTargetNoMoveFlagsAddr(target, out byte nmBit);
                        if (nmAddr != 0 && nmBit != 0) _memory.SetBit(nmAddr, nmBit, false);
                    }
                }
                if (_frozenAddedDisableLookAt.Remove(target))
                    SetTargetLookAtDisabled(target, false);
                else if (_profile.IsDs2Engine && _ds2LookAtDisabledList.Contains(target))
                    SyncDs2DisabledLookAtList();
                if (_frozenAddedNoGravity.Remove(target))
                    SetTargetNoGravity(target, false);
            }
            else if (!_frozenTargets.ContainsKey(target))
            {
                CaptureFrozenTarget(target);
            }
            nint addr = _memory.FollowFromPointer(target, spec.SpeedOffsets, false);
            if (addr != 0) _memory.Write(addr, clamped <= 0.001f ? FrozenSpeedValue : clamped);
        }
        FrozenTargetsChanged?.Invoke();
    }

    public bool ToggleFreezeTarget()
    {
        nint target = GetTargetPtr();
        var spec = _profile.Target;
        if (target == 0 || spec == null || spec.SpeedOffsets.Length == 0) return false;

        bool result;
        lock (_freezeSync)
        {
            float curSpeed = ReadFloatChain(target, spec.SpeedOffsets);
            bool currentlyFrozen = _frozenTargets.ContainsKey(target) || (curSpeed >= 0f && curSpeed <= 0.001f);
            if (currentlyFrozen)
            {
                _frozenTargets.TryRemove(target, out _);
                if (_frozenAddedAi.Remove(target))
                    ToggleDisableAiForTarget(target, false);
                if (_frozenAddedNoMove.Remove(target))
                {
                    if (UsesDs3StyleBehaviorFlags)
                        SyncDs3ChrBehaviorFlags(target);
                    else
                    {
                        nint nmAddr = GetTargetNoMoveFlagsAddr(target, out byte nmBit);
                        if (nmAddr != 0 && nmBit != 0) _memory.SetBit(nmAddr, nmBit, false);
                    }
                }
                if (_frozenAddedDisableLookAt.Remove(target))
                    SetTargetLookAtDisabled(target, false);
                else if (_profile.IsDs2Engine && _ds2LookAtDisabledList.Contains(target))
                    SyncDs2DisabledLookAtList();
                if (_frozenAddedNoGravity.Remove(target))
                    SetTargetNoGravity(target, false);
                nint addr = _memory.FollowFromPointer(target, spec.SpeedOffsets, false);
                if (addr != 0) _memory.Write(addr, 1.0f);
                result = false;
            }
            else
            {
                CaptureFrozenTarget(target);
                nint addr = _memory.FollowFromPointer(target, spec.SpeedOffsets, false);
                if (addr != 0) _memory.Write(addr, FrozenSpeedValue);
                result = true;
            }
        }
        FrozenTargetsChanged?.Invoke();
        return result;
    }

    public void StepFrozenTargetFrame()
    {
        if (!_memory.IsAttached) return;
        nint target = GetTargetPtr();
        var spec = _profile.Target;
        if (target == 0 || spec == null || spec.SpeedOffsets.Length == 0) return;

        if (!_frozenTargets.ContainsKey(target))
        {
            CaptureFrozenTarget(target);
            nint sp0 = _memory.FollowFromPointer(target, spec.SpeedOffsets, false);
            if (sp0 != 0) _memory.Write(sp0, FrozenSpeedValue);
            return;
        }

        if (Interlocked.CompareExchange(ref _targetStepping, 1, 0) != 0) return;
        _ = Task.Run(() =>
        {
            try
            {
                _steppingTargetPtr = target;
                bool tempEnableAi = (_profile.Id == GameProfile.Sekiro.Id || _profile.Id == GameProfile.DarkSouls3.Id || _profile.IsBbPortEngine) && _frozenAddedAi.Contains(target);
                if (tempEnableAi) ToggleDisableAiForTarget(target, false);
                nint spAddr = _memory.FollowFromPointer(target, spec.SpeedOffsets, false);
                if (spAddr != 0) _memory.Write(spAddr, 1.0f);
                Thread.Sleep(24);
                lock (_freezeSync)
                {
                    if (_memory.IsAttached && _frozenTargets.ContainsKey(target))
                    {
                        if (spAddr != 0) _memory.Write(spAddr, FrozenSpeedValue);
                        if (tempEnableAi) ToggleDisableAiForTarget(target, true);
                        UpdateFrozenTargetPose(target);
                    }
                }
            }
            finally
            {
                _steppingTargetPtr = 0;
                Interlocked.Exchange(ref _targetStepping, 0);
            }
        });
    }

    private void UpdateFrozenTargetPose(nint target)
    {
        var pos = GetPositionForChr(target);
        if (!pos.HasValue) return;
        byte[]? orient32 = null;
        float? yawRad = null;
        if (_profile.IsDs2Engine)
        {
            yawRad = MathF.Atan2(_memory.Read<float>(target + 0x80), _memory.Read<float>(target + 0x88));
        }
        else
        {
            nint phys = _profile.ChrModulesInline
                ? _memory.FollowFromPointer(target, _profile.ChrPhysicsModuleOffset, true)
                : _memory.FollowFromPointer(target, _profile.ChrModulesOffset, _profile.ChrPhysicsModuleOffset, true);
            if (phys >= 0x10000)
            {
                if (_profile.ChrPhysicsCoordsOffset == 0x70)
                {
                    var q = _memory.ReadBytes(phys + 0x50, 32);
                    if (q.Length == 32) orient32 = q;
                }
                else if (EulerYawOffset >= 0)
                {
                    yawRad = _memory.Read<float>(phys + EulerYawOffset);
                }
            }
        }
        _frozenTargets[target] = new FrozenTargetState(pos.Value, orient32, yawRad);
    }

    private void CaptureFrozenTarget(nint target)
    {
        UpdateFrozenTargetPose(target);

        // Disable AI while frozen EXCEPT DSR (resets anim to idle) and DS3 (ChrIns+0x1EE9 bit 0x08 skips ChrIns::Update
        // which hides & scatters Havok ragdoll capsules on freeze/unfreeze; DS3 uses NoMove + Speed=0 instead).
        // In Sekiro, DisableAi is temporarily pulsed off during Frame+1 / Teleport / Rotation so they work cleanly.
        if (_profile.Id != "dsr" && !UsesDs3StyleBehaviorFlags && !IsTargetAiDisabled(target))
        {
            ToggleDisableAiForTarget(target, true);
            _frozenAddedAi.Add(target);
        }
        // Also set NoMove on ER/Nightreign (ChrIns+0x538/+0x550 bit 0x20) and Bloodborne (ChrDataModule+0x200 bit 0x40)
        // so mid-attack turn tracking toward the player stops cleanly.
        // Do NOT set Sekiro's 0x1F40 bit 0x80 on enemies — in Sekiro that bit freezes the visual model update (NoUpdate).
        nint flagsAddr = GetTargetNoMoveFlagsAddr(target, out byte nmBit);
        if (flagsAddr != 0 && nmBit != 0 && (_memory.Read<byte>(flagsAddr) & nmBit) == 0)
        {
            _memory.SetBit(flagsAddr, nmBit, true);
            _frozenAddedNoMove.Add(target);
        }
        // Disable Look-At Twist (head tracking toward player) while frozen in Bloodborne and DS3.
        if (SupportsDisableLookAt && !IsTargetLookAtDisabled(target))
        {
            SetTargetLookAtDisabled(target, true);
            _frozenAddedDisableLookAt.Add(target);
        }
        // Disable gravity while frozen so teleporting a frozen target into mid-air (Noclip) doesn't let Havok pull it downward.
        // Skip for DS3: setting ChrIns+0x1A08 bit 0x40 on DS3 enemies breaks/scatters Havok ragdoll capsules on freeze/unfreeze.
        if (_profile.Id != GameProfile.DarkSouls3.Id && _profile.NoGravityOffset >= 0 && _frozenAddedNoGravity.Add(target))
            SetTargetNoGravity(target, true);
        EnsureFreezePinLoop();
    }

    private void EnsureFreezePinLoop()
    {
        if (Interlocked.CompareExchange(ref _freezePinLoopRunning, 1, 0) != 0) return;
        _ = Task.Run(() =>
        {
            try
            {
                while (_memory.IsAttached && !_frozenTargets.IsEmpty)
                {
                    TickFrozenTargets();
                    Thread.Sleep(_profile.IsDs2Engine || _profile.IsBbPortEngine ? 2 : 8);
                }
            }
            finally
            {
                Interlocked.Exchange(ref _freezePinLoopRunning, 0);
                if (_memory.IsAttached && !_frozenTargets.IsEmpty)
                    EnsureFreezePinLoop();
            }
        });
    }

    private void UnfreezeAllTargets()
    {
        lock (_freezeSync)
        {
            var spec = _profile.Target;
            if (_memory.IsAttached && spec != null && spec.SpeedOffsets.Length > 0)
            {
                foreach (nint t in _frozenTargets.Keys)
                {
                    nint addr = _memory.FollowFromPointer(t, spec.SpeedOffsets, false);
                    if (addr != 0) _memory.Write(addr, 1.0f);
                }
                foreach (nint t in _frozenAddedDisableLookAt)
                    SetTargetLookAtDisabled(t, false);
                foreach (nint t in _frozenAddedAi)
                    ToggleDisableAiForTarget(t, false);
                foreach (nint t in _frozenAddedNoMove)
                {
                    nint nmAddr = GetTargetNoMoveFlagsAddr(t, out byte nmBit);
                    if (nmAddr != 0 && nmBit != 0) _memory.SetBit(nmAddr, nmBit, false);
                }
                foreach (nint t in _frozenAddedNoGravity)
                    SetTargetNoGravity(t, false);
            }
            var frozenNoMoveCopy = _frozenAddedNoMove.ToArray();
            _frozenTargets.Clear();
            _frozenAddedAi.Clear();
            _frozenAddedNoMove.Clear();
            _frozenAddedDisableLookAt.Clear();
            _frozenAddedNoGravity.Clear();
            _ds2SavedGravityScale.Clear();
            if (_memory.IsAttached && UsesDs3StyleBehaviorFlags)
            {
                foreach (nint t in frozenNoMoveCopy)
                    SyncDs3ChrBehaviorFlags(t);
            }
            Interlocked.Exchange(ref _targetStepping, 0);
            _steppingTargetPtr = 0;
        }
        FrozenTargetsChanged?.Invoke();
    }

    private bool IsTargetAiDisabled(nint target)
    {
        var spec = _profile.Target;
        if (spec == null || target == 0) return false;
        if (UsesDs3StyleBehaviorFlags)
            return _ds3AiDisabledTargets.Contains(target);
        if (spec.DisableAiOffsets.Length > 0)
        {
            nint addr = _memory.FollowFromPointer(target, spec.DisableAiOffsets, false);
            return addr != 0 && (_memory.Read<byte>(addr) & spec.DisableAiBit) == spec.DisableAiBit;
        }
        if (_profile.IsDs2Engine && _ds2DisabledAiList.Count > 0)
        {
            nint chrAi = GetDs2ChrAi(target);
            return chrAi != 0 && _ds2DisabledAiList.Contains(chrAi);
        }
        return false;
    }

    private void ToggleDisableAiForTarget(nint target, bool enable)
    {
        var spec = _profile.Target;
        if (target == 0 || spec == null) return;
        if (spec.DisableAiOffsets.Length > 0)
        {
            nint addr = _memory.FollowFromPointer(target, spec.DisableAiOffsets, false);
            if (addr != 0) _memory.SetBit(addr, spec.DisableAiBit, enable);
        }
        else if (_profile.IsDs2Engine && _addresses.Ds2DisableTargetAiHook != 0)
        {
            nint chrAi = GetDs2ChrAi(target);
            if (chrAi == 0) return;
            if (enable)
            {
                if (!InstallDs2DisableAiHook()) return;
                if (!_ds2DisabledAiList.Contains(chrAi))
                {
                    if (_ds2DisabledAiList.Count >= Ds2MaxDisabledAi)
                        _ds2DisabledAiList.RemoveAt(0);
                    _ds2DisabledAiList.Add(chrAi);
                }
            }
            else
            {
                _ds2DisabledAiList.Remove(chrAi);
            }
            SyncDs2DisabledAiList();
        }
    }

    private void PinFrozenChr(nint chrPtr, FrozenTargetState state)
    {
        if (!_memory.IsAttached || chrPtr < 0x10000) return;
        Vector3 pos = state.Pos;
        if (_profile.IsDs2Engine)
        {
            if (state.YawRad.HasValue)
            {
                WriteDs2ChrTransform(chrPtr, pos, state.YawRad.Value);
                return;
            }
            _memory.Write(chrPtr + _profile.ChrPhysicsCoordsOffset, pos);
            nint pF0 = _memory.Read<nint>(chrPtr + 0xF0);
            if (pF0 >= 0x10000)
            {
                _memory.Write(pF0 + 0x50, pos);
                _memory.Write(pF0 + 0x190, pos);
            }
            nint pF8 = _memory.Read<nint>(chrPtr + 0xF8);
            if (pF8 >= 0x10000)
                _memory.Write(pF8 + 0x50, pos);
            WriteDs2HavokPhantomPos(chrPtr, pos);
            return;
        }
        nint phys = _profile.ChrModulesInline
            ? _memory.FollowFromPointer(chrPtr, _profile.ChrPhysicsModuleOffset, true)
            : _memory.FollowFromPointer(chrPtr, _profile.ChrModulesOffset, _profile.ChrPhysicsModuleOffset, true);
        if (phys == 0) return;
        if (_profile.IsBbPortEngine)
        {
            _memory.Write(phys + 0x1C0, pos);
            _memory.Write(phys + 0x1E0, pos);
            _memory.Write(phys + 0x1F0, pos);
            if (state.YawRad.HasValue)
            {
                _memory.Write(phys + 0x1D4, state.YawRad.Value);
                WriteBbBehaviorTransform(chrPtr, pos, state.YawRad.Value);
            }
            _memory.Write(phys + 0x210, (ushort)0x0101);
            _memory.Write(phys + 0x32A, (byte)1);
            return;
        }
        if (state.Orientation32 != null)
            _memory.WriteBytes(phys + 0x50, state.Orientation32);
        if (state.YawRad.HasValue && EulerYawOffset >= 0)
            _memory.Write(phys + EulerYawOffset, state.YawRad.Value);

        // In DS3, avoid hammering phys+0x80/0x90/0x170 every 8ms when the frozen target hasn't drifted,
        // so Havok ragdoll capsules stay synced cleanly without disappearing or scattering.
        if (_profile.Id == GameProfile.DarkSouls3.Id)
        {
            var curPos = _memory.Read<Vector3>(phys + _profile.ChrPhysicsCoordsOffset);
            if (Vector3.DistanceSquared(curPos, pos) < 0.0004f)
                return;
        }

        _memory.Write(phys + _profile.ChrPhysicsCoordsOffset, pos);
        if (_profile.ChrPhysicsCoordsOffset == 0x70)
            _memory.Write(phys + 0x80, pos); // prevPos == pos
        else if (_profile.ChrPhysicsCoordsOffset == 0x80)
        {
            _memory.Write(phys + 0x90, pos);
            if (_profile.Id == GameProfile.Sekiro.Id && state.YawRad.HasValue)
                WriteSekiroModelTransform(chrPtr, pos, state.YawRad.Value);
        }
        else if (_profile.ChrPhysicsCoordsOffset == 0x10)
        {
            _memory.Write(phys + 0x20, pos);
        }
        if (_profile.HavokCoordsOffsets != null)
        {
            nint havokPtr = _memory.FollowFromPointer(phys, _profile.HavokCoordsOffsets, false);
            if (havokPtr != 0) _memory.Write(havokPtr, pos);
        }
    }

    public void ToggleRepeatLastAction(bool enable)
    {
        IsRepeatLastActEnabled = enable;
        if (enable) _loopActId = 0;

        if (_profile.IsDs2Engine && _ds2RepeatFlagAddr != 0)
        {
            _memory.Write(_ds2RepeatFlagAddr, enable ? (byte)1 : (byte)0);
            return;
        }

        var spec = _profile.Target;
        nint target = GetTargetPtr();
        if (target == 0 || spec == null || spec.AiThinkOffsets.Length == 0) return;
        nint aiThink = _memory.FollowFromPointer(target, spec.AiThinkOffsets, true);
        if (aiThink == 0) return;

        if (enable)
        {
            _loopActTarget = target;
            byte last = _memory.Read<byte>(aiThink + spec.LastActOffset);
            if (last > 0) _memory.Write(aiThink + spec.ForceActOffset, last);
        }
        else
        {
            _memory.Write(aiThink + spec.ForceActOffset, (byte)0);
            if (_loopActTarget != 0 && _loopActTarget != target)
            {
                nint prevAi = _memory.FollowFromPointer(_loopActTarget, spec.AiThinkOffsets, true);
                if (prevAi != 0) _memory.Write(prevAi + spec.ForceActOffset, (byte)0);
            }
            _loopActTarget = 0;
        }
    }

    public void SetLoopAction(int actId)
    {
        _loopActId = Math.Max(0, Math.Min(actId, 999999));
        IsRepeatLastActEnabled = false;

        if (_profile.IsDs2Engine && _ds2RepeatFlagAddr != 0 && _ds2LastActAddr != 0)
        {
            if (_loopActId > 0)
            {
                _memory.Write(_ds2LastActAddr, _loopActId);
                _memory.Write(_ds2RepeatFlagAddr, (byte)1);
            }
            else
            {
                _memory.Write(_ds2RepeatFlagAddr, (byte)0);
            }
            return;
        }

        var spec = _profile.Target;
        nint target = GetTargetPtr();
        if (target == 0 || spec == null || spec.AiThinkOffsets.Length == 0) return;
        nint aiThink = _memory.FollowFromPointer(target, spec.AiThinkOffsets, true);
        if (aiThink != 0) _memory.Write(aiThink + spec.ForceActOffset, (byte)Compat.Clamp(_loopActId, 0, 255));
    }

    public void ClearActionOverrides()
    {
        IsRepeatLastActEnabled = false;
        _loopActId = 0;
        if (_profile.IsDs2Engine && _ds2RepeatFlagAddr != 0)
        {
            _memory.Write(_ds2RepeatFlagAddr, (byte)0);
            return;
        }
        var spec = _profile.Target;
        nint target = GetTargetPtr();
        if (target == 0 || spec == null || spec.AiThinkOffsets.Length == 0) return;
        nint aiThink = _memory.FollowFromPointer(target, spec.AiThinkOffsets, true);
        if (aiThink != 0) _memory.Write(aiThink + spec.ForceActOffset, (byte)0);
    }

    private nint ResolveHpTarget(nint target)
    {
        if (target < 0x10000 || _profile.Id != GameProfile.DarkSouls3.Id) return target;
        // DS3 multi-entity bosses (e.g. Slave Knight Gael P1 c6201 -> c6200, Deacons, Abyss Watchers)
        // forward damage to a master boss ChrIns handle at [ChrIns+0x1F90]->[+0x98] (SprjEnemyDamageModule)+0x140.
        nint dmgMod = _memory.FollowFromPointer(target, [0x1F90, 0x98], true);
        if (dmgMod < 0x10000) return target;

        if (_addresses.WorldChrMan != 0)
        {
            nint player = _memory.FollowPointer(_addresses.WorldChrMan, _profile.PlayerInsOffset, true);
            if (player >= 0x10000)
            {
                nint playerDmgMod = _memory.FollowFromPointer(player, [0x1F90, 0x98], true);
                if (playerDmgMod >= 0x10000 && _memory.Read<nint>(dmgMod) == _memory.Read<nint>(playerDmgMod))
                    return target;
            }
        }

        uint refHandle = _memory.Read<uint>(dmgMod + 0x140);
        if ((refHandle & 0xF0000000u) != 0x10000000u) return target;
        uint ownHandle = _memory.Read<uint>(target + 0x08);
        if (refHandle == ownHandle) return target;

        nint referred = ResolveDs3ChrHandle(refHandle);
        if (referred < 0x10000 || referred == target) return target;
        if (_memory.Read<uint>(referred + 0x08) != refHandle) return target;

        var spec = _profile.Target;
        if (spec == null || spec.MaxHpOffsets.Length == 0) return target;
        int maxHp = ReadIntChain(referred, spec.MaxHpOffsets);
        return maxHp > 0 && maxHp < 10_000_000 ? referred : target;
    }

    private void WriteHp(nint target, int hp)
    {
        if (_profile.Target == null || _profile.Target.HpOffsets.Length == 0) return;
        nint hpTarget = ResolveHpTarget(target);
        nint addr = _memory.FollowFromPointer(hpTarget, _profile.Target.HpOffsets, false);
        if (addr != 0) _memory.Write(addr, hp);
    }

    private int ReadIntChain(nint ptr, int[] offsets)
    {
        if (offsets.Length == 0) return 0;
        nint addr = _memory.FollowFromPointer(ptr, offsets, false);
        return addr != 0 ? _memory.Read<int>(addr) : 0;
    }

    private float ReadFloatChain(nint ptr, int[] offsets)
    {
        if (offsets.Length == 0) return 0f;
        nint addr = _memory.FollowFromPointer(ptr, offsets, false);
        return addr != 0 ? _memory.Read<float>(addr) : 0f;
    }

    private bool InstallLockedTargetHook()
    {
        if (_profile.Id == "dsr")
            return _addresses.LockedTargetHook != 0 && _addresses.WorldChrMan != 0;
        if (_profile.Id == "ds3" || _profile.IsBbPortEngine)
            return _addresses.LockTgtMan != 0 && _addresses.WorldChrMan != 0;
        if (_lockedTargetCave != 0) return true;
        var spec = _profile.Target;
        if (spec == null || _addresses.LockedTargetHook == 0 || _origLockedTarget == null || _origLockedTarget.Length < 5)
            return false;

        var cave = _memory.AllocateNear(_addresses.LockedTargetHook, 64);
        if (cave == 0) return false;

        nint targetSlot = cave + 0x30;
        _memory.Write<nint>(targetSlot, 0);

        var code = new List<byte>(32);
        int saveDispPos;
        int saveInstrStart;
        int saveInstrLen = 7;

        switch (spec.LockedTargetReg)
        {
            case LockedTargetReg.AfterOrigRax:
                code.AddRange(_origLockedTarget);
                saveInstrStart = code.Count;
                code.AddRange([0x48, 0x89, 0x05, 0, 0, 0, 0]); // mov [rip+slot], rax
                saveDispPos = saveInstrStart + 3;
                break;
            case LockedTargetReg.BeforeOrigRax:
                saveInstrStart = code.Count;
                code.AddRange([0x48, 0x89, 0x05, 0, 0, 0, 0]); // mov [rip+slot], rax
                saveDispPos = saveInstrStart + 3;
                code.AddRange(_origLockedTarget);
                break;
            case LockedTargetReg.BeforeOrigRdi:
                saveInstrStart = code.Count;
                code.AddRange([0x48, 0x89, 0x3D, 0, 0, 0, 0]); // mov [rip+slot], rdi
                saveDispPos = saveInstrStart + 3;
                code.AddRange(_origLockedTarget);
                break;
            case LockedTargetReg.BeforeOrigRbpNonZero:
                code.AddRange([0x48, 0x85, 0xED, 0x74, 0x07]); // test rbp, rbp; jz +7
                saveInstrStart = code.Count;
                code.AddRange([0x48, 0x89, 0x2D, 0, 0, 0, 0]); // mov [rip+slot], rbp
                saveDispPos = saveInstrStart + 3;
                code.AddRange(_origLockedTarget);
                break;
            default:
                _memory.FreeMemory(cave);
                return false;
        }

        int jmpStart = code.Count;
        code.AddRange([0xE9, 0, 0, 0, 0]);

        var bytes = code.ToArray();
        PatchRel32(bytes, cave, saveInstrStart, saveInstrLen, saveDispPos, targetSlot);
        PatchRel32(bytes, cave, jmpStart, 5, jmpStart + 1, _addresses.LockedTargetHook + _origLockedTarget.Length);
        _memory.WriteBytes(cave, bytes);

        var patch = new byte[_origLockedTarget.Length];
        patch[0] = 0xE9;
        Buffer.BlockCopy(BitConverter.GetBytes((int)((long)cave - ((long)_addresses.LockedTargetHook + 5))), 0, patch, 1, 4);
        for (int i = 5; i < patch.Length; i++) patch[i] = 0x90;

        _memory.WriteBytes(_addresses.LockedTargetHook, patch, protect: true);
        _lockedTargetCave = cave;
        _lockedTargetPtrAddr = targetSlot;
        return true;
    }

    private void UninstallLockedTargetHook()
    {
        if (_profile.Id == "dsr" || _profile.Id == "ds3") return;
        if (_memory.IsAttached && _addresses.LockedTargetHook != 0 && _origLockedTarget != null)
            _memory.WriteBytes(_addresses.LockedTargetHook, _origLockedTarget, protect: true);
        if (_lockedTargetCave == 0) return;
        Thread.Sleep(20);
        _memory.FreeMemory(_lockedTargetCave);
        _lockedTargetCave = 0;
        _lockedTargetPtrAddr = 0;
        _dsrLastTarget = 0;
        if (_bbLookAtDisabledList.Count > 0)
        {
            _bbLookAtDisabledList.Clear();
            SyncBbDisabledLookAtList();
        }
        if (_ds2LookAtDisabledList.Count > 0)
        {
            _ds2LookAtDisabledList.Clear();
            SyncDs2DisabledLookAtList();
        }
    }

    private void InstallDs2ActHook()
    {
        if (_ds2ActCave != 0 || _addresses.Ds2SetCurrentActHook == 0 || _origDs2Act == null || _lockedTargetPtrAddr == 0)
            return;

        var cave = _memory.AllocateNear(_addresses.Ds2SetCurrentActHook, 192);
        if (cave == 0) return;

        nint repeatFlagAddr = cave + 0xA0;
        nint lastActAddr = cave + 0xA4;
        nint noAttackFlagAddr = cave + 0xA8;
        _memory.Write(repeatFlagAddr, (byte)0);
        _memory.Write(lastActAddr, 0);
        _memory.Write(noAttackFlagAddr, (byte)0);

        // DS2 SetCurrentAct (0x4264A0) hook: supports NoAttack, RepeatLastAction, LoopAction
        var asm = new List<byte>(128);
        void Emit(params byte[] b) => asm.AddRange(b);

        Emit(0x50);                                         // push rax
        int loadTargetPos = asm.Count;
        Emit(0x48, 0x8B, 0x05, 0, 0, 0, 0);                 // mov rax, [lockedTargetPtrAddr]
        Emit(0x48, 0x85, 0xC0);                             // test rax, rax
        int jzOrig1 = asm.Count; Emit(0x74, 0x00);          // jz orig
        Emit(0x48, 0x8B, 0x80, 0xE8, 0x00, 0x00, 0x00);     // mov rax, [rax+0xE8]
        Emit(0x48, 0x85, 0xC0);                             // test rax, rax
        int jzOrig2 = asm.Count; Emit(0x74, 0x00);          // jz orig
        Emit(0x48, 0x8B, 0x40, 0x18);                       // mov rax, [rax+0x18]
        Emit(0x48, 0x85, 0xC0);                             // test rax, rax
        int jzOrig3 = asm.Count; Emit(0x74, 0x00);          // jz orig
        Emit(0x48, 0x8B, 0x40, 0x20);                       // mov rax, [rax+0x20]
        Emit(0x48, 0x39, 0xC8);                             // cmp rax, rcx
        int jneOrig = asm.Count; Emit(0x75, 0x00);          // jne orig

        // Check NoAttack flag -> skip setting current act entirely
        int cmpNoAtkPos = asm.Count;
        Emit(0x80, 0x3D, 0, 0, 0, 0, 0x01);                 // cmp byte [noAttackFlagAddr], 1
        int jneCheckAct = asm.Count; Emit(0x75, 0x00);      // jne check_act
        Emit(0x58, 0xC3);                                   // pop rax; ret

        // check_act: ignore non-positive acts (0 / -1 = idle/reset) so they never overwrite lastActAddr or break reset
        int checkActLbl = asm.Count;
        Emit(0x85, 0xD2);                                   // test edx, edx
        int jleOrig = asm.Count; Emit(0x7E, 0x00);          // jle orig

        // check_repeat:
        int cmpRepeatPos = asm.Count;
        Emit(0x80, 0x3D, 0, 0, 0, 0, 0x01);                 // cmp byte [repeatFlagAddr], 1
        int jneSaveAct = asm.Count; Emit(0x75, 0x00);       // jne save_act
        int loadLastActPos = asm.Count;
        Emit(0x8B, 0x05, 0, 0, 0, 0);                       // mov eax, [lastActAddr]
        Emit(0x85, 0xC0);                                   // test eax, eax
        int jleOrig2 = asm.Count; Emit(0x7E, 0x00);         // jle orig (nothing saved yet -> don't force 0)
        Emit(0x83, 0x89, 0x50, 0x03, 0x00, 0x00, 0x01);     // or dword [rcx+0x350], 1
        Emit(0x89, 0x81, 0x5C, 0x03, 0x00, 0x00);           // mov [rcx+0x35C], eax
        Emit(0x58, 0xC3);                                   // pop rax; ret

        // save_act: only record combat/attack acts (>= 10) so walking/idle acts (1..9) don't overwrite Last Act
        int saveActLbl = asm.Count;
        Emit(0x83, 0xFA, 0x0A);                             // cmp edx, 10
        int jlOrigSave = asm.Count; Emit(0x7C, 0x00);       // jl orig
        int saveLastActPos = asm.Count;
        Emit(0x89, 0x15, 0, 0, 0, 0);                       // mov [lastActAddr], edx

        // orig:
        int origLbl = asm.Count;
        Emit(0x58);                                         // pop rax
        Emit(0x83, 0x89, 0x50, 0x03, 0x00, 0x00, 0x01);     // or dword [rcx+0x350], 1
        Emit(0x89, 0x91, 0x5C, 0x03, 0x00, 0x00);           // mov [rcx+0x35C], edx
        Emit(0xC3);                                         // ret

        asm[jzOrig1 + 1] = (byte)(origLbl - (jzOrig1 + 2));
        asm[jzOrig2 + 1] = (byte)(origLbl - (jzOrig2 + 2));
        asm[jzOrig3 + 1] = (byte)(origLbl - (jzOrig3 + 2));
        asm[jneOrig + 1] = (byte)(origLbl - (jneOrig + 2));
        asm[jneCheckAct + 1] = (byte)(checkActLbl - (jneCheckAct + 2));
        asm[jleOrig + 1] = (byte)(origLbl - (jleOrig + 2));
        asm[jleOrig2 + 1] = (byte)(origLbl - (jleOrig2 + 2));
        asm[jneSaveAct + 1] = (byte)(saveActLbl - (jneSaveAct + 2));
        asm[jlOrigSave + 1] = (byte)(origLbl - (jlOrigSave + 2));

        byte[] code = asm.ToArray();
        PatchRel32(code, cave, loadTargetPos, 7, loadTargetPos + 3, _lockedTargetPtrAddr);
        PatchRel32(code, cave, cmpNoAtkPos, 7, cmpNoAtkPos + 2, noAttackFlagAddr);
        PatchRel32(code, cave, cmpRepeatPos, 7, cmpRepeatPos + 2, repeatFlagAddr);
        PatchRel32(code, cave, loadLastActPos, 6, loadLastActPos + 2, lastActAddr);
        PatchRel32(code, cave, saveLastActPos, 6, saveLastActPos + 2, lastActAddr);
        _memory.WriteBytes(cave, code);

        byte[] jmp = new byte[14];
        jmp[0] = 0xE9;
        Buffer.BlockCopy(BitConverter.GetBytes((int)((long)cave - ((long)_addresses.Ds2SetCurrentActHook + 5))), 0, jmp, 1, 4);
        for (int i = 5; i < jmp.Length; i++) jmp[i] = 0x90;
        _memory.WriteBytes(_addresses.Ds2SetCurrentActHook, jmp, protect: true);

        _ds2ActCave = cave;
        _ds2RepeatFlagAddr = repeatFlagAddr;
        _ds2LastActAddr = lastActAddr;
        _ds2NoAttackFlagAddr = noAttackFlagAddr;
        _ds2NoAttackEnabled = false;
    }

    private void UninstallDs2ActHook()
    {
        _ds2NoAttackEnabled = false;
        if (_memory.IsAttached && _addresses.Ds2SetCurrentActHook != 0 && _origDs2Act != null)
            _memory.WriteBytes(_addresses.Ds2SetCurrentActHook, _origDs2Act, protect: true);
        if (_ds2ActCave == 0) return;
        Thread.Sleep(20);
        _memory.FreeMemory(_ds2ActCave);
        _ds2ActCave = 0;
        _ds2RepeatFlagAddr = 0;
        _ds2LastActAddr = 0;
        _ds2NoAttackFlagAddr = 0;
    }

    private nint GetDs2ChrAi(nint target)
    {
        if (target == 0) return 0;
        return _memory.FollowFromPointer(target, Ds2ChrAiOffsets, true);
    }

    private bool InstallDs2DisableAiHook()
    {
        if (_ds2DisableAiCave != 0) return true;
        if (_addresses.Ds2DisableTargetAiHook == 0 || _origDs2DisableAi == null || _origDs2DisableAi.Length < 6)
            return false;

        var cave = _memory.AllocateNear(_addresses.Ds2DisableTargetAiHook, 256);
        if (cave == 0) return false;

        nint countAddr = cave + 0x58;
        nint listAddr = cave + 0x60;
        _memory.Write(countAddr, 0);

        // Hook at 0x423397 (6 bytes: mov rdx, rdi; mov rcx, rbx):
        //   0x00: mov ecx, [rip+count]
        //   0x06: test ecx, ecx
        //   0x08: jle call_orig (0x1E)
        //   0x0A: lea rdx, [rip+list]
        //   0x11: cmp [rdx], rbx
        //   0x14: je skip_call (0x29)
        //   0x16: add rdx, 8
        //   0x1A: dec ecx
        //   0x1C: jnz 0x11
        // call_orig (0x1E):
        //   0x1E: mov rdx, rdi
        //   0x21: mov rcx, rbx
        //   0x24: jmp hookSite + 6 (call [rax+0x38])
        // skip_call (0x29):
        //   0x29: jmp hookSite + 9 (mov rbx, [rbx+0x10])
        byte[] code =
        [
            0x8B, 0x0D, 0, 0, 0, 0,             // @0x00: mov ecx, [countAddr]
            0x85, 0xC9,                         // @0x06: test ecx, ecx
            0x7E, 0x14,                         // @0x08: jle 0x1E
            0x48, 0x8D, 0x15, 0, 0, 0, 0,       // @0x0A: lea rdx, [listAddr]
            0x48, 0x39, 0x1A,                   // @0x11: cmp [rdx], rbx
            0x74, 0x13,                         // @0x14: je 0x29
            0x48, 0x83, 0xC2, 0x08,             // @0x16: add rdx, 8
            0xFF, 0xC9,                         // @0x1A: dec ecx
            0x75, 0xF3,                         // @0x1C: jnz 0x11
            0x48, 0x8B, 0xD7,                   // @0x1E: mov rdx, rdi
            0x48, 0x8B, 0xCB,                   // @0x21: mov rcx, rbx
            0xE9, 0, 0, 0, 0,                   // @0x24: jmp hookSite + 6
            0xE9, 0, 0, 0, 0                    // @0x29: jmp hookSite + 9
        ];
        PatchRel32(code, cave, 0x00, 6, 0x02, countAddr);
        PatchRel32(code, cave, 0x0A, 7, 0x0D, listAddr);
        PatchRel32(code, cave, 0x24, 5, 0x25, _addresses.Ds2DisableTargetAiHook + 6);
        PatchRel32(code, cave, 0x29, 5, 0x2A, _addresses.Ds2DisableTargetAiHook + 9);
        _memory.WriteBytes(cave, code);

        byte[] jmp = [0xE9, 0, 0, 0, 0, 0x90];
        Buffer.BlockCopy(BitConverter.GetBytes((int)((long)cave - ((long)_addresses.Ds2DisableTargetAiHook + 5))), 0, jmp, 1, 4);
        _memory.WriteBytes(_addresses.Ds2DisableTargetAiHook, jmp, protect: true);

        _ds2DisableAiCave = cave;
        _ds2DisableAiCountAddr = countAddr;
        _ds2DisableAiListAddr = listAddr;
        return true;
    }

    private void SyncDs2DisabledAiList()
    {
        if (!_memory.IsAttached || _ds2DisableAiCountAddr == 0 || _ds2DisableAiListAddr == 0) return;
        _memory.Write(_ds2DisableAiCountAddr, 0);
        for (int i = 0; i < _ds2DisabledAiList.Count; i++)
            _memory.Write(_ds2DisableAiListAddr + i * 8, _ds2DisabledAiList[i]);
        _memory.Write(_ds2DisableAiCountAddr, _ds2DisabledAiList.Count);
    }

    private void UninstallDs2DisableAiHook()
    {
        _ds2DisabledAiList.Clear();
        if (_memory.IsAttached && _ds2DisableAiCountAddr != 0)
            _memory.Write(_ds2DisableAiCountAddr, 0);
        if (_memory.IsAttached && _addresses.Ds2DisableTargetAiHook != 0 && _origDs2DisableAi != null)
            _memory.WriteBytes(_addresses.Ds2DisableTargetAiHook, _origDs2DisableAi, protect: true);
        if (_ds2DisableAiCave == 0) return;
        Thread.Sleep(20);
        _memory.FreeMemory(_ds2DisableAiCave);
        _ds2DisableAiCave = 0;
        _ds2DisableAiCountAddr = 0;
        _ds2DisableAiListAddr = 0;
    }

    private static void PatchRel32(byte[] buf, nint codeBase, int instrOff, int instrLen, int dispOff, nint target)
    {
        int rel = (int)((long)target - ((long)codeBase + instrOff + instrLen));
        Buffer.BlockCopy(BitConverter.GetBytes(rel), 0, buf, dispOff, 4);
    }
}
