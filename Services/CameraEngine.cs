using System.Diagnostics;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Numerics;
using System.Reflection;
using FromCam.Core;
using FromCam.Input;
using FromCam.Memory;

namespace FromCam.Services;

public sealed class CameraEngine : IDisposable
{
    private readonly MemoryClient _memory = new();
    private readonly CameraInputController _input;
    public TargetEngine Target { get; }

    private GameProfile _profile = GameProfile.EldenRing;
    private ResolvedAddresses _addresses = new();
    private byte? _savedMotionBlur;
    private int? _savedDsrBlur;
    private int? _savedDsrAaMode;
    private byte[]? _origEnableFreeCam;
    private byte[]? _origFollowCamWrite1;
    private byte[]? _origFollowCamWrite2;
    private byte[]? _origFollowCamWrite3;
    private byte[]? _origChrCamWrite;
    private byte[]? _origWorldStepDisp;
    private byte[]? _origSetActionRequested;
    private byte[]? _origNoLogo;
    private byte[]? _origNoLogoFade;
    private byte[]? _origUpdateCoords;
    private byte[]? _origInAirTimer;
    private byte[]? _origCanFastTravel;
    private byte[]? _origOpenMap;
    private byte[]? _origCloseMap;
    private byte[]? _origUnlockEverdarks;
    private byte[]? _origNoSkillCooldown;
    private byte[]? _origNoUltimateCooldown;
    private byte[]? _origDsrDrawHook;
    private byte[]? _origDsrHgCmdHook;
    private byte[]? _origDebugFont;
    private byte[]? _origSekiroMbCall;
    private byte[]? _origDs2SpeedHook;
    private byte[]? _origBbSpeedHook;
    private byte[]? _origBbWorldStepDtHook;
    private byte[]? _origDs2PlayerNoDamage;
    private byte[]? _origDs2Silent;
    private byte[]? _origDs2Hidden;
    private byte[]? _origDs2NoHit;
    private byte[]? _origDs2HideMap;
    private byte[]? _origDs2HideChr;
    private byte[]? _origDs2FasterMenu;
    private byte[]? _origFovHook;
    private byte[]? _origDamageMultHook;
    private nint _damageMultCave;
    private byte[]? _origRagdollDrawCall;
    private byte[]? _origKillplaneDrawCall;
    private nint _killplaneFilterCave;
    private int _killplaneMaskOffset;
    private bool _hideMapAutoEnabledByGeometry;
    private byte[]?[]? _origRagdollExtraPatches;
    private byte[]?[]? _origCamAutoRotate;
    private float[]? _origDs2CamAutoRotate;
    private byte[]? _origCaBytes;
    private byte[]? _origCaExtraBytes;
    private byte? _savedHudType;
    private Dictionary<int, bool>? _savedDsrBonfireFlags;
    private int _frameStepping;
    private float _frozenTimeHours = 12f;
    private float _currentFov;
    private float _targetFov;
    private int _fovAnimRunning;
    private readonly List<(nint Addr, byte[] Orig)> _savedLodParamRows = new();
    public nint Ds2NoclipTargetAddr => _ds2NoclipTargetAddr;
    private nint _ds2NoclipTargetAddr;
    private nint _noclipCave;
    private nint _dsrStepCave;
    private nint _ds2SpeedCave;
    private nint _bbSpeedCave;
    private nint _bbWorldStepDtCave;
    private nint _ds2NoDamageCave;
    private nint _ds2FasterMenuCave;
    private nint _fovCave;
    private nint _ragdollDistCave;
    private nint _ds2RagdollDistCave;
    private nint _ds2DrawBase;
    private MemoryMappedFile? _ds2DrawMmf;
    private MemoryMappedViewAccessor? _ds2DrawView;
    private int _ds2DrawInjectedPid;
    private bool _ds2DepthStateRecreated;
    private bool? _isDs2LightingEngine;
    private bool _ds2LeD3dBypassed;
    private nint _ds2LeKeyWriteAddr;
    private byte[]? _origDs2LeKeyWrite;
    private bool _ds2LePostVarsScanned;
    private nint _ds2LeJitterPatchAddr;
    private byte[]? _origDs2LeJitterBytes;
    private byte[]? _patchedDs2LeJitterBytes;
    private nint _ds2LeMotionBlurModeAddr;
    private int? _savedDs2LeMotionBlurMode;
    private byte[]? _ds2FrozenCamMat;
    private byte[]? _ds2FrozenCamMat64;
    private byte[]? _ds2PlayerCamMat;
    private byte[]? _ds2PlayerCamMat64;
    private FromCam.UI.Ds2OverlayWindow? _ds2Overlay;
    private FromCam.UI.BbOverlayWindow? _bbOverlay;
    private nint _dsrDrawCave;
    private bool _dsrDrawHookInstalled;
    private nint _dsrNoHitVtSlot;
    private nint _dsrNoHitOrigFn;
    private nint _dsrNoHitCave;
    private long _lastScanAttemptMs;
    private bool _hasActivatedFreeCamInSession;
    private CameraKeyframe? _lastFreeCamKeyframe;
    private bool _wasLoaded;
    private int _fastNoLogoPid;
    private int _borderlessTickCounter;

    private enum BossWarpStage { Idle, Armed, WaitingForExpedition, WarpedToBossArena }
    private BossWarpStage _bossWarpStage = BossWarpStage.Idle;
    private CancellationTokenSource? _expeditionWarpCts;

    private static readonly long[] NightreignExpeditionFlags =
    [
        110, 150, 151, 152, 153, 154, 155, 156,
        170, 171, 172, 173, 174, 175, 176, 115, 160,
        135, 161, 181, 136, 162
    ];

    public bool IsAttached => _memory.IsAttached && _addresses.IsReady;
    public bool IsAttachAccessDenied => !_memory.IsAttached && _memory.LastAttachAccessDenied;
    public bool IsUnsupportedVersion { get; private set; }
    public bool IsGameLoaded => IsAttached && GetPlayerIns() != 0;
    public bool IsGameForeground()
    {
        if (!_memory.IsAttached) return false;
        IntPtr fg = GetForegroundWindow();
        if (fg == IntPtr.Zero) return false;
        GetWindowThreadProcessId(fg, out uint fgPid);
        return fgPid == (uint)_memory.ProcessId;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool GetClientRect(IntPtr hWnd, out WinRect lpRect);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool ClientToScreen(IntPtr hWnd, ref WinPoint lpPoint);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool ClipCursor(ref WinRect lpRect);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool ClipCursor(IntPtr lpRect);

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct WinRect { public int Left, Top, Right, Bottom; }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct WinPoint { public int X, Y; }

    private bool _ds3CursorClipped;

    private void ReleaseDs3CursorClip()
    {
        if (!_ds3CursorClipped) return;
        _ds3CursorClipped = false;
        ClipCursor(IntPtr.Zero);
    }

    private void UpdateDs3CursorClip()
    {
        if (!_memory.IsAttached || _profile.Id != GameProfile.DarkSouls3.Id || !IsFreezeWorldEnabled)
        {
            ReleaseDs3CursorClip();
            return;
        }
        IntPtr fg = GetForegroundWindow();
        if (fg == IntPtr.Zero)
        {
            ReleaseDs3CursorClip();
            return;
        }
        GetWindowThreadProcessId(fg, out uint fgPid);
        if (fgPid != (uint)_memory.ProcessId)
        {
            ReleaseDs3CursorClip();
            return;
        }
        if (GetClientRect(fg, out var cr) && cr.Right > cr.Left && cr.Bottom > cr.Top)
        {
            var tl = new WinPoint { X = cr.Left, Y = cr.Top };
            var br = new WinPoint { X = cr.Right, Y = cr.Bottom };
            if (ClientToScreen(fg, ref tl) && ClientToScreen(fg, ref br))
            {
                var screenRect = new WinRect { Left = tl.X, Top = tl.Y, Right = br.X, Bottom = br.Y };
                ClipCursor(ref screenRect);
                _ds3CursorClipped = true;
            }
        }
    }
    public bool IsGamepadConnected => _input.IsGamepadConnected;
    public GameProfile ActiveProfile => _profile;
    public bool SupportsWarpAnywhere => _profile.CanFastTravelPattern != null;
    public bool SupportsOneHitKill => _profile.DbgExterminateOffset >= 0 || _profile.DamageMultKind is DamageMultHookKind.Ds2SubHp or DamageMultHookKind.DesApplyDamage;
    public bool SupportsPlayerDamageMult => _profile.DamageMultHookPattern != null ||
        _profile.FixedDamageMultHookRva != 0 ||
        (_profile.DamageMultKind == DamageMultHookKind.Ds3AtkParam && _profile.SoloParamRepositoryPattern != null);
    public bool SupportsUnlockBonfires =>
        (_profile.Id == GameProfile.DarkSoulsRemastered.Id && _profile.EventFlagsPattern != null) ||
        (_profile.Id == GameProfile.DarkSouls2Sotfs.Id && _profile.WorldChrManPattern != null) ||
        (_profile.Id == GameProfile.EldenRing.Id && _profile.MapDebugFlagsPattern != null) ||
        (_profile.Id == GameProfile.Sekiro.Id && _profile.EventFlagsPattern != null) ||
        (_profile.Id == GameProfile.DarkSouls3.Id && _profile.EventFlagsPattern != null) ||
        (_profile.Id == GameProfile.Bloodborne.Id && _profile.FixedVirtualMemFlagRva != 0);
    public bool SupportsBossRespawn => BossCatalog.GetBosses(_profile.Id).Count > 0 &&
        ((_profile.Id == GameProfile.DarkSoulsRemastered.Id && _profile.EventFlagsPattern != null) ||
         (_profile.Id == GameProfile.DarkSouls2Sotfs.Id && _profile.WorldChrManPattern != null) ||
         (_profile.Id == GameProfile.EldenRing.Id && _profile.VirtualMemFlagPattern != null) ||
         (_profile.Id == GameProfile.Sekiro.Id && _profile.EventFlagsPattern != null) ||
         (_profile.Id == GameProfile.DarkSouls3.Id && _profile.EventFlagsPattern != null) ||
         (_profile.Id == GameProfile.Bloodborne.Id && _profile.FixedVirtualMemFlagRva != 0));
    public bool SupportsNoLogo => _profile.NoLogoPattern != null;
    public bool SupportsUnlockEverdarks => _profile.UnlockEverdarksPattern != null;
    public bool SupportsUnlimitedAbilities => _profile.NoSkillCooldownPattern != null && _profile.NoUltimateCooldownPattern != null;
    public bool SupportsInstantBossFight => _profile.Id == GameProfile.Nightreign.Id && _profile.EmevdSwitchPattern != null;
    public bool SupportsWeather => _profile.EmevdSwitchPattern != null;
    public bool SupportsHitboxes => _profile.DamageManagerPattern != null || _profile.NeedsDsrDebugDrawHook || _profile.IsDs2Engine;
    public bool SupportsRagdoll => _profile.WorldHitManPattern != null || _profile.NeedsDsrDebugDrawHook || _profile.IsDs2Engine || _profile.IsBbPortEngine;
    public bool SupportsCollision => (_profile.WorldHitManPattern != null && _profile.CollisionOffsets.Length > 0) || _profile.IsDs2Engine;
    public bool SupportsGeometry => (SupportsCollision && _profile.KillplaneDrawCallPattern != null) || _profile.IsDs2Engine;
    public bool SupportsGroupMask => _profile.GroupMaskPattern != null || _profile.FixedGroupMaskRva != 0 || _profile.Ds2HideMapPatchPattern != null;
    public bool SupportsHideMap => ((_profile.GroupMaskPattern != null || _profile.FixedGroupMaskRva != 0) && _profile.HideMapOffsets.Length > 0) || _profile.Ds2HideMapPatchPattern != null;
    public bool SupportsHideSfx => ((_profile.GroupMaskPattern != null || _profile.FixedGroupMaskRva != 0) && _profile.HideSfxOffset >= 0) || _profile.IsDs2Engine;
    public bool SupportsHideObjects => (_profile.GroupMaskPattern != null || _profile.FixedGroupMaskRva != 0) && _profile.HideObjectsOffset >= 0;
    public bool SupportsHideGrass => (_profile.GroupMaskPattern != null || _profile.FixedGroupMaskRva != 0) && _profile.HideGrassOffsets.Length > 0;
    public bool SupportsHideExtraObjects => (_profile.GroupMaskPattern != null || _profile.FixedGroupMaskRva != 0) && _profile.HideExtraObjectsOffsets.Length > 0;
    public bool SupportsRestoreHumanForm => _profile.IsDesPortEngine;
    public bool SupportsBonfireWarp =>
        (_profile.BonfireWarpPattern != null && (_profile.ChrClassBasePattern != null || _profile.IsDs2Engine || (_profile.Id == GameProfile.EldenRing.Id && _profile.GameManPattern != null))) ||
        _profile.FixedBbWarpRestartRva != 0;
    public bool SupportsBorderlessWindow => _profile.SupportsBorderlessWindow;
    public bool SupportsFasterMenu => _profile.Ds2FasterMenuHookPattern != null;
    public bool SupportsDisableDoubleClick => _profile.Ds2KatanaMainAppPattern != null;
    public bool SupportsDisableCamAutoRotate => _profile.CamAutoRotatePatches.Length > 0 || _profile.IsDs2Engine || _profile.DesCameraModeRva != 0;
    public bool SupportsHideHud => _profile.IsDs2Engine || _profile.HideHudPatch != null || ((_profile.GameDataManPattern != null || _profile.FixedGameDataManRva != 0) && _profile.GameDataOptionsOffset >= 0);
    public bool SupportsVignette => _profile.VignettePatch != null;
    public bool SupportsNoBlur =>
        _profile.GxEnableMotionBlurOffset != 0 ||
        _profile.SekiroMotionBlurCallPattern != null ||
        _profile.Ds3MotionBlurPatchPattern != null ||
        _profile.Ds2MotionBlurExecPattern != null ||
        _profile.DsrDisplayConfigPattern != null ||
        _profile.IsBbPortEngine;
    public bool SupportsChromaticAberration => _profile.ChromaticAberrationPatch != null;
    public bool SupportsNoBlackBars => _profile.NoBlackBarsPatch != null;
    public bool SupportsHigherLods => _profile.HigherLodsPatch != null ||
        (_profile.SoloParamRepositoryPattern != null && (_profile.GrassLodParamIndex >= 0 || _profile.PartsDrawParamIndex >= 0));
    public bool SupportsBlockModHotkeys => _profile.IsDs2Engine;
    public bool SupportsTimeOfDay => _profile.WorldAreaTimePattern != null;
    public bool SupportsUnlockFps => _profile.UnlockFpsPatches.Length > 0;
    public bool SupportsInvisible => !_profile.IsDesPortEngine;
    public bool SupportsFreeCamTargetLock => !_profile.IsDesPortEngine;
    public bool SupportsEnemyTab => !_profile.IsDesPortEngine;
    public bool SupportsVisualsTab => SupportsHitboxes || SupportsRagdoll || SupportsCollision || SupportsGeometry || SupportsGroupMask || SupportsHideHud;
    public CameraPathEngine PathEngine => _input.PathEngine;

    public bool IsFreeCamEnabled { get; private set; }
    public bool IsAllowPlayerMovementEnabled { get; private set; }
    public bool IsRememberFreeCamPosEnabled { get; private set; } = false;
    public bool IsTargetHookDesired { get; private set; } = true;
    public bool IsCamFollowPlayerEnabled { get; private set; }
    public bool IsCamLockAngleEnabled { get; private set; }
    public bool IsCamLookAtTargetEnabled { get; private set; }
    public bool IsTargetCamEnabled { get; private set; }
    public bool IsTargetCamDynamicEnabled { get; private set; } = true;
    private nint _pinnedTargetCamPtr;
    public bool IsNoclipEnabled { get; private set; }
    public bool IsFreezeWorldEnabled { get; private set; }
    public bool IsGameSpeedEnabled { get; private set; }
    public bool IsGodModeEnabled { get; private set; }
    public bool IsNoHitEnabled { get; private set; }
    public bool IsOneHitKillEnabled { get; private set; }
    public bool IsInvisibleEnabled { get; private set; }
    public bool IsWarpAnywhereEnabled { get; private set; }
    public bool IsUnlockBonfiresEnabled { get; private set; }
    public bool IsIncludeStatsEnabled { get; private set; }
    public bool SupportsPlayerStats => _profile.Target != null && _profile.Target.HpOffsets.Length > 0;
    public sealed record SavedPositionSlot(Vector3 Position, int? Hp);
    private readonly SavedPositionSlot?[] _savedPositions = new SavedPositionSlot?[2];
    public bool IsUnlockEverdarksEnabled { get; private set; }
    public bool IsUnlimitedAbilitiesEnabled { get; private set; }
    public bool IsInstantBossFightEnabled { get; private set; }
    public bool IsDrawHitboxesEnabled { get; private set; }
    public bool IsDrawRagdollEnabled { get; private set; }
    public bool IsDrawCollisionEnabled { get; private set; }
    public bool IsDrawGeometryEnabled { get; private set; }
    public bool IsHideMapEnabled { get; private set; }
    public bool IsHideCharactersEnabled { get; private set; }
    public bool IsHideSfxEnabled { get; private set; }
    public bool IsHideObjectsEnabled { get; private set; }
    public bool IsHideGrassEnabled { get; private set; }
    public bool IsHideExtraObjectsEnabled { get; private set; }
    public bool IsBorderlessWindowEnabled { get; private set; }
    public bool IsFasterMenuEnabled { get; private set; }
    public bool IsDisableDoubleClickEnabled { get; private set; } = true;
    public bool IsDisableCamAutoRotateEnabled { get; private set; }
    public bool IsHideHudEnabled { get; private set; }
    public bool IsNoVignetteEnabled { get; private set; }
    public bool IsNoBlurEnabled { get; private set; } = true;
    public bool IsNoChromaticAberrationEnabled { get; private set; }
    public bool IsNoBlackBarsEnabled { get; private set; }
    public bool IsHigherLodsEnabled { get; private set; }
    public bool IsBlockModHotkeysEnabled { get; private set; } = true;
    public bool IsFreezeTimeEnabled { get; private set; }
    public sbyte CurrentWeatherType { get; private set; }
    public bool IsUnlockFpsEnabled { get; private set; }

    public event Action? StateChanged;

    public CameraEngine()
    {
        _input = new CameraInputController(_memory);
        _input.SetPathFovCallback(fov => ApplyFovMemory(fov));
        _input.SetWheelFovCallback(delta => AdjustFov(delta, save: false));
        _input.SetResetFovCallback(ResetFov);
        _input.SetFastTickCallback(OnFastTick);
        Target = new TargetEngine(_memory);
        Target.SetProfile(_profile);
        Target.FrozenTargetsChanged += () =>
        {
            if (_memory.IsAttached)
                ApplyFreezeWorldPostProcess(IsFreezeWorldEnabled || Target.HasFrozenTargets);
        };
        LoadPersistedFlagsForProfile(_profile.Id);
    }

    public void LoadPersistedFlagsForProfile(string gameId)
    {
        var cfg = AppConfig.Current.GetGame(gameId);
        IsAllowPlayerMovementEnabled = cfg.SavedAllowPlayerMove;
        IsRememberFreeCamPosEnabled = cfg.SavedRememberFreeCamPos;
        IsTargetHookDesired = cfg.SavedTargetHook;
        IsGodModeEnabled = cfg.SavedGodMode;
        IsNoHitEnabled = cfg.SavedNoHit;
        IsOneHitKillEnabled = cfg.SavedOneHitKill;
        IsInvisibleEnabled = cfg.SavedInvisible;
        IsWarpAnywhereEnabled = cfg.SavedWarpAnywhere;
        IsUnlockBonfiresEnabled = _profile.Id == GameProfile.EldenRing.Id && cfg.SavedUnlockBonfires;
        IsIncludeStatsEnabled = cfg.SavedIncludeStats;
        IsGameSpeedEnabled = cfg.SavedGameSpeedEnabled;
        IsUnlockEverdarksEnabled = cfg.SavedUnlockEverdarks;
        IsUnlimitedAbilitiesEnabled = cfg.SavedUnlimitedAbilities;
        IsInstantBossFightEnabled = cfg.SavedInstantBossFight;
        IsDrawHitboxesEnabled = cfg.SavedDrawHitboxes;
        IsDrawRagdollEnabled = cfg.SavedDrawRagdoll;
        IsDrawCollisionEnabled = cfg.SavedDrawCollision;
        IsDrawGeometryEnabled = cfg.SavedDrawGeometry;
        IsHideMapEnabled = cfg.SavedHideMap;
        IsHideCharactersEnabled = cfg.SavedHideCharacters;
        IsHideSfxEnabled = cfg.SavedHideSfx;
        IsHideObjectsEnabled = cfg.SavedHideObjects;
        IsHideGrassEnabled = cfg.SavedHideGrass;
        IsHideExtraObjectsEnabled = cfg.SavedHideExtraObjects;
        IsBorderlessWindowEnabled = cfg.SavedBorderlessWindow;
        IsFasterMenuEnabled = cfg.SavedFasterMenu;
        IsDisableDoubleClickEnabled = cfg.SavedDisableDoubleClick;
        IsDisableCamAutoRotateEnabled = cfg.SavedDisableCamAutoRotate;
        IsHideHudEnabled = cfg.SavedHideHud;
        IsNoVignetteEnabled = cfg.SavedNoVignette;
        IsNoBlurEnabled = cfg.SavedNoBlur;
        IsNoChromaticAberrationEnabled = cfg.SavedNoChromaticAberration;
        IsNoBlackBarsEnabled = cfg.SavedNoBlackBars;
        IsHigherLodsEnabled = cfg.SavedHigherLods;
        IsBlockModHotkeysEnabled = cfg.SavedBlockModHotkeys;
        IsFreezeTimeEnabled = cfg.SavedFreezeTime;
        IsUnlockFpsEnabled = cfg.SavedUnlockFps;
        _frozenTimeHours = cfg.SavedTimeOfDay;
    }

    public void ResetCurrentGameToDefaults()
    {
        CleanupActiveFeatures();
        AppConfig.Current.ResetGame(_profile.Id);
        LoadPersistedFlagsForProfile(_profile.Id);
        if (_memory.IsAttached)
        {
            Target.Configure(_profile, _addresses);
            if (IsFasterMenuEnabled && SupportsFasterMenu) ApplyFasterMenuMemory(true);
            if (IsDisableDoubleClickEnabled && SupportsDisableDoubleClick) ApplyDisableDoubleClickMemory(true);
            if (IsDisableCamAutoRotateEnabled && SupportsDisableCamAutoRotate) ApplyDisableCamAutoRotateMemory(true);
            if (IsBlockModHotkeysEnabled && SupportsBlockModHotkeys) ApplyBlockModHotkeysMemory(true);
            if (SupportsNoBlur) ApplyFreezeWorldPostProcess(IsFreezeWorldEnabled || Target.HasFrozenTargets);
            if (IsGameLoaded && IsTargetHookDesired && Target.SupportsTargetHook)
                Target.ToggleTargetHook(true);
        }
        StateChanged?.Invoke();
    }

    public void SelectProfile(GameProfile profile)
    {
        if (_profile.Id == profile.Id) return;
        CleanupActiveFeatures();
        _memory.Detach();
        ResetAttachedSessionState();
        _lastScanAttemptMs = 0;
        IsUnsupportedVersion = false;
        _profile = profile;
        _savedPositions[0] = null;
        _savedPositions[1] = null;
        _savedAllowMoveBeforeAuto = null;
        _input.PathEngine.ClearNodes();
        _input.PathEngine.ClearSlots();
        Target.SetProfile(profile);
        LoadPersistedFlagsForProfile(profile.Id);
        StateChanged?.Invoke();
    }

    private void ResetAttachedSessionState()
    {
        _addresses = new ResolvedAddresses();
        _origEnableFreeCam = _origFollowCamWrite1 = _origFollowCamWrite2 = _origFollowCamWrite3 = _origChrCamWrite =
            _origWorldStepDisp = _origSetActionRequested = _origNoLogo = _origNoLogoFade = _origUpdateCoords =
            _origInAirTimer = _origCanFastTravel = _origOpenMap = _origCloseMap = _origUnlockEverdarks =
            _origNoSkillCooldown = _origNoUltimateCooldown =
            _origDsrDrawHook = _origDsrHgCmdHook = _origDebugFont = _origSekiroMbCall =
            _origDs2SpeedHook = _origBbSpeedHook = _origBbWorldStepDtHook = _origDs2PlayerNoDamage = _origDs2Silent = _origDs2Hidden =
            _origDs2NoHit = _origDs2HideMap = _origDs2HideChr = _origDs2FasterMenu = _origFovHook = _origDamageMultHook =
            _origRagdollDrawCall = _origKillplaneDrawCall = null;
        _damageMultCave = 0;
        _killplaneFilterCave = 0;
        _hideMapAutoEnabledByGeometry = false;
        _savedDsrBonfireFlags = null;
        _savedDs2BonfireLevels = null;
        _origRagdollExtraPatches = null;
        _origCamAutoRotate = null;
        _origDs2CamAutoRotate = null;
        _origCaBytes = null;
        _origCaExtraBytes = null;
        _expeditionWarpCts?.Cancel();
        _bossWarpStage = BossWarpStage.Idle;
        _noclipCave = 0;
        _ds2NoclipTargetAddr = 0;
        _dsrStepCave = 0;
        _ds2SpeedCave = 0;
        _bbSpeedCave = 0;
        _bbWorldStepDtCave = 0;
        _ds2NoDamageCave = 0;
        _ds2FasterMenuCave = 0;
        _ds2LockOriginCave = 0;
        _ds2LockRangeCave = 0;
        _ds2FreeCamLockPatched = false;
        _ds3LockOriginCave = 0;
        _ds3FreeCamLockPatched = false;
        _sekiroLockOriginCave = 0;
        _sekiroFreeCamLockPatched = false;
        _nrLockOriginCave = 0;
        _nrFreeCamLockPatched = false;
        _erLockOriginCave = 0;
        _erFreeCamLockPatched = false;
        _dsrLockOriginCave = 0;
        _dsrFreeCamLockPatched = false;
        _bbLockOriginCave = 0;
        _bbFreeCamLockPatched = false;
        _savedDs3OmissionDists = null;
        _currentFov = 0f;
        _targetFov = 0f;
        _fovCave = 0;
        _ragdollDistCave = 0;
        _ds2RagdollDistCave = 0;
        _ds2DrawBase = 0;
        _ds2DrawInjectedPid = 0;
        _ds2CrashGuardCave = 0;
        _ds2ViewportCave = 0;
        _ds2DsvFilterCave = 0;
        _ds2DepthStateRecreated = false;
        _isDs2LightingEngine = null;
        _ds2LeD3dBypassed = false;
        _ds2LeKeyWriteAddr = 0;
        _origDs2LeKeyWrite = null;
        _ds2LePostVarsScanned = false;
        _ds2LeJitterPatchAddr = 0;
        _origDs2LeJitterBytes = null;
        _patchedDs2LeJitterBytes = null;
        _ds2LeMotionBlurModeAddr = 0;
        _savedDs2LeMotionBlurMode = null;
        _ds2FrozenCamMat = null;
        _ds2FrozenCamMat64 = null;
        _ds2PlayerCamMat = null;
        _ds2PlayerCamMat64 = null;
        StopDs2Overlay();
        StopBbOverlay();
        _dsrDrawCave = 0;
        ReleaseDs3CursorClip();
        _dsrDrawHookInstalled = false;
        _dsrNoHitVtSlot = 0;
        _dsrNoHitOrigFn = 0;
        _dsrNoHitCave = 0;
        _savedDsrAaMode = null;
        _savedMotionBlur = null;
        _savedDsrBlur = null;
        _savedHudType = null;
        _savedLodParamRows.Clear();
        Interlocked.Exchange(ref _frameStepping, 0);
        BorderlessWindowHelper.Reset();
        _hasActivatedFreeCamInSession = false;
        _lastFreeCamKeyframe = null;
        _wasLoaded = false;
        CurrentWeatherType = 0;
        _fastNoLogoPid = 0;
        Target.ResetState();
    }

    public bool TryAttachAndScan()
    {
        if (_memory.IsAttached && _addresses.IsReady) return true;

        long now = Stopwatch.GetTimestamp() * 1000 / Stopwatch.Frequency;
        int scanIntervalMs = (!_memory.IsAttached && AppConfig.Current.SkipIntroLogos && _profile.FastNoLogoRva != 0) ? 150 : 650;
        if (now - _lastScanAttemptMs < scanIntervalMs) return false;
        _lastScanAttemptMs = now;

        if (!_memory.IsAttached && !_memory.Attach(_profile.ProcessName, _profile.ExtraProcessNames, _profile.FixedCodeBase, _profile.FixedCodeSize))
            return false;

        if ((_profile.NeedsDsrDebugDrawHook || _profile.Id == GameProfile.DarkSouls3.Id) && _memory.MainWindowHandle == IntPtr.Zero)
        {
            // Wait until SteamStub/Arxan finishes startup and creates the game window before patching NoLogo/hooks.
            _memory.Detach();
            return false;
        }

        if (_profile.IsBbPortEngine)
        {
            nint b = _memory.BaseAddress;
            if (!VerifyFixedPortSignature(b + _profile.FixedEnableFreeCamRva, _profile.EnableFreeCamOriginal, _profile.EnableFreeCamPatch))
            {
                IsUnsupportedVersion = true;
                _memory.Detach();
                return false;
            }
            IsUnsupportedVersion = false;

            // Auto-save SuperMedo bbport-windows directory from running bb-probe.exe path if not configured yet
            if (string.IsNullOrWhiteSpace(AppConfig.Current.BloodborneLauncherDir) && !string.IsNullOrEmpty(_memory.AttachedProcessPath))
            {
                var binDir = System.IO.Path.GetDirectoryName(_memory.AttachedProcessPath);
                var rootDir = binDir != null && binDir.EndsWith(@"\bin", StringComparison.OrdinalIgnoreCase)
                    ? System.IO.Path.GetDirectoryName(binDir)
                    : binDir;
                if (!string.IsNullOrEmpty(rootDir) && System.IO.Directory.Exists(rootDir))
                {
                    AppConfig.Current.BloodborneLauncherDir = rootDir!;
                    AppConfig.Current.Save();
                }
            }

            _addresses = new ResolvedAddresses
            {
                WorldChrMan = b + _profile.FixedWorldChrManRva,
                FieldArea = b + _profile.FixedFieldAreaRva,
                ChrDbgFlags = b + _profile.FixedChrDbgFlagsRva,
                CSFlipperImp = b + _profile.FixedFlipperRva,
                EnableFreeCam = b + _profile.FixedEnableFreeCamRva,
                UpdateCoords = _profile.FixedUpdateCoordsRva != 0 ? b + _profile.FixedUpdateCoordsRva : 0,
                FovHook = b + _profile.FixedFovHookRva,
                GroupMask = _profile.FixedGroupMaskRva != 0 ? b + _profile.FixedGroupMaskRva : 0,
                GameDataMan = _profile.FixedGameDataManRva != 0 ? b + _profile.FixedGameDataManRva : 0,
                LockTgtMan = _profile.FixedLockTgtManRva != 0 ? b + _profile.FixedLockTgtManRva : 0,
                BbLockOriginHook = _profile.FixedBbLockOriginRva != 0 ? b + _profile.FixedBbLockOriginRva : 0,
                VirtualMemFlag = _profile.FixedVirtualMemFlagRva != 0 ? b + _profile.FixedVirtualMemFlagRva : 0,
                DamageMultHook = _profile.FixedDamageMultHookRva != 0 ? b + _profile.FixedDamageMultHookRva : 0,
            };

            CaptureOriginalBytes();
            _input.Configure(_profile, _addresses);
            Target.Configure(_profile, _addresses);
            return true;
        }

        if (_profile.IsDesPortEngine)
        {
            nint b = _memory.BaseAddress;
            if (!VerifyFixedPortSignature(b + _profile.FixedEnableFreeCamRva, _profile.EnableFreeCamOriginal, _profile.EnableFreeCamPatch))
            {
                IsUnsupportedVersion = true;
                _memory.Detach();
                return false;
            }
            IsUnsupportedVersion = false;

            if (string.IsNullOrWhiteSpace(AppConfig.Current.DemonsSoulsLauncherDir) && !string.IsNullOrEmpty(_memory.AttachedProcessPath))
            {
                var dir = System.IO.Path.GetDirectoryName(_memory.AttachedProcessPath);
                if (!string.IsNullOrEmpty(dir) && System.IO.Directory.Exists(dir))
                {
                    AppConfig.Current.DemonsSoulsLauncherDir = dir!;
                    AppConfig.Current.Save();
                }
            }

            _addresses = new ResolvedAddresses
            {
                WorldChrMan = b + _profile.FixedWorldChrManRva,
                FieldArea = b + _profile.FixedFieldAreaRva,
                EnableFreeCam = b + _profile.FixedEnableFreeCamRva,
                FovHook = _profile.FixedFovHookRva != 0 ? b + _profile.FixedFovHookRva : 0,
                GroupMask = _profile.FixedGroupMaskRva != 0 ? b + _profile.FixedGroupMaskRva : 0,
                GameDataMan = _profile.FixedGameDataManRva != 0 ? b + _profile.FixedGameDataManRva : 0,
                DirectGameSpeed = _profile.DesGameSpeedRva != 0 ? b + _profile.DesGameSpeedRva : 0,
                DamageMultHook = _profile.FixedDamageMultHookRva != 0 ? b + _profile.FixedDamageMultHookRva : 0,
            };

            CaptureOriginalBytes();
            _input.Configure(_profile, _addresses);
            Target.Configure(_profile, _addresses);
            if (IsDisableCamAutoRotateEnabled && SupportsDisableCamAutoRotate)
                ApplyDisableCamAutoRotateMemory(true);
            StateChanged?.Invoke();
            return true;
        }

        if (AppConfig.Current.SkipIntroLogos && _profile.FastNoLogoRva != 0 && _fastNoLogoPid != _memory.ProcessId)
        {
            _fastNoLogoPid = _memory.ProcessId;
            StartFastNoLogoPatcher(_memory.BaseAddress + _profile.FastNoLogoRva, _profile.FastNoLogoExpectedBytes, _profile.NoLogoPatchBytes);
        }

        var dump = _memory.DumpModule();
        if (dump.Length == 0)
        {
            if (_lastLoggedScanFailPid != _memory.ProcessId)
            {
                _lastLoggedScanFailPid = _memory.ProcessId;
                App.LogError("TryAttachAndScan",
                    new Exception($"DumpModule returned 0 bytes for {_profile.Id} (PID={_memory.ProcessId}, Base=0x{_memory.BaseAddress:X}, Size=0x{_memory.ModuleSize:X})"));
            }
            _fastNoLogoPid = 0;
            _memory.Detach();
            return false;
        }

        nint FindOpt(AobPattern? pat) => pat != null ? _memory.FindPattern(dump, pat) : 0;

        nint chrDbg = _memory.FindPattern(dump, _profile.ChrDbgFlagsPattern);
        if (chrDbg != 0) chrDbg += _profile.ChrDbgFlagsAdjust;

        _addresses = new ResolvedAddresses
        {
            WorldChrMan = _memory.FindPattern(dump, _profile.WorldChrManPattern),
            FieldArea = _memory.FindPattern(dump, _profile.FieldAreaPattern),
            GxRenderer = FindOpt(_profile.GxRendererPattern),
            SekiroTaaJitter = FindOpt(_profile.SekiroTaaJitterPattern),
            SekiroTaaPass = FindOpt(_profile.SekiroTaaPassPattern),
            SekiroMotionBlurCall = FindOpt(_profile.SekiroMotionBlurCallPattern),
            Ds3MotionBlurPatch = FindOpt(_profile.Ds3MotionBlurPatchPattern),
            ErRadialBlurPatch = FindOpt(_profile.ErRadialBlurPatchPattern),
            DsrDisplayConfig = FindOpt(_profile.DsrDisplayConfigPattern),
            EnableFreeCam = FindOpt(_profile.EnableFreeCamPattern),
            FollowCamWrite1 = FindOpt(_profile.FollowCamWrite1Pattern),
            FollowCamWrite2 = FindOpt(_profile.FollowCamWrite2Pattern),
            FollowCamWrite3 = FindOpt(_profile.FollowCamWrite3Pattern),
            ChrCamWrite = FindOpt(_profile.ChrCamWritePattern),
            IsWorldPaused = FindOpt(_profile.IsWorldPausedPattern),
            PauseRequest = FindOpt(_profile.PauseRequestPattern),
            WorldStepLoad = FindOpt(_profile.WorldStepLoadPattern),
            Ds2SpeedHook = FindOpt(_profile.Ds2SpeedHookPattern),
            Ds2HkHardwareInfo = FindOpt(_profile.Ds2HkHardwareInfoPattern),
            Ds2PlayerNoDamageHook = FindOpt(_profile.Ds2PlayerNoDamageHookPattern),
            Ds2SilentPatch = FindOpt(_profile.Ds2SilentPatchPattern),
            Ds2HiddenPatch = FindOpt(_profile.Ds2HiddenPatchPattern),
            Ds2NoHitPatch = FindOpt(_profile.Ds2NoHitPatchPattern),
            Ds2HideMapPatch = FindOpt(_profile.Ds2HideMapPatchPattern),
            Ds2HideChrPatch = FindOpt(_profile.Ds2HideChrPatchPattern),
            Ds2MenuTransition = FindOpt(_profile.Ds2MenuTransitionPattern),
            Ds2FasterMenuHook = FindOpt(_profile.Ds2FasterMenuHookPattern),
            Ds2KatanaMainApp = FindOpt(_profile.Ds2KatanaMainAppPattern),
            Ds2LoginHost = FindOpt(_profile.Ds2LoginHostPattern),
            Ds2MotionBlurExec = FindOpt(_profile.Ds2MotionBlurExecPattern),
            Ds2DofExec = FindOpt(_profile.Ds2DofExecPattern),
            Ds2PlayerInputBlock = FindOpt(_profile.Ds2PlayerInputBlockPattern),
            Ds2LockOriginHook = FindOpt(_profile.Ds2LockOriginHookPattern),
            Ds2LockRangeHook = FindOpt(_profile.Ds2LockRangeHookPattern),
            Ds2LockEvalBase = FindOpt(_profile.Ds2LockEvalBasePattern),
            LockTgtMan = FindOpt(_profile.LockTgtManPattern),
            Ds3LockOriginHook = FindOpt(_profile.Ds3LockOriginHookPattern),
            SekiroLockOriginHook = FindOpt(_profile.SekiroLockOriginHookPattern),
            NrLockOriginHook = FindOpt(_profile.NrLockOriginHookPattern),
            ErLockOriginHook = FindOpt(_profile.ErLockOriginHookPattern),
            DsrLockOriginHook = FindOpt(_profile.DsrLockOriginHookPattern),
            SetActionRequested = FindOpt(_profile.SetActionRequestedPattern),
            CSFlipperImp = FindOpt(_profile.CSFlipperImpPattern),
            DirectGameSpeed = FindOpt(_profile.DirectGameSpeedPattern),
            Ds3ChrSpeedMul = FindOpt(_profile.Ds3ChrSpeedMulPattern),
            Ds3BulletUpdate = FindOpt(_profile.Ds3BulletUpdatePattern),
            Ds3BulletSpawn = FindOpt(_profile.Ds3BulletSpawnPattern),
            Ds3SfxImp = FindOpt(_profile.Ds3SfxImpPattern),
            NoLogo = FindOpt(_profile.NoLogoPattern),
            UpdateCoords = _memory.FindPattern(dump, _profile.UpdateCoordsPattern),
            InAirTimer = _profile.IsDs2Engine ? 0 : _memory.FindPattern(dump, _profile.InAirTimerPattern),
            ChrDbgFlags = _profile.IsDs2Engine ? 0 : chrDbg,
            CanFastTravel = FindOpt(_profile.CanFastTravelPattern),
            OpenMap = FindOpt(_profile.OpenMapPattern),
            CloseMap = FindOpt(_profile.CloseMapPattern),
            UnlockEverdarks = FindOpt(_profile.UnlockEverdarksPattern),
            NoSkillCooldown = FindOpt(_profile.NoSkillCooldownPattern),
            NoUltimateCooldown = FindOpt(_profile.NoUltimateCooldownPattern),
            VirtualMemFlag = FindOpt(_profile.VirtualMemFlagPattern),
            EventFlags = FindOpt(_profile.EventFlagsPattern),
            MapDebugFlags = FindOpt(_profile.MapDebugFlagsPattern),
            SetEvent = FindOpt(_profile.SetEventPattern),
            GetEvent = FindOpt(_profile.GetEventPattern),
            CSEmkSystem = FindOpt(_profile.CSEmkSystemPattern),
            EmkEventInsCtor = FindOpt(_profile.EmkEventInsCtorPattern),
            EmevdSwitch = FindOpt(_profile.EmevdSwitchPattern),
            GameMan = FindOpt(_profile.GameManPattern),
            DamageManager = _profile.NeedsDsrDebugDrawHook && _memory.ModuleSize == 0x319B000
                ? _memory.BaseAddress + 0x1C7A050
                : FindOpt(_profile.DamageManagerPattern),
            WorldHitMan = FindOpt(_profile.WorldHitManPattern),
            RagdollDrawCall = FindOpt(_profile.RagdollDrawCallPattern),
            KillplaneDrawCall = FindOpt(_profile.KillplaneDrawCallPattern),
            RagdollExtraPatchAddrs = _profile.RagdollExtraPatches.Select(p => _memory.FindPattern(dump, p.Pattern)).ToArray(),
            WorldChrManDbg = FindOpt(_profile.WorldChrManDbgPattern),
            DebugFont = FindOpt(_profile.DebugFontPatchPattern),
            DbgDrawFlag = FindOpt(_profile.DbgDrawFlagPattern),
            GroupMask = FindOpt(_profile.GroupMaskPattern),
            ChrClassBase = FindOpt(_profile.ChrClassBasePattern),
            BonfireWarp = FindOpt(_profile.BonfireWarpPattern),
            DamageMultHook = FindOpt(_profile.DamageMultHookPattern),
            FovHook = FindOpt(_profile.FovHookPattern),
            LockedTargetHook = _profile.Id == "ds3" && _memory.ModuleSize == 0x56F4000
                ? _memory.BaseAddress + 0x86306A
                : FindOpt(_profile.Target?.LockedTargetHookPattern),
            Ds2SetCurrentActHook = FindOpt(_profile.Target?.Ds2SetCurrentActPattern),
            Ds2DisableTargetAiHook = FindOpt(_profile.Target?.Ds2DisableTargetAiPattern),
            Ds2EnemyLookAtUpdateHook = FindOpt(_profile.Target?.Ds2EnemyLookAtUpdatePattern),
            CamAutoRotateAddrs = _profile.CamAutoRotatePatches.Select(p => _memory.FindPattern(dump, p.Pattern)).ToArray(),
            GameDataMan = FindOpt(_profile.GameDataManPattern),
            HideHudPatchAddr = FindOpt(_profile.HideHudPatch?.Pattern),
            WorldAreaTime = FindOpt(_profile.WorldAreaTimePattern),
            VignettePatchAddr = FindOpt(_profile.VignettePatch?.Pattern),
            ChromaticAberrationPatchAddr = FindOpt(_profile.ChromaticAberrationPatch?.Pattern),
            NoBlackBarsPatchAddr = FindOpt(_profile.NoBlackBarsPatch?.Pattern),
            HigherLodsPatchAddr = FindOpt(_profile.HigherLodsPatch?.Pattern),
            SoloParamRepository = FindOpt(_profile.SoloParamRepositoryPattern),
            UnlockFpsPatchAddrs = _profile.UnlockFpsPatches.Select(p => _memory.FindPattern(dump, p.Pattern)).ToArray()
        };

        if (!_addresses.IsReady)
        {
            if (_lastLoggedScanFailPid != _memory.ProcessId)
            {
                _lastLoggedScanFailPid = _memory.ProcessId;
                App.LogError("TryAttachAndScan",
                    new Exception($"Scan incomplete for {_profile.Id} (PID={_memory.ProcessId}, Size=0x{_memory.ModuleSize:X}, WCM=0x{_addresses.WorldChrMan:X}, FA=0x{_addresses.FieldArea:X}, Path={_memory.AttachedProcessPath})"));
            }
            return false;
        }
        _lastLoggedScanFailPid = 0;

        CaptureOriginalBytes();
        Target.Configure(_profile, _addresses);
        _hasActivatedFreeCamInSession = false;
        _lastFreeCamKeyframe = null;
        _wasLoaded = false;
        CurrentWeatherType = 0;
        _input.Configure(_profile, _addresses);

        if (AppConfig.Current.SkipIntroLogos)
            ApplyNoLogo(true);
        if (_addresses.Ds2LoginHost != 0)
            _memory.WriteBytes(_addresses.Ds2LoginHost, [0x30, 0x00, 0x2E, 0x00, 0x30, 0x00, 0x2E, 0x00, 0x30, 0x00, 0x2E, 0x00, 0x30, 0x00, 0x00, 0x00], protect: true);
        if (IsDisableDoubleClickEnabled && SupportsDisableDoubleClick)
            ApplyDisableDoubleClickMemory(true);
        if (IsBlockModHotkeysEnabled && SupportsBlockModHotkeys)
            ApplyBlockModHotkeysMemory(true);
        if (IsDisableCamAutoRotateEnabled && SupportsDisableCamAutoRotate)
            ApplyDisableCamAutoRotateMemory(true);
        if (IsBorderlessWindowEnabled && SupportsBorderlessWindow)
            BorderlessWindowHelper.Apply(_memory.ProcessId, true);
        if (IsNoVignetteEnabled && SupportsVignette)
            ApplyCodePatch(_addresses.VignettePatchAddr, _profile.VignettePatch, true);
        if (IsNoBlurEnabled && SupportsNoBlur)
            ApplyFreezeWorldPostProcess(IsFreezeWorldEnabled || Target.HasFrozenTargets);
        if (IsNoChromaticAberrationEnabled && SupportsChromaticAberration)
            ApplyChromaticAberrationMemory(true);
        if (IsNoBlackBarsEnabled && SupportsNoBlackBars)
            ApplyCodePatch(_addresses.NoBlackBarsPatchAddr, _profile.NoBlackBarsPatch, true);
        if (IsUnlockFpsEnabled && SupportsUnlockFps)
            ApplyUnlockFpsMemory(true);

        StateChanged?.Invoke();
        return true;
    }

    private void CaptureOriginalBytes()
    {
        if (_addresses.EnableFreeCam != 0 && _profile.EnableFreeCamPatch.Length > 0)
            _origEnableFreeCam = CaptureIfUnpatched(_addresses.EnableFreeCam, _profile.EnableFreeCamPatch.Length, _profile.EnableFreeCamPatch)
                ?? _origEnableFreeCam ?? _profile.EnableFreeCamOriginal;

        if (_addresses.FollowCamWrite1 != 0 && _profile.FollowCamWrite1Length > 0)
        {
            var nops = Compat.MakeNops(_profile.FollowCamWrite1Length);
            _origFollowCamWrite1 = CaptureIfUnpatched(_addresses.FollowCamWrite1, nops.Length, nops) ?? _origFollowCamWrite1;
        }

        if (_addresses.FollowCamWrite2 != 0 && _profile.FollowCamWrite2Length > 0)
        {
            var nops = Compat.MakeNops(_profile.FollowCamWrite2Length);
            _origFollowCamWrite2 = CaptureIfUnpatched(_addresses.FollowCamWrite2, nops.Length, nops) ?? _origFollowCamWrite2;
        }

        if (_addresses.FollowCamWrite3 != 0 && _profile.FollowCamWrite3Length > 0)
        {
            var nops = Compat.MakeNops(_profile.FollowCamWrite3Length);
            _origFollowCamWrite3 = CaptureIfUnpatched(_addresses.FollowCamWrite3, nops.Length, nops) ?? _origFollowCamWrite3;
        }

        if (_addresses.ChrCamWrite != 0 && _profile.ChrCamWriteLength > 0)
        {
            var nops = Compat.MakeNops(_profile.ChrCamWriteLength);
            _origChrCamWrite = CaptureIfUnpatched(_addresses.ChrCamWrite, nops.Length, nops) ?? _origChrCamWrite;
        }

        if (_addresses.UnlockEverdarks != 0)
            _origUnlockEverdarks = CaptureIfUnpatched(_addresses.UnlockEverdarks, 2, [0x90, 0x90]) ?? _origUnlockEverdarks;
        if (_addresses.NoSkillCooldown != 0)
            _origNoSkillCooldown = CaptureIfUnpatched(_addresses.NoSkillCooldown, 3, [0x90, 0x90, 0x90]) ?? _origNoSkillCooldown;
        if (_addresses.NoUltimateCooldown != 0)
            _origNoUltimateCooldown = CaptureIfUnpatched(_addresses.NoUltimateCooldown, 4, [0x90, 0x90, 0x90, 0x90]) ?? _origNoUltimateCooldown;

        if (_addresses.WorldStepLoad != 0 && _origWorldStepDisp == null)
            _origWorldStepDisp = _memory.ReadBytes(_addresses.WorldStepLoad + 4, 4);

        if (_addresses.SetActionRequested != 0)
            _origSetActionRequested = CaptureIfUnpatched(_addresses.SetActionRequested, 4, [0x90, 0x90, 0x90, 0x90])
                ?? _origSetActionRequested ?? _profile.SetActionRequestedOriginal;

        if (_addresses.NoLogo != 0)
        {
            _origNoLogo = CaptureIfUnpatched(_addresses.NoLogo, _profile.NoLogoPatchBytes.Length, _profile.NoLogoPatchBytes)
                ?? (_profile.FastNoLogoExpectedBytes.Length >= _profile.NoLogoPatchBytes.Length
                    ? _profile.FastNoLogoExpectedBytes.Take(_profile.NoLogoPatchBytes.Length).ToArray()
                    : _origNoLogo);
            if (_profile.IsDirectFollowCamFreeCam)
                _origNoLogoFade = CaptureIfUnpatched(_addresses.NoLogo + 0x18, 4, [0x00, 0x00, 0x00, 0x00]) ?? _origNoLogoFade;
        }

        if (_addresses.UpdateCoords != 0)
        {
            var uc = _memory.ReadBytes(_addresses.UpdateCoords, _profile.UpdateCoordsPatchLength);
            if (uc[0] != 0xE9) _origUpdateCoords = uc;
        }

        if (_addresses.InAirTimer != 0)
        {
            var nops = Compat.MakeNops(_profile.InAirTimerPatchLength);
            _origInAirTimer = CaptureIfUnpatched(_addresses.InAirTimer, nops.Length, nops) ?? _origInAirTimer;
        }

        if (_addresses.CanFastTravel != 0)
            _origCanFastTravel = CaptureIfUnpatched(_addresses.CanFastTravel, 5, [0xB0, 0x01, 0x90, 0x90, 0x90]) ?? _origCanFastTravel;

        if (_addresses.OpenMap != 0)
            _origOpenMap = CaptureIfUnpatched(_addresses.OpenMap, 1, [0xEB]) ?? _origOpenMap;

        if (_addresses.CloseMap != 0)
            _origCloseMap = CaptureIfUnpatched(_addresses.CloseMap, 3, [0x90, 0x90, 0x90]) ?? _origCloseMap;

        if (_addresses.DebugFont != 0)
            _origDebugFont = CaptureIfUnpatched(_addresses.DebugFont, 5, [0x90, 0x90, 0x90, 0x90, 0x90]) ?? _origDebugFont;

        if (_addresses.SekiroMotionBlurCall != 0)
            _origSekiroMbCall = CaptureIfUnpatched(_addresses.SekiroMotionBlurCall, 5, [0x90, 0x90, 0x90, 0x90, 0x90]) ?? _origSekiroMbCall;

        if (_addresses.Ds2SpeedHook != 0)
        {
            var sp = _memory.ReadBytes(_addresses.Ds2SpeedHook, 6);
            if (sp[0] != 0xE9) _origDs2SpeedHook = sp;
        }
        if (_addresses.Ds2PlayerNoDamageHook != 0)
        {
            var nd = _memory.ReadBytes(_addresses.Ds2PlayerNoDamageHook, 6);
            if (nd[0] != 0xE9) _origDs2PlayerNoDamage = nd;
        }
        if (_addresses.Ds2SilentPatch != 0)
            _origDs2Silent = CaptureIfUnpatched(_addresses.Ds2SilentPatch, 5, [0x31, 0xC0, 0x90, 0x90, 0x90]) ?? _origDs2Silent;
        if (_addresses.Ds2HiddenPatch != 0)
            _origDs2Hidden = CaptureIfUnpatched(_addresses.Ds2HiddenPatch, 2, [0x0F, 0x85]) ?? _origDs2Hidden;
        if (_addresses.Ds2NoHitPatch != 0)
            _origDs2NoHit = CaptureIfUnpatched(_addresses.Ds2NoHitPatch, 3, [0x90, 0x90, 0x90]) ?? _origDs2NoHit;
        if (_addresses.Ds2HideMapPatch != 0)
            _origDs2HideMap = CaptureIfUnpatched(_addresses.Ds2HideMapPatch, 6, [0xE9, 0x87, 0x00, 0x00, 0x00, 0x90]) ?? _origDs2HideMap;
        if (_addresses.Ds2HideChrPatch != 0)
            _origDs2HideChr = CaptureIfUnpatched(_addresses.Ds2HideChrPatch, 2, [0x90, 0x90]) ?? _origDs2HideChr;
        if (_addresses.Ds2FasterMenuHook != 0)
        {
            var fm = _memory.ReadBytes(_addresses.Ds2FasterMenuHook, 8);
            if (fm[0] != 0xE9) _origDs2FasterMenu = fm;
        }
        if (_addresses.FovHook != 0)
        {
            int fovLen = (_profile.IsBbPortEngine || _profile.IsDesPortEngine) ? 5 : _profile.FovHookOriginal.Length;
            var fh = _memory.ReadBytes(_addresses.FovHook, fovLen);
            if (_profile.IsDesPortEngine)
            {
                if (!fh.SequenceEqual(_profile.FovHookOriginal))
                    _memory.WriteBytes(_addresses.FovHook, _profile.FovHookOriginal, protect: true);
                _origFovHook = _profile.FovHookOriginal;
            }
            else
            {
                _origFovHook = fh[0] != 0xE9 ? fh : _profile.FovHookOriginal;
            }
        }
        if (_profile.IsDesPortEngine && _profile.DesPadSendDataRva != 0)
        {
            // Recover from a stale JMP if a previous MeoTool instance exited abruptly during Free Cam
            nint padAddr = _memory.BaseAddress + _profile.DesPadSendDataRva;
            var b0 = _memory.ReadBytes(padAddr, 1);
            if (b0.Length == 1 && b0[0] == 0xE9)
                _memory.WriteBytes(padAddr, [0x0F, 0x84, 0x18, 0x12, 0x00, 0x00], protect: true);
        }
        if (_profile.IsDesPortEngine && _profile.DesPlayerNoHitRva != 0)
        {
            // Recover from a stale JMP if a previous MeoTool instance exited abruptly with No Hit active
            nint nhAddr = _memory.BaseAddress + _profile.DesPlayerNoHitRva;
            var b0 = _memory.ReadBytes(nhAddr, 1);
            if (b0.Length == 1 && b0[0] == 0xE9)
                _memory.WriteBytes(nhAddr, [0x55, 0x48, 0x89, 0xE5, 0x41, 0x57], protect: true);
            nint revHookAddr = _memory.BaseAddress + 0x3A92C8;
            var rb0 = _memory.ReadBytes(revHookAddr, 1);
            if (rb0.Length == 1 && rb0[0] == 0xE9)
                _memory.WriteBytes(revHookAddr, [0x4D, 0x8B, 0x6F, 0x08, 0x4D, 0x85, 0xED], protect: true);
            if (_addresses.DamageMultHook != 0)
            {
                var db0 = _memory.ReadBytes(_addresses.DamageMultHook, 1);
                if (db0.Length == 1 && db0[0] == 0xE9)
                    _memory.WriteBytes(_addresses.DamageMultHook, [0x45, 0x8B, 0xA6, 0x6C, 0x01, 0x00, 0x00, 0x44, 0x89, 0xEE], protect: true);
            }
        }
        if (_profile.IsBbPortEngine && _addresses.DamageMultHook != 0)
        {
            var db0 = _memory.ReadBytes(_addresses.DamageMultHook, 1);
            if (db0.Length == 1 && db0[0] == 0xE9)
                _memory.WriteBytes(_addresses.DamageMultHook, [0xC5, 0xFA, 0x2C, 0xC1, 0x89, 0x81, 0x2C, 0x02, 0x00, 0x00], protect: true);
        }
        if (_profile.IsBbPortEngine && _profile.BbSpeedHookRva != 0)
        {
            nint addr = _memory.BaseAddress + _profile.BbSpeedHookRva;
            var bsp = _memory.ReadBytes(addr, 10);
            if (bsp.Length == 10 && bsp[0] != 0xE9)
            {
                _origBbSpeedHook = bsp;
            }
            else if (bsp.Length == 10 && bsp[0] == 0xE9)
            {
                // Recover from a stale hook left behind if a previous MeoTool instance was force-closed.
                byte[] fallback = [0xC4, 0xC1, 0x7A, 0x11, 0x84, 0x24, 0x64, 0x02, 0x00, 0x00];
                _memory.WriteBytes(addr, fallback, protect: true);
                _origBbSpeedHook = fallback;
            }
        }
        if (_profile.IsBbPortEngine && _profile.BbWorldStepDtHookRva != 0)
        {
            nint addr = _memory.BaseAddress + _profile.BbWorldStepDtHookRva;
            var bws = _memory.ReadBytes(addr, 7);
            if (bws.Length == 7 && bws[0] != 0xE9)
            {
                _origBbWorldStepDtHook = bws;
            }
            else if (bws.Length == 7 && bws[0] == 0xE9)
            {
                byte[] fallback = [0x48, 0x81, 0xEC, 0xD8, 0x01, 0x00, 0x00];
                _memory.WriteBytes(addr, fallback, protect: true);
                _origBbWorldStepDtHook = fallback;
            }
        }
        if (_addresses.Ds3ChrSpeedMul != 0)
        {
            var cur = _memory.ReadBytes(_addresses.Ds3ChrSpeedMul, 1);
            if (cur.Length == 1 && cur[0] == 0x0F)
            {
                _memory.WriteBytes(_addresses.Ds3ChrSpeedMul, [0xF3, 0x0F, 0x59, 0x83, 0x60, 0x09, 0x00, 0x00], protect: true);
                if (_profile.Id == GameProfile.DarkSouls3.Id && _addresses.ChrDbgFlags != 0)
                    _memory.WriteBytes(_addresses.ChrDbgFlags + 0x0B, [0, 0, 0]);
            }
        }
        if (_addresses.Ds3BulletUpdate != 0)
        {
            var cur = _memory.ReadBytes(_addresses.Ds3BulletUpdate, 3);
            if (cur.Length == 3 && cur[1] == 0x57)
                _memory.WriteBytes(_addresses.Ds3BulletUpdate, [0x0F, 0x28, 0xF9], protect: true);
        }
        if (_addresses.Ds3BulletSpawn != 0)
        {
            var cur = _memory.ReadBytes(_addresses.Ds3BulletSpawn, 3);
            if (cur.Length == 3 && cur[0] == 0x31 && cur[2] == 0xC3)
                _memory.WriteBytes(_addresses.Ds3BulletSpawn, [0x40, 0x53, 0x48, 0x83, 0xEC, 0x30], protect: true);
        }
        if (_addresses.CamAutoRotateAddrs.Length > 0 && _origCamAutoRotate == null)
        {
            _origCamAutoRotate = new byte[_addresses.CamAutoRotateAddrs.Length][];
            for (int i = 0; i < _addresses.CamAutoRotateAddrs.Length; i++)
            {
                var addr = _addresses.CamAutoRotateAddrs[i];
                if (addr == 0) continue;
                var patch = _profile.CamAutoRotatePatches[i].PatchBytes;
                _origCamAutoRotate[i] = CaptureIfUnpatched(addr, patch.Length, patch) ?? _profile.CamAutoRotatePatches[i].OriginalBytes;
            }
        }
        if (_addresses.ChromaticAberrationPatchAddr != 0 && _profile.ChromaticAberrationPatch != null)
        {
            var caPatch = _profile.ChromaticAberrationPatch.PatchBytes;
            _origCaBytes = CaptureIfUnpatched(_addresses.ChromaticAberrationPatchAddr, caPatch.Length, caPatch)
                ?? (_profile.ChromaticAberrationPatch.OriginalBytes.Length > 0 ? _profile.ChromaticAberrationPatch.OriginalBytes : null);
            if (_profile.ChromaticAberrationExtraOffset > 0)
                _origCaExtraBytes = CaptureIfUnpatched(_addresses.ChromaticAberrationPatchAddr + _profile.ChromaticAberrationExtraOffset, caPatch.Length, caPatch);
        }
    }

    private int _lastLoggedScanFailPid;

    private bool VerifyFixedPortSignature(nint addr, byte[] expectedOrig, byte[] expectedPatch)
    {
        if (addr == 0 || expectedOrig.Length == 0) return true;
        if (!_memory.TryReadBytes(addr, expectedOrig.Length, out var cur) || cur.Length != expectedOrig.Length)
            return false;
        if (cur.SequenceEqual(expectedOrig)) return true;
        if (expectedPatch.Length == expectedOrig.Length && cur.SequenceEqual(expectedPatch)) return true;
        if (_lastLoggedScanFailPid != _memory.ProcessId)
        {
            _lastLoggedScanFailPid = _memory.ProcessId;
            App.LogError("VerifyFixedPortSignature",
                new Exception($"Unsupported {_profile.Id} build (PID={_memory.ProcessId}): bytes at 0x{addr:X} = {BitConverter.ToString(cur)}, expected {BitConverter.ToString(expectedOrig)}"));
        }
        return false;
    }

    private byte[]? CaptureIfUnpatched(nint addr, int len, byte[] patchedBytes)
    {
        if (!_memory.TryReadBytes(addr, len, out var cur) || cur.Length != len) return null;
        return cur.SequenceEqual(patchedBytes) ? null : cur;
    }

    public void TickSafetyCheck()
    {
        if (!_memory.CheckAlive())
        {
            if (_addresses.IsReady || _wasLoaded || _hasActivatedFreeCamInSession ||
                IsFreeCamEnabled || IsNoclipEnabled || IsFreezeWorldEnabled)
            {
                ResetAttachedSessionState();
                ResetActiveRuntimeFlags();
            }
            return;
        }

        if (IsBorderlessWindowEnabled && SupportsBorderlessWindow && (++_borderlessTickCounter % 10) == 0)
            BorderlessWindowHelper.Apply(_memory.ProcessId, true);

        if (IsFreezeWorldEnabled && !IsFreeCamEnabled && !IsNoclipEnabled)
            UpdateDs3CursorClip();

        bool loadedNow = GetPlayerIns() != 0;
        if (!loadedNow)
        {
            if (_wasLoaded && IsInstantBossFightEnabled && SupportsInstantBossFight && _bossWarpStage == BossWarpStage.Armed)
            {
                _bossWarpStage = BossWarpStage.WaitingForExpedition;
                StartExpeditionWarpLoop();
            }
            if (_wasLoaded)
            {
                if (IsFreeCamEnabled) ToggleFreeCam(false);
                if (IsNoclipEnabled) ToggleNoclip(false);
                _input.ResetNoclipState();
                Target.OnWorldUnloaded();
                _savedDsrBonfireFlags = null;
                _savedDs2BonfireLevels = null;
                if (_profile.Id != GameProfile.EldenRing.Id && IsUnlockBonfiresEnabled)
                    IsUnlockBonfiresEnabled = false;
            }
            _hasActivatedFreeCamInSession = false;
            _lastFreeCamKeyframe = null;
            _wasLoaded = false;
            if (IsFreezeWorldEnabled) ToggleFreezeWorld(false);
        }
        else if (!_wasLoaded)
        {
            _wasLoaded = true;
            if (IsGodModeEnabled) ApplyGodModeMemory(true);
            if (IsNoHitEnabled) ApplyNoHitMemory(true);
            if (IsOneHitKillEnabled && SupportsOneHitKill) ApplyOneHitKillMemory(true);
            var savedDmgMult = AppConfig.Current.GetGame(_profile.Id).PlayerDamageMultiplier;
            if (SupportsPlayerDamageMult && MathF.Abs(savedDmgMult - 1.0f) >= 0.005f)
                ApplyPlayerDamageMultMemory(savedDmgMult);
            if (IsInvisibleEnabled) ApplyInvisibleMemory(true);
            if (IsWarpAnywhereEnabled && SupportsWarpAnywhere) ApplyWarpAnywhereMemory(true);
            if (IsUnlockBonfiresEnabled && SupportsUnlockBonfires) ApplyUnlockBonfiresMemory(true);
            if (IsGameSpeedEnabled) ApplyGameSpeedMemory(true);
            if (IsUnlockEverdarksEnabled && SupportsUnlockEverdarks) ApplyUnlockEverdarksMemory(true);
            if (IsUnlimitedAbilitiesEnabled && SupportsUnlimitedAbilities) ApplyUnlimitedAbilitiesMemory(true);
            if (IsDrawHitboxesEnabled && SupportsHitboxes) ApplyDrawHitboxesMemory(true);
            if (IsDrawRagdollEnabled && SupportsRagdoll) ApplyDrawRagdollMemory(true);
            if (IsDrawCollisionEnabled && SupportsCollision) ApplyDrawCollisionMemory();
            if (IsDrawGeometryEnabled && SupportsGeometry) ApplyDrawCollisionMemory();
            if (IsHideMapEnabled && SupportsHideMap) ApplyHideMapMemory(true);
            if (IsHideCharactersEnabled && SupportsGroupMask) ApplyHideCharactersMemory(true);
            if (IsHideSfxEnabled && SupportsHideSfx) ApplyHideSfxMemory(true);
            if (IsHideObjectsEnabled && SupportsHideObjects) ApplyHideObjectsMemory(true);
            if (IsHideGrassEnabled && SupportsHideGrass) ApplyHideGrassMemory(true);
            if (IsHideExtraObjectsEnabled && SupportsHideExtraObjects) ApplyHideExtraObjectsMemory(true);
            if (IsHideHudEnabled && SupportsHideHud) ApplyHideHudMemory(true);
            if (IsNoVignetteEnabled && SupportsVignette) ApplyCodePatch(_addresses.VignettePatchAddr, _profile.VignettePatch, true);
            if (IsNoBlurEnabled && SupportsNoBlur) ApplyFreezeWorldPostProcess(IsFreezeWorldEnabled || Target.HasFrozenTargets);
            if (IsNoChromaticAberrationEnabled && SupportsChromaticAberration) ApplyChromaticAberrationMemory(true);
            if (IsNoBlackBarsEnabled && SupportsNoBlackBars) ApplyCodePatch(_addresses.NoBlackBarsPatchAddr, _profile.NoBlackBarsPatch, true);
            if (IsHigherLodsEnabled && SupportsHigherLods) ApplyHigherLodsMemory(true);
            if (IsUnlockFpsEnabled && SupportsUnlockFps) ApplyUnlockFpsMemory(true);
            if (IsFasterMenuEnabled && SupportsFasterMenu) ApplyFasterMenuMemory(true);
            if (IsDisableDoubleClickEnabled && SupportsDisableDoubleClick) ApplyDisableDoubleClickMemory(true);
            if (IsDisableCamAutoRotateEnabled && _profile.IsDs2Engine) ApplyDisableCamAutoRotateMemory(true);
            if (IsTargetHookDesired && Target.SupportsTargetHook && !Target.IsTargetHookEnabled)
                Target.ToggleTargetHook(true);
            var savedFov = AppConfig.Current.GetGame(_profile.Id).FovValue;
            if (savedFov > 0f && MathF.Abs(savedFov - _profile.DefaultFov) >= 0.05f)
                ApplyFovMemory(savedFov);
        }

        if (loadedNow && IsInstantBossFightEnabled && SupportsInstantBossFight)
            TickInstantBossFight();

        if (loadedNow && IsFreezeTimeEnabled && SupportsTimeOfDay)
            ApplyTimeOfDayMemory(_frozenTimeHours);

        if (loadedNow && IsGodModeEnabled && (_profile.Id == GameProfile.Nightreign.Id || _profile.Id == GameProfile.EldenRing.Id))
            MaintainGodModeHp();

        if (loadedNow)
            Target.Tick();
    }

    public void ToggleFreeCam(bool enable)
    {
        if (enable ? !IsGameLoaded : !_memory.IsAttached) return;
        if (enable && IsNoclipEnabled) ToggleNoclip(false);

        if (_profile.IsDirectFollowCamFreeCam)
        {
            if (enable)
            {
                if (_addresses.FollowCamWrite1 != 0 && _profile.FollowCamWrite1Length > 0)
                    _memory.WriteBytes(_addresses.FollowCamWrite1, Compat.MakeNops(_profile.FollowCamWrite1Length), protect: true);
                if (_addresses.FollowCamWrite2 != 0 && _profile.FollowCamWrite2Length > 0)
                    _memory.WriteBytes(_addresses.FollowCamWrite2, Compat.MakeNops(_profile.FollowCamWrite2Length), protect: true);
                if (_addresses.FollowCamWrite3 != 0 && _profile.FollowCamWrite3Length > 0)
                    _memory.WriteBytes(_addresses.FollowCamWrite3, Compat.MakeNops(_profile.FollowCamWrite3Length), protect: true);
                if (_addresses.ChrCamWrite != 0 && _profile.ChrCamWriteLength > 0)
                    _memory.WriteBytes(_addresses.ChrCamWrite, Compat.MakeNops(_profile.ChrCamWriteLength), protect: true);
                SetPlayerInputBlock(!IsAllowPlayerMovementEnabled);
                _input.SetFreeCamCanControl(!IsAllowPlayerMovementEnabled);
                _input.SetAllowPlayerMove(IsAllowPlayerMovementEnabled);
                _input.SyncHeldMovementKeys(releaseInGame: !IsAllowPlayerMovementEnabled);
                _input.SetFreeCamActive(true);
                IsFreeCamEnabled = true;
                if (IsRememberFreeCamPosEnabled && _lastFreeCamKeyframe.HasValue)
                    _input.RestoreKeyframe(_lastFreeCamKeyframe.Value);
                if (IsCamLookAtTargetEnabled)
                    ApplyFreeCamLockHooks(true);
            }
            else
            {
                var kf = _input.CaptureCurrentKeyframe();
                if (kf.HasValue) _lastFreeCamKeyframe = kf.Value;
                IsCamFollowPlayerEnabled = false;
                ApplyFreeCamLockHooks(false);
                IsTargetCamEnabled = false;
                _pinnedTargetCamPtr = 0;
                RestoreAutoAllowPlayerMove();
                _input.SetCamFollowPlayer(false);
                _input.SetTargetCam(false, null);
                _input.SetFreeCamActive(false);
                SetPlayerInputBlock(false);
                if (_addresses.ChrCamWrite != 0 && _origChrCamWrite != null)
                    _memory.WriteBytes(_addresses.ChrCamWrite, _origChrCamWrite, protect: true);
                if (_addresses.FollowCamWrite3 != 0 && _origFollowCamWrite3 != null)
                    _memory.WriteBytes(_addresses.FollowCamWrite3, _origFollowCamWrite3, protect: true);
                if (_addresses.FollowCamWrite1 != 0 && _origFollowCamWrite1 != null)
                    _memory.WriteBytes(_addresses.FollowCamWrite1, _origFollowCamWrite1, protect: true);
                if (_addresses.FollowCamWrite2 != 0 && _origFollowCamWrite2 != null)
                    _memory.WriteBytes(_addresses.FollowCamWrite2, _origFollowCamWrite2, protect: true);
                IsFreeCamEnabled = false;
                ApplyFovMemory(AppConfig.Current.GetGame(_profile.Id).FovValue);
            }
            StateChanged?.Invoke();
            return;
        }

        var camMode = _memory.FollowPointers(_addresses.FieldArea, [_profile.GameRendOffset, _profile.CamModeOffset], false);
        if (enable)
        {
            byte[]? activeCamMat = ReadActivePlayerCamMatrix();
            if (_profile.IsDs2Engine && _ds2PlayerCamMat == null && _addresses.FieldArea != 0)
            {
                nint wc = _memory.FollowPointers(_addresses.FieldArea, [0x1158], true);
                if (wc >= 0x10000)
                {
                    var snap = _memory.ReadBytes(wc, 80);
                    if (snap.Length == 80)
                    {
                        var m64 = new byte[64];
                        Buffer.BlockCopy(snap, 0, m64, 0, 64);
                        _ds2PlayerCamMat = snap;
                        _ds2PlayerCamMat64 = m64;
                    }
                }
            }
            if (_addresses.EnableFreeCam != 0 && _profile.EnableFreeCamPatch.Length > 0)
                _memory.WriteBytes(_addresses.EnableFreeCam, _profile.EnableFreeCamPatch, protect: true);
            bool restoreLast = IsRememberFreeCamPosEnabled && _lastFreeCamKeyframe.HasValue;
            bool copiedSeamless = false;
            if (!restoreLast)
            {
                copiedSeamless = CopyPlayerCamToDebugCam(activeCamMat);
                _hasActivatedFreeCamInSession = true;
            }
            if (camMode != 0) _memory.Write(camMode, IsAllowPlayerMovementEnabled ? _profile.FreeCamAllowMoveMode : _profile.FreeCamEnableMode);
            if (!restoreLast && !copiedSeamless)
                MoveCamToPlayer();
            SetPlayerInputBlock(!IsAllowPlayerMovementEnabled);
            _input.SetFreeCamCanControl(_profile.FreeCamAllowMoveMode != _profile.FreeCamEnableMode || !IsAllowPlayerMovementEnabled);
            _input.SetAllowPlayerMove(IsAllowPlayerMovementEnabled);
            _input.SyncHeldMovementKeys(releaseInGame: !IsAllowPlayerMovementEnabled);
            _input.SetFreeCamActive(true);
            IsFreeCamEnabled = true;
            if (restoreLast)
                _input.RestoreKeyframe(_lastFreeCamKeyframe!.Value);
            _ds2FrozenCamMat = null;
            _ds2FrozenCamMat64 = null;
            if (!IsFreeCamEnabled)
            {
                _ds2PlayerCamMat = null;
                _ds2PlayerCamMat64 = null;
            }
            if (IsCamLookAtTargetEnabled)
                ApplyFreeCamLockHooks(true);
            UpdateDs2MotionBlurBypass();
            ApplyDs3FreeCamOmissionFix(true);
        }
        else
        {
            var kf = _input.CaptureCurrentKeyframe();
            if (kf.HasValue) _lastFreeCamKeyframe = kf.Value;
            IsCamFollowPlayerEnabled = false;
            ApplyFreeCamLockHooks(false);
            ApplyDs3FreeCamOmissionFix(false);
            IsTargetCamEnabled = false;
            _pinnedTargetCamPtr = 0;
            RestoreAutoAllowPlayerMove();
            _input.SetCamFollowPlayer(false);
            _input.SetTargetCam(false, null);
            _input.SetFreeCamActive(false);
            _input.SetFreeCamCanControl(true);
            SetPlayerInputBlock(false);
            if (camMode != 0)
            {
                bool keepCamFrozen = _profile.IsDs2Engine && IsFreezeWorldEnabled && !DetectDs2LightingEngine();
                if (keepCamFrozen && _addresses.FieldArea != 0)
                {
                    if (_ds2PlayerCamMat != null && _ds2PlayerCamMat64 != null)
                    {
                        _ds2FrozenCamMat = _ds2PlayerCamMat;
                        _ds2FrozenCamMat64 = _ds2PlayerCamMat64;
                        nint wc = _memory.FollowPointers(_addresses.FieldArea, [0x1158], true);
                        if (wc >= 0x10000) _memory.WriteBytes(wc, _ds2PlayerCamMat);
                        nint camMan = _memory.FollowPointers(_addresses.FieldArea, [_profile.GameRendOffset], true);
                        if (camMan >= 0x10000)
                        {
                            nint op0 = _memory.Read<nint>(camMan + 0x18);
                            nint op2 = _memory.Read<nint>(camMan + 0x28);
                            if (op0 >= 0x10000) _memory.WriteBytes(op0 + _profile.DebugCamMatrixOffset, _ds2PlayerCamMat64);
                            if (op2 >= 0x10000) _memory.WriteBytes(op2 + _profile.DebugCamMatrixOffset, _ds2PlayerCamMat64);
                        }
                    }
                }
                else
                {
                    _ds2PlayerCamMat = null;
                    _ds2PlayerCamMat64 = null;
                }
                _memory.Write(camMode, keepCamFrozen ? _profile.FreeCamEnableMode : _profile.FreeCamDisableMode);
            }
            if (_addresses.EnableFreeCam != 0)
                _memory.WriteBytes(_addresses.EnableFreeCam, _origEnableFreeCam ?? _profile.EnableFreeCamOriginal, protect: true);
            IsFreeCamEnabled = false;
            ApplyFovMemory(AppConfig.Current.GetGame(_profile.Id).FovValue);
            UpdateDs2MotionBlurBypass();
        }

        StateChanged?.Invoke();
    }

    public void ToggleAllowPlayerMovement(bool allow)
    {
        _savedAllowMoveBeforeAuto = null;
        IsAllowPlayerMovementEnabled = allow;
        AppConfig.Current.GetGame(_profile.Id).SavedAllowPlayerMove = allow;
        AppConfig.Current.Save();
        if (IsFreeCamEnabled && IsGameLoaded)
            SyncAttachedPlayerInputMode();
        StateChanged?.Invoke();
    }

    public void ToggleRememberFreeCamPos(bool enable)
    {
        IsRememberFreeCamPosEnabled = enable;
        AppConfig.Current.GetGame(_profile.Id).SavedRememberFreeCamPos = enable;
        AppConfig.Current.Save();
        StateChanged?.Invoke();
    }

    public void MoveCamToPlayer()
    {
        if (!IsGameLoaded) return;
        var playerPos = GetPlayerPos();
        var camCoords = GetDebugCamCoordsPtr();
        if (playerPos == null || camCoords == 0) return;

        var target = playerPos.Value;
        target.Y += 2.2f;
        _memory.Write(camCoords, target);
        if (_profile.IsDirectFollowCamFreeCam)
        {
            var parentCoords = _memory.FollowPointers(_addresses.FieldArea, [_profile.GameRendOffset, _profile.CamCoordsOffset], false);
            if (parentCoords != 0) _memory.Write(parentCoords, target);
        }
        else if (_profile.IsDs2Engine)
        {
            var worldCam = _memory.FollowPointers(_addresses.FieldArea, [0x1158], true);
            if (worldCam != 0) _memory.Write(worldCam + 0x30, target);
        }
        _input.RequestFreeCamResync();
        _input.ClearPressedKeys();
    }

    public void MovePlayerToCam()
    {
        if (!IsGameLoaded) return;
        var camCoords = GetDebugCamCoordsPtr();
        if (camCoords == 0) return;
        SetPlayerPos(_memory.Read<Vector3>(camCoords));
    }

    public void ToggleTargetHook(bool enable)
    {
        IsTargetHookDesired = enable;
        AppConfig.Current.GetGame(_profile.Id).SavedTargetHook = enable;
        AppConfig.Current.Save();
        if (_memory.IsAttached && Target.SupportsTargetHook)
            Target.ToggleTargetHook(enable);
        StateChanged?.Invoke();
    }

    public void MoveTargetToPlayer()
    {
        if (!IsGameLoaded) return;
        var pos = GetPlayerPos();
        if (!pos.HasValue) return;
        Target.TeleportTargetTo(pos.Value);
    }

    public void ToggleNoclip(bool enable)
    {
        if (enable ? !IsGameLoaded : !_memory.IsAttached) return;
        if (enable && IsFreeCamEnabled) ToggleFreeCam(false);

        if (enable)
        {
            if (_addresses.InAirTimer != 0 && _origInAirTimer != null)
                _memory.WriteBytes(_addresses.InAirTimer, Compat.MakeNops(_profile.InAirTimerPatchLength), protect: true);
            if (_profile.IsBbPortEngine)
            {
                var pIns = GetPlayerIns();
                if (pIns != 0)
                {
                    var ctrl = _memory.Read<nint>(pIns + 0x58);
                    if (ctrl >= 0x10000) _memory.SetBit(ctrl + 0x114, 0x80, true); // DisableMapHit
                }
            }
            else
            {
                InstallUpdateCoordsSkipHook();
            }
            SetNoGravity(true);
            _input.ClearPressedKeys();
            _input.SetNoclipActive(true);
            IsNoclipEnabled = true;
        }
        else
        {
            _input.SetNoclipActive(false);
            if (_profile.IsBbPortEngine)
            {
                var pIns = GetPlayerIns();
                if (pIns != 0)
                {
                    var ctrl = _memory.Read<nint>(pIns + 0x58);
                    if (ctrl >= 0x10000) _memory.SetBit(ctrl + 0x114, 0x80, false); // Restore MapHit
                }
            }
            else
            {
                UninstallUpdateCoordsSkipHook();
            }
            if (_profile.Id == "ds3")
            {
                var phys = GetChrPhysicsPtr();
                if (phys != 0) _memory.Write(phys + 0x1DC, (byte)0);
            }
            SetNoGravity(false);
            if (_addresses.InAirTimer != 0 && _origInAirTimer != null)
                _memory.WriteBytes(_addresses.InAirTimer, _origInAirTimer, protect: true);
            IsNoclipEnabled = false;
        }

        StateChanged?.Invoke();
    }

    private void SetNoGravity(bool enable)
    {
        if (_profile.IsDesPortEngine)
        {
            if (_profile.DesGravityMulRva != 0)
                _memory.Write(_memory.BaseAddress + _profile.DesGravityMulRva, enable ? 0f : 1f);
            return;
        }
        if (_profile.IsDs2Engine)
        {
            var phys = _memory.FollowPointers(_addresses.WorldChrMan, [_profile.PlayerInsOffset, 0x100], true);
            if (phys != 0) _memory.Write(phys + _profile.NoGravityOffset, enable ? (byte)1 : (byte)0);
            return;
        }
        if (_profile.NoGravityOffset < 0) return;
        if (_profile.NoGravityOnPlayerIns)
        {
            var playerIns = GetPlayerIns();
            if (playerIns != 0) _memory.SetBit(playerIns + _profile.NoGravityOffset, _profile.NoGravityBit, enable);
        }
        else
        {
            var phys = GetChrPhysicsPtr();
            if (phys != 0) _memory.Write(phys + _profile.NoGravityOffset, enable ? (byte)1 : (byte)0);
        }
    }

    public void ToggleFreezeWorld(bool enable)
    {
        if (!_memory.IsAttached) return;
        if (_profile.IsBbPortEngine && _profile.BbSpeedHookRva != 0)
        {
            IsFreezeWorldEnabled = enable;
            UpdateBbSpeedHook();
            StateChanged?.Invoke();
            return;
        }
        if (_addresses.WorldStepLoad != 0)
        {
            IsFreezeWorldEnabled = enable;
            UpdateDsrWorldStep();
            StateChanged?.Invoke();
            return;
        }
        if (_addresses.Ds2SpeedHook != 0)
        {
            IsFreezeWorldEnabled = enable;
            UpdateDs2SpeedHook();
            UpdateDs2MotionBlurBypass();
            StateChanged?.Invoke();
            return;
        }
        if (_addresses.DirectGameSpeed != 0)
        {
            IsFreezeWorldEnabled = enable;
            UpdateDirectGameSpeed();
            if (!enable) ReleaseDs3CursorClip();
            ApplyFreezeWorldPostProcess(enable || Target.HasFrozenTargets);
            if (!_profile.IsDesPortEngine && _profile.ChrFlagsOffset != 0)
            {
                var flagsPtr = _memory.FollowPointers(_addresses.WorldChrMan, [_profile.PlayerInsOffset, _profile.ChrFlagsOffset], false);
                if (flagsPtr != 0) _memory.SetBit(flagsPtr, 0x40 | 0x80, enable); // NoAttack | NoMove
            }
            StateChanged?.Invoke();
            return;
        }

        if (_addresses.PauseRequest != 0)
        {
            _memory.Write(_addresses.PauseRequest, enable ? (byte)1 : (byte)2);
            ApplyFreezeWorldPostProcess(enable || Target.HasFrozenTargets);
            IsFreezeWorldEnabled = enable;
            StateChanged?.Invoke();
            return;
        }

        if (_addresses.IsWorldPaused == 0) return;
        _memory.WriteBytes(_addresses.IsWorldPaused, enable ? [0x0F, 0x85] : [0x0F, 0x84], protect: true);
        ApplyFreezeWorldPostProcess(enable || Target.HasFrozenTargets);

        IsFreezeWorldEnabled = enable;
        StateChanged?.Invoke();
    }

    private void UpdateDs2MotionBlurBypass()
    {
        if (!_memory.IsAttached) return;
        bool bypassBlur = IsNoBlurEnabled;
        bool bypassDof = IsFreeCamEnabled || IsFreezeWorldEnabled;
        if (DetectDs2LightingEngine())
        {
            // DS2 Lighting Engine requires Pass 0 of Ds2MotionBlurExec (motion vectors) to stay enabled,
            // otherwise the screen turns solid gray. Bypass ONLY Pass 1 (blur smear call at +0x54: E8 B7 02 00 00).
            if (_addresses.Ds2MotionBlurExec != 0)
            {
                nint blurPassCall = _addresses.Ds2MotionBlurExec + 0x54;
                _memory.WriteBytes(blurPassCall, bypassBlur ? [0x90, 0x90, 0x90, 0x90, 0x90] : [0xE8, 0xB7, 0x02, 0x00, 0x00], protect: true);
            }
            UpdateDs2LeFreezeVisuals(IsFreezeWorldEnabled, bypassBlur);
            return;
        }
        if (_addresses.Ds2MotionBlurExec != 0)
            _memory.WriteBytes(_addresses.Ds2MotionBlurExec, [bypassBlur ? (byte)0xC3 : (byte)0x48], protect: true);
        if (_addresses.Ds2DofExec != 0)
            _memory.WriteBytes(_addresses.Ds2DofExec, [bypassDof ? (byte)0xC3 : (byte)0x48], protect: true);
    }

    private void EnsureDs2LePostVarsResolved()
    {
        if (_ds2LePostVarsScanned || !_memory.IsAttached) return;
        _ds2LePostVarsScanned = true;
        try
        {
            using var proc = Process.GetProcessById(_memory.ProcessId);
            nint dxgiBase = 0;
            int dxgiSize = 0;
            foreach (ProcessModule m in proc.Modules)
            {
                if (m.ModuleName.Equals("dxgi.dll", StringComparison.OrdinalIgnoreCase))
                {
                    dxgiBase = m.BaseAddress;
                    dxgiSize = m.ModuleMemorySize;
                    break;
                }
            }
            if (dxgiBase == 0 || dxgiSize <= 0x10000) return;

            int scanLen = Math.Min(dxgiSize, 0x600000);
            byte[] buf = _memory.ReadBytes(dxgiBase, scanLen);
            if (buf.Length < 0x10000) return;

            // Halton jitter check: mov eax, [antialiasing_method]; cmp eax, 4; je +rel; add eax, -2; cmp eax, 1; ja noJitter
            short[] jitterPat =
            [
                0x8B, 0x05, -1, -1, -1, -1,
                0x83, 0xF8, 0x04,
                0x0F, 0x84, -1, -1, 0x00, 0x00,
                0x83, 0xC0, 0xFE,
                0x83, 0xF8, 0x01,
                0x0F, 0x87, -1, -1, 0x00, 0x00
            ];
            // motion_blur_mode: cmp [rip+disp32], ebx; je +0x????; cmp [rsp+0x40], bl; je ...
            short[] mbPat = [0x39, 0x1D, -1, -1, -1, -1, 0x0F, 0x84, -1, -1, 0x00, 0x00, 0x38, 0x5C, 0x24, 0x40, 0x0F, 0x84];

            int jitterIdx = FindMaskedPattern(buf, jitterPat);
            if (jitterIdx >= 0)
            {
                int jaRel = BitConverter.ToInt32(buf, jitterIdx + 23);
                int noJitterOff = jitterIdx + 27 + jaRel;
                int patchOff = jitterIdx + 9;
                int jmpRel = noJitterOff - (patchOff + 5);
                _ds2LeJitterPatchAddr = dxgiBase + patchOff;
                _origDs2LeJitterBytes = new byte[6];
                Array.Copy(buf, patchOff, _origDs2LeJitterBytes, 0, 6);
                _patchedDs2LeJitterBytes = new byte[6];
                _patchedDs2LeJitterBytes[0] = 0xE9;
                BitConverter.GetBytes(jmpRel).CopyTo(_patchedDs2LeJitterBytes, 1);
                _patchedDs2LeJitterBytes[5] = 0x90;
            }

            int mbIdx = FindMaskedPattern(buf, mbPat);
            if (mbIdx >= 0)
                _ds2LeMotionBlurModeAddr = dxgiBase + mbIdx + 6 + BitConverter.ToInt32(buf, mbIdx + 2);
        }
        catch { }
    }

    private static int FindMaskedPattern(byte[] buf, short[] pat)
    {
        int limit = buf.Length - pat.Length;
        for (int i = 0; i <= limit; i++)
        {
            bool ok = true;
            for (int j = 0; j < pat.Length; j++)
            {
                if (pat[j] >= 0 && buf[i + j] != (byte)pat[j]) { ok = false; break; }
            }
            if (ok) return i;
        }
        return -1;
    }

    private void UpdateDs2LeFreezeVisuals(bool freezeJitter, bool disableBlur)
    {
        if (!_memory.IsAttached) return;
        if (disableBlur || freezeJitter)
            EnsureDs2LePostVarsResolved();

        // Disable DS2LE per-object motion blur (smears frozen weapon swings / Remove Blur).
        if (disableBlur)
        {
            if (_ds2LeMotionBlurModeAddr != 0)
            {
                if (_savedDs2LeMotionBlurMode == null)
                {
                    int curMb = _memory.Read<int>(_ds2LeMotionBlurModeAddr);
                    if (curMb != 0)
                        _savedDs2LeMotionBlurMode = curMb;
                }
                if (_savedDs2LeMotionBlurMode.HasValue)
                    _memory.Write(_ds2LeMotionBlurModeAddr, 0);
            }
        }
        else if (_savedDs2LeMotionBlurMode.HasValue && _ds2LeMotionBlurModeAddr != 0)
        {
            _memory.Write(_ds2LeMotionBlurModeAddr, _savedDs2LeMotionBlurMode.Value);
            _savedDs2LeMotionBlurMode = null;
        }

        // Force Halton sub-pixel camera jitter to (0, 0) without switching AA mode / reallocating DLSS resources.
        if (freezeJitter)
        {
            if (_ds2LeJitterPatchAddr != 0 && _patchedDs2LeJitterBytes != null)
                _memory.WriteBytes(_ds2LeJitterPatchAddr, _patchedDs2LeJitterBytes, protect: true);
        }
        else if (_ds2LeJitterPatchAddr != 0 && _origDs2LeJitterBytes != null)
        {
            _memory.WriteBytes(_ds2LeJitterPatchAddr, _origDs2LeJitterBytes, protect: true);
        }
    }

    private void ApplyFreezeWorldPostProcess(bool freeze)
    {
        bool noBlur = IsNoBlurEnabled;
        if (_profile.IsDs2Engine)
        {
            UpdateDs2MotionBlurBypass();
            return;
        }
        bool disableSekiroTaa = freeze && IsNoBlurEnabled;
        if (_addresses.SekiroTaaJitter != 0)
            _memory.WriteBytes(_addresses.SekiroTaaJitter, disableSekiroTaa ? [0xEB] : [0x75], protect: true);
        if (_addresses.SekiroTaaPass != 0)
            _memory.WriteBytes(_addresses.SekiroTaaPass, disableSekiroTaa ? [0xEB] : [0x75], protect: true);
        if (_addresses.SekiroMotionBlurCall != 0 && (noBlur || _origSekiroMbCall != null))
            _memory.WriteBytes(_addresses.SekiroMotionBlurCall,
                noBlur ? [0x90, 0x90, 0x90, 0x90, 0x90] : _origSekiroMbCall!, protect: true);
        if (_addresses.Ds3MotionBlurPatch != 0)
            _memory.WriteBytes(_addresses.Ds3MotionBlurPatch,
                noBlur ? [0x31, 0xD2, 0x90] : [0x0F, 0x95, 0xC2], protect: true);
        if (_addresses.ErRadialBlurPatch != 0)
            _memory.WriteBytes(_addresses.ErRadialBlurPatch,
                noBlur ? [0x90, 0xE9] : [0x0F, 0x84], protect: true);
        if (_addresses.DsrDisplayConfig != 0)
        {
            nint dc = _memory.Read<nint>(_addresses.DsrDisplayConfig);
            if (dc >= 0x10000)
            {
                if (noBlur)
                {
                    _savedDsrBlur ??= _memory.Read<int>(dc + 0x660);
                    _memory.Write(dc + 0x660, 0);
                }
                else if (_savedDsrBlur.HasValue)
                {
                    _memory.Write(dc + 0x660, _savedDsrBlur.Value);
                    _savedDsrBlur = null;
                }
            }
        }
        if (_profile.IsBbPortEngine && _profile.FixedCodeBase != 0)
        {
            nint b = _profile.FixedCodeBase;
            byte[] jz32 = noBlur ? [0x90, 0xE9] : [0x0F, 0x84];
            byte[] jz8  = noBlur ? [0xEB] : [0x74];
            // Bloodborne 01.09 per-frame m_bEnableMotionBlur (+0x2968) checks (disables velocity map + motion blur pass)
            _memory.WriteBytes(b + 0x1891B55, jz32, protect: true);
            _memory.WriteBytes(b + 0x22A1144, jz32, protect: true);
            _memory.WriteBytes(b + 0x22A33C3, jz32, protect: true);
            _memory.WriteBytes(b + 0x22A368F, jz8,  protect: true);
            _memory.WriteBytes(b + 0x22A3EF5, jz32, protect: true);
            _memory.WriteBytes(b + 0x22A527D, jz8,  protect: true);
            _memory.WriteBytes(b + 0x22A755F, jz32, protect: true);
        }

        if (_addresses.GxRenderer == 0) return;

        var aaConfig = _memory.FollowPointers(_addresses.GxRenderer, [_profile.GxAaConfigOffset], true);
        if (aaConfig != 0)
        {
            _memory.Write(aaConfig + _profile.GxDisableTaaOffset, freeze ? (byte)1 : (byte)0);
            if (noBlur)
            {
                _savedMotionBlur ??= _memory.Read<byte>(aaConfig + _profile.GxEnableMotionBlurOffset);
                _memory.Write(aaConfig + _profile.GxEnableMotionBlurOffset, (byte)0);
            }
            else if (_savedMotionBlur.HasValue)
            {
                _memory.Write(aaConfig + _profile.GxEnableMotionBlurOffset, _savedMotionBlur.Value);
                _savedMotionBlur = null;
        _savedDsrBlur = null;
            }
        }
    }

    public void ToggleGameSpeed(bool enable)
    {
        if (!_memory.IsAttached || (_addresses.CSFlipperImp == 0 && _addresses.DirectGameSpeed == 0 && _addresses.WorldStepLoad == 0 && _addresses.Ds2SpeedHook == 0)) return;
        IsGameSpeedEnabled = enable;
        ApplyGameSpeedMemory(enable);
        AppConfig.Current.GetGame(_profile.Id).SavedGameSpeedEnabled = enable;
        AppConfig.Current.Save();
        StateChanged?.Invoke();
    }

    public void UpdateGameSpeedIfActive(float value)
    {
        if (!IsGameSpeedEnabled || !_memory.IsAttached) return;
        if (_profile.IsBbPortEngine)
        {
            UpdateBbSpeedHook();
            return;
        }
        if (_addresses.WorldStepLoad != 0)
        {
            UpdateDsrWorldStep();
            return;
        }
        if (_addresses.Ds2SpeedHook != 0)
        {
            UpdateDs2SpeedHook();
            return;
        }
        if (_addresses.DirectGameSpeed != 0)
        {
            UpdateDirectGameSpeed();
            return;
        }
        if (_addresses.CSFlipperImp == 0) return;
        var flipper = _memory.Read<nint>(_addresses.CSFlipperImp);
        if (flipper != 0) _memory.Write(flipper + _profile.GameSpeedOffset, Compat.Clamp(value, 0.05f, 20f));
    }

    private void UpdateDirectGameSpeed()
    {
        if (!_memory.IsAttached || _addresses.DirectGameSpeed == 0) return;
        float speed = IsFreezeWorldEnabled
            ? 0f
            : IsGameSpeedEnabled
                ? Compat.Clamp(AppConfig.Current.GetGame(_profile.Id).GameSpeedValue, 0.05f, 20f)
                : 1.0f;

        if (_addresses.Ds3SfxImp != 0)
        {
            nint gxf = _memory.FollowPointer(_addresses.Ds3SfxImp, 0x58, true);
            if (gxf >= 0x10000)
                _memory.Write(gxf + 0x5D0, IsFreezeWorldEnabled ? 0f : (IsGameSpeedEnabled ? speed : 1.0f));
        }

        if (_addresses.Ds3ChrSpeedMul != 0)
        {
            byte[] chrPatch = IsFreezeWorldEnabled
                ? [0x0F, 0x57, 0xC0, 0x90, 0x90, 0x90, 0x90, 0x90] // xorps xmm0, xmm0; 5x nop
                : [0xF3, 0x0F, 0x59, 0x83, 0x60, 0x09, 0x00, 0x00]; // mulss xmm0, [rbx+0x960]
            _memory.WriteBytes(_addresses.Ds3ChrSpeedMul, chrPatch, protect: true);
        }

        if (_addresses.Ds3BulletUpdate != 0)
        {
            byte[] bulPatch = IsFreezeWorldEnabled
                ? [0x0F, 0x57, 0xFF] // xorps xmm7, xmm7 (dt = 0 for movement, timers & lifetime; keeps hitboxes alive!)
                : [0x0F, 0x28, 0xF9]; // movaps xmm7, xmm1
            _memory.WriteBytes(_addresses.Ds3BulletUpdate, bulPatch, protect: true);
        }

        if (_addresses.Ds3BulletSpawn != 0)
        {
            byte[] spawnPatch = IsFreezeWorldEnabled
                ? [0x31, 0xC0, 0xC3, 0x90, 0x90, 0x90] // xor eax, eax; ret; 3x nop (no stacked bullets during freeze)
                : [0x40, 0x53, 0x48, 0x83, 0xEC, 0x30]; // push rbx; sub rsp, 0x30
            _memory.WriteBytes(_addresses.Ds3BulletSpawn, spawnPatch, protect: true);
        }

        // Stop DS3 enemy/boss AI thinking, attacks, and mid-attack turning during Freeze World:
        // ChrDbgFlags+0x0B = AllNoAttack, +0x0C = AllNoMove (zeroes turn speed in ChrCtrl), +0x0D = AllNoUpdateAI.
        if (_profile.Id == GameProfile.DarkSouls3.Id && _addresses.ChrDbgFlags != 0)
        {
            byte dbgFreeze = IsFreezeWorldEnabled ? (byte)1 : (byte)0;
            _memory.WriteBytes(_addresses.ChrDbgFlags + 0x0B, [dbgFreeze, dbgFreeze, dbgFreeze]);
        }

        // In DS3, DirectGameSpeed writes [rbx+0x960] at the END of each frame, while Ds3ChrSpeedMul reads it at the START.
        // Keep DirectGameSpeed at 1.0f (or GameSpeedValue) when Ds3ChrSpeedMul handles Freeze World, so [rbx+0x960] stays
        // non-zero and Frame +1 immediately advances characters on the very first frame in sync with projectiles!
        float directSpeed = (IsFreezeWorldEnabled && _addresses.Ds3ChrSpeedMul != 0)
            ? (IsGameSpeedEnabled ? Compat.Clamp(AppConfig.Current.GetGame(_profile.Id).GameSpeedValue, 0.05f, 20f) : 1.0f)
            : speed;
        _memory.WriteBytes(_addresses.DirectGameSpeed, BitConverter.GetBytes(directSpeed), protect: true);
    }

    public void ToggleGodMode(bool enable)
    {
        if (!IsGameLoaded) return;
        ApplyGodModeMemory(enable);
        IsGodModeEnabled = enable;
        AppConfig.Current.GetGame(_profile.Id).SavedGodMode = enable;
        AppConfig.Current.Save();
        StateChanged?.Invoke();
    }

    public void ToggleNoHit(bool enable)
    {
        if (!IsGameLoaded) return;
        ApplyNoHitMemory(enable);
        IsNoHitEnabled = enable;
        AppConfig.Current.GetGame(_profile.Id).SavedNoHit = enable;
        AppConfig.Current.Save();
        StateChanged?.Invoke();
    }

    public void ToggleOneHitKill(bool enable)
    {
        if (!_memory.IsAttached || !SupportsOneHitKill) return;
        IsOneHitKillEnabled = enable;
        ApplyOneHitKillMemory(enable);
        if (SupportsPlayerDamageMult)
            ApplyPlayerDamageMultMemory(AppConfig.Current.GetGame(_profile.Id).PlayerDamageMultiplier);
        AppConfig.Current.GetGame(_profile.Id).SavedOneHitKill = enable;
        AppConfig.Current.Save();
        StateChanged?.Invoke();
    }

    private void ApplyOneHitKillMemory(bool enable)
    {
        if (_profile.DamageMultKind is DamageMultHookKind.Xmm6R12Attacker or DamageMultHookKind.Xmm6R13Attacker or DamageMultHookKind.SekiroXmm9 or DamageMultHookKind.Ds2SubHp or DamageMultHookKind.BbApplyDamage or DamageMultHookKind.DesApplyDamage)
        {
            if (_addresses.ChrDbgFlags != 0 && _profile.DbgExterminateOffset >= 0)
                _memory.Write(_addresses.ChrDbgFlags + _profile.DbgExterminateOffset, (byte)0);
            ApplyPlayerDamageMultMemory(AppConfig.Current.GetGame(_profile.Id).PlayerDamageMultiplier);
            return;
        }
        if (_addresses.ChrDbgFlags != 0 && _profile.DbgExterminateOffset >= 0)
            _memory.Write(_addresses.ChrDbgFlags + _profile.DbgExterminateOffset, enable ? (byte)1 : (byte)0);
    }

    public void UpdatePlayerDamageMultiplier(float mult)
    {
        if (!_memory.IsAttached || !SupportsPlayerDamageMult) return;
        ApplyPlayerDamageMultMemory(mult);
    }

    private nint _ds3AtkParamTbl;
    private long[]? _ds3AtkRowOffsets;
    private ushort[]? _ds3AtkOrigValues;
    private static readonly int[] Ds3AtkDamageFieldOffsets = [0x3E, 0x40, 0x42, 0x44, 0x186, 0x50, 0x52, 0x54, 0x56, 0x188];

    private void ApplyDs3AtkParamDamageMult(float mult)
    {
        if (_addresses.SoloParamRepository == 0) return;
        nint spr = _memory.Read<nint>(_addresses.SoloParamRepository);
        if (spr < 0x10000) return;
        // Slot 8 = AtkParam_Pc: spr + 0x70 + 8 * 0x48 (+0x2B0) -> +0x68 (holder) -> +0x68 (param table)
        nint cap = _memory.Read<nint>(spr + 0x70 + 8 * 0x48);
        if (cap < 0x10000) return;
        nint holder = _memory.Read<nint>(cap + 0x68);
        if (holder < 0x10000) return;
        nint tbl = _memory.Read<nint>(holder + 0x68);
        if (tbl < 0x10000) return;

        bool needScale = !IsOneHitKillEnabled && MathF.Abs(mult - 1.0f) >= 0.005f;
        if (!needScale && (_ds3AtkOrigValues == null || _ds3AtkParamTbl != tbl)) return;

        const int fieldCount = 10;
        const int maxFieldEnd = 0x18A;

        if (_ds3AtkParamTbl != tbl || _ds3AtkRowOffsets == null || _ds3AtkOrigValues == null)
        {
            ushort rowCount = _memory.Read<ushort>(tbl + 0x0A);
            if (rowCount == 0 || rowCount > 20000) return;
            var entries = _memory.ReadBytes(tbl + 0x40, rowCount * 24);
            if (entries.Length < rowCount * 24) return;

            var offs = new long[rowCount];
            long minOff = long.MaxValue, maxOff = 0;
            for (int i = 0; i < rowCount; i++)
            {
                long roff = BitConverter.ToInt64(entries, i * 24 + 8);
                offs[i] = roff;
                if (roff > 0 && roff < 0x4000000)
                {
                    if (roff < minOff) minOff = roff;
                    if (roff > maxOff) maxOff = roff;
                }
            }
            if (minOff >= maxOff) return;

            int span = (int)(maxOff - minOff + maxFieldEnd);
            var data = _memory.ReadBytes(tbl + (nint)minOff, span);
            if (data.Length < span) return;

            var orig = new ushort[rowCount * fieldCount];
            for (int i = 0; i < rowCount; i++)
            {
                long roff = offs[i];
                if (roff < minOff || roff > maxOff) continue;
                int baseIdx = (int)(roff - minOff);
                for (int f = 0; f < fieldCount; f++)
                    orig[i * fieldCount + f] = BitConverter.ToUInt16(data, baseIdx + Ds3AtkDamageFieldOffsets[f]);
            }

            _ds3AtkParamTbl = tbl;
            _ds3AtkRowOffsets = offs;
            _ds3AtkOrigValues = orig;
        }

        {
            var offs = _ds3AtkRowOffsets;
            var orig = _ds3AtkOrigValues;
            long minOff = long.MaxValue, maxOff = 0;
            for (int i = 0; i < offs.Length; i++)
            {
                long roff = offs[i];
                if (roff > 0 && roff < 0x4000000)
                {
                    if (roff < minOff) minOff = roff;
                    if (roff > maxOff) maxOff = roff;
                }
            }
            if (minOff >= maxOff) return;
            int span = (int)(maxOff - minOff + maxFieldEnd);
            var data = _memory.ReadBytes(tbl + (nint)minOff, span);
            if (data.Length < span) return;

            for (int i = 0; i < offs.Length; i++)
            {
                long roff = offs[i];
                if (roff < minOff || roff > maxOff) continue;
                int baseIdx = (int)(roff - minOff);
                for (int f = 0; f < fieldCount; f++)
                {
                    ushort ov = orig[i * fieldCount + f];
                    ushort nv = (!needScale || ov == 0)
                        ? ov
                        : (ushort)Math.Max(1, Math.Min(65000, (int)Math.Round(ov * mult)));
                    int p = baseIdx + Ds3AtkDamageFieldOffsets[f];
                    data[p] = (byte)(nv & 0xFF);
                    data[p + 1] = (byte)(nv >> 8);
                }
            }
            _memory.WriteBytes(tbl + (nint)minOff, data);
        }
    }

    private void ApplyPlayerDamageMultMemory(float mult)
    {
        if (_profile.DamageMultKind == DamageMultHookKind.Ds3AtkParam)
        {
            ApplyDs3AtkParamDamageMult(mult);
            return;
        }
        if (_addresses.DamageMultHook == 0 || _addresses.WorldChrMan == 0) return;

        bool isPlayerOnlyHook = _profile.DamageMultKind is DamageMultHookKind.Xmm6R12Attacker or DamageMultHookKind.Xmm6R13Attacker or DamageMultHookKind.SekiroXmm9 or DamageMultHookKind.Ds2SubHp or DamageMultHookKind.BbApplyDamage or DamageMultHookKind.DesApplyDamage;
        bool needHook = isPlayerOnlyHook
            ? (IsOneHitKillEnabled || MathF.Abs(mult - 1.0f) >= 0.005f)
            : (!IsOneHitKillEnabled && MathF.Abs(mult - 1.0f) >= 0.005f);
        if (!needHook)
        {
            if (_origDamageMultHook != null)
                _memory.WriteBytes(_addresses.DamageMultHook, _origDamageMultHook, protect: true);
            return;
        }

        const int dataMultOff = 0x80;
        const int dataWcmOff = 0x88;

        if (_profile.DamageMultKind == DamageMultHookKind.DesApplyDamage)
        {
            const int patchLen = 10;
            if (_origDamageMultHook == null)
            {
                var cur = _memory.ReadBytes(_addresses.DamageMultHook, patchLen);
                if (cur.Length == patchLen && cur[0] != 0xE9) _origDamageMultHook = cur;
                else _origDamageMultHook = [0x45, 0x8B, 0xA6, 0x6C, 0x01, 0x00, 0x00, 0x44, 0x89, 0xEE];
            }

            if (_damageMultCave == 0)
            {
                _damageMultCave = _memory.BaseAddress + 0x1E7B100;

                var code = new List<byte>(112);
                // Original 10 bytes: mov r12d, [r14+0x16C]; mov esi, r13d
                code.AddRange(_origDamageMultHook);
                // test r12d, r12d; jle done
                code.AddRange([0x45, 0x85, 0xE4, 0x7E]);
                int jleDone = code.Count; code.Add(0);
                // mov rax, [rip + dataWcmOff]; mov rax, [rax]; test rax, rax; jz done
                code.AddRange([0x48, 0x8B, 0x05]);
                int wcmDispPos = code.Count; code.AddRange([0, 0, 0, 0]);
                code.AddRange([0x48, 0x8B, 0x00, 0x48, 0x85, 0xC0, 0x74]);
                int jzDone = code.Count; code.Add(0);
                // cmp rbx, [rax + 0x258] (PlayerIns); je done
                code.AddRange([0x48, 0x3B, 0x98, 0x58, 0x02, 0x00, 0x00, 0x74]);
                int jeDone = code.Count; code.Add(0);
                // sub rsp, 0x20; vmovdqu [rsp], xmm0
                code.AddRange([0x48, 0x83, 0xEC, 0x20, 0xC5, 0xFA, 0x7F, 0x04, 0x24]);
                // vcvtsi2ss xmm0, xmm0, r12d; vmulss xmm0, xmm0, [rip + dataMultOff]; vcvttss2si r12d, xmm0
                code.AddRange([0xC4, 0xC1, 0x7A, 0x2A, 0xC4, 0xC5, 0xFA, 0x59, 0x05]);
                int multDispPos = code.Count; code.AddRange([0, 0, 0, 0]);
                code.AddRange([0xC4, 0x61, 0x7A, 0x2C, 0xE0]);
                // test r12d, r12d; jnz store; mov r12d, 1
                code.AddRange([0x45, 0x85, 0xE4, 0x75, 0x06, 0x41, 0xBC, 0x01, 0x00, 0x00, 0x00]);
                // mov [r14+0x16C], r12d; vmovdqu xmm0, [rsp]; add rsp, 0x20
                code.AddRange([0x45, 0x89, 0xA6, 0x6C, 0x01, 0x00, 0x00, 0xC5, 0xFA, 0x6F, 0x04, 0x24, 0x48, 0x83, 0xC4, 0x20]);

                int donePos = code.Count;
                code.Add(0xE9);
                int jmpBack = (int)((_addresses.DamageMultHook + patchLen) - (_damageMultCave + code.Count + 4));
                code.AddRange(BitConverter.GetBytes(jmpBack));

                var arr = code.ToArray();
                Buffer.BlockCopy(BitConverter.GetBytes(dataWcmOff - (wcmDispPos + 4)), 0, arr, wcmDispPos, 4);
                Buffer.BlockCopy(BitConverter.GetBytes(dataMultOff - (multDispPos + 4)), 0, arr, multDispPos, 4);
                arr[jleDone] = (byte)(donePos - (jleDone + 1));
                arr[jzDone] = (byte)(donePos - (jzDone + 1));
                arr[jeDone] = (byte)(donePos - (jeDone + 1));

                _memory.WriteBytes(_damageMultCave, arr, protect: true);
                _memory.WriteBytes(_damageMultCave + dataWcmOff, BitConverter.GetBytes((long)_addresses.WorldChrMan), protect: true);
            }

            _memory.WriteBytes(_damageMultCave + dataMultOff, BitConverter.GetBytes(IsOneHitKillEnabled ? 99999.0f : mult), protect: true);

            var jmpDes = new byte[patchLen];
            jmpDes[0] = 0xE9;
            int relDes = (int)(_damageMultCave - (_addresses.DamageMultHook + 5));
            Buffer.BlockCopy(BitConverter.GetBytes(relDes), 0, jmpDes, 1, 4);
            for (int i = 5; i < patchLen; i++) jmpDes[i] = 0x90;
            _memory.WriteBytes(_addresses.DamageMultHook, jmpDes, protect: true);
            return;
        }

        if (_profile.DamageMultKind == DamageMultHookKind.BbApplyDamage)
        {
            const int patchLen = 10;
            if (_origDamageMultHook == null)
            {
                var cur = _memory.ReadBytes(_addresses.DamageMultHook, patchLen);
                if (cur.Length == patchLen && cur[0] != 0xE9) _origDamageMultHook = cur;
                else _origDamageMultHook = [0xC5, 0xFA, 0x2C, 0xC1, 0x89, 0x81, 0x2C, 0x02, 0x00, 0x00];
            }

            if (_damageMultCave == 0)
            {
                _damageMultCave = _memory.AllocateNear(_addresses.DamageMultHook, 0x100);
                if (_damageMultCave == 0) return;

                var code = new List<byte>(80);
                // r14 = target ChrDataModule ([r14+0x08] = target ChrIns), xmm1 = final float damage, rax = scratch
                // test r14, r14; jz orig
                code.AddRange([0x4D, 0x85, 0xF6, 0x74]);
                int jzOrig1 = code.Count; code.Add(0);
                // mov rax, [rip + dataWcmOff]; mov rax, [rax]; test rax, rax; jz orig
                code.AddRange([0x48, 0x8B, 0x05]);
                int wcmDispPos = code.Count; code.AddRange([0, 0, 0, 0]);
                code.AddRange([0x48, 0x8B, 0x00, 0x48, 0x85, 0xC0, 0x74]);
                int jzOrig2 = code.Count; code.Add(0);
                // mov rax, [rax + 0x60] (PlayerIns); cmp rax, [r14 + 0x08]; je orig
                code.AddRange([0x48, 0x8B, 0x40, 0x60, 0x49, 0x3B, 0x46, 0x08, 0x74]);
                int jeOrig3 = code.Count; code.Add(0);
                // vmulss xmm1, xmm1, dword ptr [rip + dataMultOff]
                code.AddRange([0xC5, 0xF2, 0x59, 0x0D]);
                int multDispPos = code.Count; code.AddRange([0, 0, 0, 0]);

                int origPos = code.Count;
                code.AddRange(_origDamageMultHook); // vcvttss2si eax, xmm1; mov [rcx+0x22C], eax
                code.Add(0xE9);
                int jmpBack = (int)((_addresses.DamageMultHook + patchLen) - (_damageMultCave + code.Count + 4));
                code.AddRange(BitConverter.GetBytes(jmpBack));

                var arr = code.ToArray();
                Buffer.BlockCopy(BitConverter.GetBytes(dataWcmOff - (wcmDispPos + 4)), 0, arr, wcmDispPos, 4);
                Buffer.BlockCopy(BitConverter.GetBytes(dataMultOff - (multDispPos + 4)), 0, arr, multDispPos, 4);
                arr[jzOrig1] = (byte)(origPos - (jzOrig1 + 1));
                arr[jzOrig2] = (byte)(origPos - (jzOrig2 + 1));
                arr[jeOrig3] = (byte)(origPos - (jeOrig3 + 1));

                _memory.WriteBytes(_damageMultCave, arr);
                _memory.Write(_damageMultCave + dataWcmOff, _addresses.WorldChrMan);
            }

            _memory.Write(_damageMultCave + dataMultOff, IsOneHitKillEnabled ? 99999.0f : mult);

            var jmpBb = new byte[patchLen];
            jmpBb[0] = 0xE9;
            int relBb = (int)(_damageMultCave - (_addresses.DamageMultHook + 5));
            Buffer.BlockCopy(BitConverter.GetBytes(relBb), 0, jmpBb, 1, 4);
            for (int i = 5; i < patchLen; i++) jmpBb[i] = 0x90;
            _memory.WriteBytes(_addresses.DamageMultHook, jmpBb, protect: true);
            return;
        }

        if (_profile.DamageMultKind == DamageMultHookKind.SekiroXmm9)
        {
            const int patchLen = 5;
            if (_origDamageMultHook == null)
            {
                var cur = _memory.ReadBytes(_addresses.DamageMultHook, patchLen);
                if (cur.Length == patchLen && cur[0] != 0xE9) _origDamageMultHook = cur;
                else _origDamageMultHook = [0xF3, 0x41, 0x0F, 0x2C, 0xC1];
            }

            if (_damageMultCave == 0)
            {
                _damageMultCave = _memory.AllocateNear(_addresses.DamageMultHook, 0x100);
                if (_damageMultCave == 0) return;

                var code = new List<byte>(80);
                code.AddRange(_origDamageMultHook); // cvttss2si eax, xmm9 (5)
                // cmp dword ptr [r15+0x28], 5; je skip_all
                code.AddRange([0x41, 0x83, 0x7F, 0x28, 0x05, 0x74]);
                int jeSkipAll = code.Count; code.Add(0);
                // push rcx; mov rcx, [rip + dataWcmOff]; mov rcx, [rcx]; test rcx, rcx; jz skip
                code.Add(0x51);
                code.AddRange([0x48, 0x8B, 0x0D]);
                int wcmDispPos = code.Count; code.AddRange([0, 0, 0, 0]);
                code.AddRange([0x48, 0x8B, 0x09, 0x48, 0x85, 0xC9, 0x74]);
                int jzSkip = code.Count; code.Add(0);
                // mov rcx, [rcx + 0x88]; cmp rcx, [r15 + 0x190]; jne skip
                code.AddRange([0x48, 0x8B, 0x89, 0x88, 0x00, 0x00, 0x00, 0x49, 0x3B, 0x8F, 0x90, 0x01, 0x00, 0x00, 0x75]);
                int jneSkip = code.Count; code.Add(0);
                // cvtss2sd xmm9, xmm9; mulsd xmm9, [rip + dataMultOff]; cvttsd2si eax, xmm9
                code.AddRange([0xF3, 0x45, 0x0F, 0x5A, 0xC9, 0xF2, 0x44, 0x0F, 0x59, 0x0D]);
                int multDispPos = code.Count; code.AddRange([0, 0, 0, 0]);
                code.AddRange([0xF2, 0x41, 0x0F, 0x2C, 0xC1]);

                int skipPos = code.Count;
                code.Add(0x59); // pop rcx

                int skipAllPos = code.Count;
                code.Add(0xE9);
                int jmpBack = (int)((_addresses.DamageMultHook + patchLen) - (_damageMultCave + code.Count + 4));
                code.AddRange(BitConverter.GetBytes(jmpBack));

                var arr = code.ToArray();
                Buffer.BlockCopy(BitConverter.GetBytes(dataWcmOff - (wcmDispPos + 4)), 0, arr, wcmDispPos, 4);
                Buffer.BlockCopy(BitConverter.GetBytes(dataMultOff - (multDispPos + 4)), 0, arr, multDispPos, 4);
                arr[jeSkipAll] = (byte)(skipAllPos - (jeSkipAll + 1));
                arr[jzSkip] = (byte)(skipPos - (jzSkip + 1));
                arr[jneSkip] = (byte)(skipPos - (jneSkip + 1));

                _memory.WriteBytes(_damageMultCave, arr);
                _memory.Write(_damageMultCave + dataWcmOff, _addresses.WorldChrMan);
            }

            _memory.Write(_damageMultCave + dataMultOff, IsOneHitKillEnabled ? 99999.0 : (double)mult);

            var jmp5 = new byte[patchLen];
            jmp5[0] = 0xE9;
            int rel5 = (int)(_damageMultCave - (_addresses.DamageMultHook + 5));
            Buffer.BlockCopy(BitConverter.GetBytes(rel5), 0, jmp5, 1, 4);
            _memory.WriteBytes(_addresses.DamageMultHook, jmp5, protect: true);
            return;
        }

        if (_profile.DamageMultKind is DamageMultHookKind.Xmm6R12Attacker or DamageMultHookKind.Xmm6R13Attacker)
        {
            bool isR13 = _profile.DamageMultKind == DamageMultHookKind.Xmm6R13Attacker;
            int patchLen = isR13 ? 10 : 14;
            if (_origDamageMultHook == null)
            {
                var cur = _memory.ReadBytes(_addresses.DamageMultHook, patchLen);
                if (cur.Length == patchLen && cur[0] != 0xE9) _origDamageMultHook = cur;
                else _origDamageMultHook = isR13
                    ? [0xC7, 0x85, 0x80, 0x01, 0x00, 0x00, 0x00, 0x00, 0x80, 0x3F]
                    : [0x41, 0x8B, 0x86, 0x84, 0x01, 0x00, 0x00, 0x41, 0x89, 0x86, 0xBC, 0x01, 0x00, 0x00];
            }

            if (_damageMultCave == 0)
            {
                _damageMultCave = _memory.AllocateNear(_addresses.DamageMultHook, 0x100);
                if (_damageMultCave == 0) return;

                var code = new List<byte>(80);
                // mov rax, [rip + dataWcmOff]
                code.AddRange([0x48, 0x8B, 0x05]);
                int wcmDispPos = code.Count; code.AddRange([0, 0, 0, 0]);
                // mov rax, [rax]; test rax, rax; jz orig
                code.AddRange([0x48, 0x8B, 0x00, 0x48, 0x85, 0xC0, 0x74]);
                int jzOrig1 = code.Count; code.Add(0);
                // cmp r12/r13, [rax + PlayerInsOffset]; jne orig
                code.AddRange([0x4C, 0x3B, isR13 ? (byte)0xA8 : (byte)0xA0]);
                code.AddRange(BitConverter.GetBytes(_profile.PlayerInsOffset));
                code.Add(0x75);
                int jneOrig2 = code.Count; code.Add(0);
                // mulss xmm6, [rip + dataMultOff]
                code.AddRange([0xF3, 0x0F, 0x59, 0x35]);
                int multDispPos = code.Count; code.AddRange([0, 0, 0, 0]);

                int origPos = code.Count;
                code.AddRange(_origDamageMultHook);
                code.Add(0xE9);
                int jmpBack = (int)((_addresses.DamageMultHook + patchLen) - (_damageMultCave + code.Count + 4));
                code.AddRange(BitConverter.GetBytes(jmpBack));

                var arr = code.ToArray();
                Buffer.BlockCopy(BitConverter.GetBytes(dataWcmOff - (wcmDispPos + 4)), 0, arr, wcmDispPos, 4);
                Buffer.BlockCopy(BitConverter.GetBytes(dataMultOff - (multDispPos + 4)), 0, arr, multDispPos, 4);
                arr[jzOrig1] = (byte)(origPos - (jzOrig1 + 1));
                arr[jneOrig2] = (byte)(origPos - (jneOrig2 + 1));

                _memory.WriteBytes(_damageMultCave, arr);
                _memory.Write(_damageMultCave + dataWcmOff, _addresses.WorldChrMan);
            }

            _memory.Write(_damageMultCave + dataMultOff, IsOneHitKillEnabled ? 99999.0f : mult);

            var jmpX = new byte[patchLen];
            jmpX[0] = 0xE9;
            int relX = (int)(_damageMultCave - (_addresses.DamageMultHook + 5));
            Buffer.BlockCopy(BitConverter.GetBytes(relX), 0, jmpX, 1, 4);
            for (int i = 5; i < patchLen; i++) jmpX[i] = 0x90;
            _memory.WriteBytes(_addresses.DamageMultHook, jmpX, protect: true);
            return;
        }

        if (_profile.DamageMultKind == DamageMultHookKind.Ds2SubHp)
        {
            const int patchLen = 8;
            if (_origDamageMultHook == null)
            {
                var cur = _memory.ReadBytes(_addresses.DamageMultHook, patchLen);
                if (cur.Length == patchLen && cur[0] != 0xE9) _origDamageMultHook = cur;
                else _origDamageMultHook = [0x4C, 0x8B, 0xF1, 0x48, 0x8B, 0x09, 0x8B, 0xF2];
            }

            if (_damageMultCave == 0)
            {
                _damageMultCave = _memory.AllocateNear(_addresses.DamageMultHook, 0x100);
                if (_damageMultCave == 0) return;

                var code = new List<byte>(128);
                // Original 8 bytes: mov r14, rcx; mov rcx, [rcx]; mov esi, edx
                code.AddRange(_origDamageMultHook);
                // test esi, esi; jle done
                code.AddRange([0x85, 0xF6, 0x7E]);
                int jleDone = code.Count; code.Add(0);
                // push rax; mov rax, [rip + dataWcmOff]; mov rax, [rax]; test rax, rax; jz popDone
                code.Add(0x50);
                code.AddRange([0x48, 0x8B, 0x05]);
                int gmDispPos = code.Count; code.AddRange([0, 0, 0, 0]);
                code.AddRange([0x48, 0x8B, 0x00, 0x48, 0x85, 0xC0, 0x74]);
                int jzPopDone = code.Count; code.Add(0);
                // cmp rcx, [rax + 0xD0] (PlayerCtrl); je popDone
                code.AddRange([0x48, 0x3B, 0x88, 0xD0, 0x00, 0x00, 0x00, 0x74]);
                int jePopDone = code.Count; code.Add(0);
                // sub rsp, 0x20; movdqu [rsp], xmm0; movdqu [rsp+0x10], xmm1
                code.AddRange([0x48, 0x83, 0xEC, 0x20, 0xF3, 0x0F, 0x7F, 0x04, 0x24, 0xF3, 0x0F, 0x7F, 0x4C, 0x24, 0x10]);
                // cvtsi2ss xmm0, esi; mulss xmm0, [rip + dataMultOff]; cvtss2si esi, xmm0
                code.AddRange([0xF3, 0x0F, 0x2A, 0xC6, 0xF3, 0x0F, 0x59, 0x05]);
                int multDispPos = code.Count; code.AddRange([0, 0, 0, 0]);
                code.AddRange([0xF3, 0x0F, 0x2D, 0xF0]);
                // test esi, esi; jnz restXmm; xorps xmm1, xmm1; comiss xmm0, xmm1; jbe restXmm; mov esi, 1
                code.AddRange([0x85, 0xF6, 0x75]);
                int jnzRestXmm = code.Count; code.Add(0);
                code.AddRange([0x0F, 0x57, 0xC9, 0x0F, 0x2F, 0xC1, 0x76]);
                int jbeRestXmm = code.Count; code.Add(0);
                code.AddRange([0xBE, 0x01, 0x00, 0x00, 0x00]);

                int restXmmPos = code.Count;
                code.AddRange([0xF3, 0x0F, 0x6F, 0x04, 0x24, 0xF3, 0x0F, 0x6F, 0x4C, 0x24, 0x10, 0x48, 0x83, 0xC4, 0x20]);

                int popDonePos = code.Count;
                code.Add(0x58); // pop rax

                int donePos = code.Count;
                code.Add(0xE9);
                int jmpBack = (int)((_addresses.DamageMultHook + patchLen) - (_damageMultCave + code.Count + 4));
                code.AddRange(BitConverter.GetBytes(jmpBack));

                var arr = code.ToArray();
                Buffer.BlockCopy(BitConverter.GetBytes(dataWcmOff - (gmDispPos + 4)), 0, arr, gmDispPos, 4);
                Buffer.BlockCopy(BitConverter.GetBytes(dataMultOff - (multDispPos + 4)), 0, arr, multDispPos, 4);
                arr[jleDone] = (byte)(donePos - (jleDone + 1));
                arr[jzPopDone] = (byte)(popDonePos - (jzPopDone + 1));
                arr[jePopDone] = (byte)(popDonePos - (jePopDone + 1));
                arr[jnzRestXmm] = (byte)(restXmmPos - (jnzRestXmm + 1));
                arr[jbeRestXmm] = (byte)(restXmmPos - (jbeRestXmm + 1));

                _memory.WriteBytes(_damageMultCave, arr);
                _memory.Write(_damageMultCave + dataWcmOff, _addresses.WorldChrMan);
            }

            _memory.Write(_damageMultCave + dataMultOff, IsOneHitKillEnabled ? 99999.0f : mult);

            var jmp8 = new byte[patchLen];
            jmp8[0] = 0xE9;
            int rel8 = (int)(_damageMultCave - (_addresses.DamageMultHook + 5));
            Buffer.BlockCopy(BitConverter.GetBytes(rel8), 0, jmp8, 1, 4);
            jmp8[5] = 0x90; jmp8[6] = 0x90; jmp8[7] = 0x90;
            _memory.WriteBytes(_addresses.DamageMultHook, jmp8, protect: true);
            return;
        }

        if (_origDamageMultHook == null)
        {
            var cur = _memory.ReadBytes(_addresses.DamageMultHook, 9);
            if (cur.Length == 9 && cur[0] != 0xE9) _origDamageMultHook = cur;
            else _origDamageMultHook = [0x89, 0x54, 0x24, 0x10, 0x53, 0x48, 0x83, 0xEC, 0x20];
        }

        if (_damageMultCave == 0)
        {
            _damageMultCave = _memory.AllocateNear(_addresses.DamageMultHook, 0x100);
            if (_damageMultCave == 0) return;

            var code = new List<byte>(128);
            // mov rax, [rip + dataWcmOff]
            code.AddRange([0x48, 0x8B, 0x05]);
            int wcmDispPos = code.Count;
            code.AddRange([0, 0, 0, 0]);
            // mov rax, [rax]; test rax, rax; jz orig
            code.AddRange([0x48, 0x8B, 0x00, 0x48, 0x85, 0xC0, 0x74]);
            int jzOrig1 = code.Count; code.Add(0);
            // cmp rcx, [rax + 0x68]; je orig
            code.AddRange([0x48, 0x3B, 0x48, 0x68, 0x74]);
            int jeOrig2 = code.Count; code.Add(0);
            // mov r8d, [rcx + 0x3E8]; cmp edx, r8d; jge orig
            code.AddRange([0x44, 0x8B, 0x81, 0xE8, 0x03, 0x00, 0x00, 0x44, 0x39, 0xC2, 0x7D]);
            int jgeOrig3 = code.Count; code.Add(0);
            // mov r9d, r8d; sub r9d, edx; cvtsi2ss xmm0, r9d
            code.AddRange([0x45, 0x89, 0xC1, 0x41, 0x29, 0xD1, 0xF3, 0x41, 0x0F, 0x2A, 0xC1]);
            // mulss xmm0, [rip + dataMultOff]
            code.AddRange([0xF3, 0x0F, 0x59, 0x05]);
            int multDispPos = code.Count;
            code.AddRange([0, 0, 0, 0]);
            // cvtss2si r9d, xmm0; test r9d, r9d; jnz apply
            code.AddRange([0xF3, 0x44, 0x0F, 0x2D, 0xC8, 0x45, 0x85, 0xC9, 0x75]);
            int jnzApply = code.Count; code.Add(0);
            // xorps xmm1, xmm1; comiss xmm0, xmm1; jbe apply; mov r9d, 1
            code.AddRange([0x0F, 0x57, 0xC9, 0x0F, 0x2F, 0xC1, 0x76]);
            int jbeApply = code.Count; code.Add(0);
            code.AddRange([0x41, 0xB9, 0x01, 0x00, 0x00, 0x00]);

            int applyPos = code.Count;
            // sub r8d, r9d; test r8d, r8d; jns store_hp; xor r8d, r8d
            code.AddRange([0x45, 0x29, 0xC8, 0x45, 0x85, 0xC0, 0x79]);
            int jnsStore = code.Count; code.Add(0);
            code.AddRange([0x45, 0x31, 0xC0]);

            int storePos = code.Count;
            // mov edx, r8d
            code.AddRange([0x44, 0x89, 0xC2]);

            int origPos = code.Count;
            code.AddRange(_origDamageMultHook); // 9 bytes
            // jmp hookAddr + 9
            code.Add(0xE9);
            int jmpBack = (int)((_addresses.DamageMultHook + 9) - (_damageMultCave + code.Count + 4));
            code.AddRange(BitConverter.GetBytes(jmpBack));

            var arr = code.ToArray();
            int wcmDisp = dataWcmOff - (wcmDispPos + 4);
            Buffer.BlockCopy(BitConverter.GetBytes(wcmDisp), 0, arr, wcmDispPos, 4);
            int multDisp = dataMultOff - (multDispPos + 4);
            Buffer.BlockCopy(BitConverter.GetBytes(multDisp), 0, arr, multDispPos, 4);
            arr[jzOrig1] = (byte)(origPos - (jzOrig1 + 1));
            arr[jeOrig2] = (byte)(origPos - (jeOrig2 + 1));
            arr[jgeOrig3] = (byte)(origPos - (jgeOrig3 + 1));
            arr[jnzApply] = (byte)(applyPos - (jnzApply + 1));
            arr[jbeApply] = (byte)(applyPos - (jbeApply + 1));
            arr[jnsStore] = (byte)(storePos - (jnsStore + 1));

            _memory.WriteBytes(_damageMultCave, arr);
            _memory.Write(_damageMultCave + dataWcmOff, _addresses.WorldChrMan);
        }

        _memory.Write(_damageMultCave + dataMultOff, mult);

        var jmp = new byte[9];
        jmp[0] = 0xE9;
        int rel = (int)(_damageMultCave - (_addresses.DamageMultHook + 5));
        Buffer.BlockCopy(BitConverter.GetBytes(rel), 0, jmp, 1, 4);
        jmp[5] = jmp[6] = jmp[7] = jmp[8] = 0x90;
        _memory.WriteBytes(_addresses.DamageMultHook, jmp, protect: true);
    }

    public void ToggleInvisible(bool enable)
    {
        if (!_memory.IsAttached || (_addresses.ChrDbgFlags == 0 && _addresses.Ds2SilentPatch == 0)) return;
        ApplyInvisibleMemory(enable);
        IsInvisibleEnabled = enable;
        AppConfig.Current.GetGame(_profile.Id).SavedInvisible = enable;
        AppConfig.Current.Save();
        StateChanged?.Invoke();
    }

    public void ToggleWarpAnywhere(bool enable)
    {
        if (!_memory.IsAttached || !SupportsWarpAnywhere) return;
        ApplyWarpAnywhereMemory(enable);
        IsWarpAnywhereEnabled = enable;
        AppConfig.Current.GetGame(_profile.Id).SavedWarpAnywhere = enable;
        AppConfig.Current.Save();
        StateChanged?.Invoke();
    }

    private static readonly int[] DsrWarpBonfireFlags =
    [
        710, // Lordvessel warp menu unlock
        200, 201, 202, 203, 204, 205, 206, 207, 208, 209,
        210, 211, 212, 213, 214, 215, 216, 217, 218, 219, 220
    ];

    private static readonly Dictionary<int, int> DsrEventFlagGroups = new()
    {
        [0] = 0x0,
        [1] = 0x500,
        [5] = 0x5F00,
        [6] = 0xB900,
        [7] = 0x11300
    };

    private static readonly Dictionary<int, int> DsrEventFlagAreas = new()
    {
        [000] = 0x0, [100] = 0x1, [101] = 0x2, [102] = 0x3,
        [110] = 0x4, [120] = 0x5, [121] = 0x6, [130] = 0x7,
        [131] = 0x8, [132] = 0x9, [140] = 0xA, [141] = 0xB,
        [150] = 0xC, [151] = 0xD, [160] = 0xE, [170] = 0xF,
        [180] = 0x10, [181] = 0x11
    };

    private bool TryGetDsrEventFlagAddress(int flagId, out nint addr, out uint mask)
    {
        addr = 0;
        mask = 0;
        if (_addresses.EventFlags == 0 || flagId < 0) return false;
        nint efPtr = _memory.Read<nint>(_addresses.EventFlags);
        if (efPtr == 0) return false;
        nint efBuf = _memory.Read<nint>(efPtr);
        if (efBuf == 0) return false;

        int group = flagId / 10000000;
        int area = (flagId / 10000) % 1000;
        int section = (flagId / 1000) % 10;
        int number = flagId % 1000;

        if (!DsrEventFlagGroups.TryGetValue(group, out int groupOff)) return false;
        if (!DsrEventFlagAreas.TryGetValue(area, out int areaOff)) return false;

        int byteOff = groupOff + areaOff * 0x500 + section * 0x80 + (number / 32) * 4;
        addr = efBuf + byteOff;
        mask = 1u << (31 - (number % 32));
        return true;
    }

    public bool ReadDsrEventFlag(int flagId)
    {
        if (!TryGetDsrEventFlagAddress(flagId, out nint addr, out uint mask)) return false;
        return (_memory.Read<uint>(addr) & mask) != 0;
    }

    public void WriteDsrEventFlag(int flagId, bool state)
    {
        if (!TryGetDsrEventFlagAddress(flagId, out nint addr, out uint mask)) return;
        uint cur = _memory.Read<uint>(addr);
        uint next = state ? (cur | mask) : (cur & ~mask);
        if (next != cur) _memory.Write(addr, next);
    }

    private byte[]? _savedDs2BonfireLevels;

    private void ApplyDs2UnlockBonfiresMemory(bool enable)
    {
        if (_addresses.WorldChrMan == 0) return;
        nint bfMgr = _memory.FollowPointers(_addresses.WorldChrMan, [0x70, 0x58], true);
        if (bfMgr < 0x10000) return;
        nint arr = _memory.Read<nint>(bfMgr + 0x20);
        int count = (int)_memory.Read<long>(bfMgr + 0x28);
        if (arr < 0x10000 || count <= 0 || count > 200) return;

        if (enable)
        {
            if (_savedDs2BonfireLevels == null || _savedDs2BonfireLevels.Length != count)
            {
                _savedDs2BonfireLevels = new byte[count];
                for (int i = 0; i < count; i++)
                    _savedDs2BonfireLevels[i] = _memory.Read<byte>(arr + i * 24 + 2);
            }
            for (int i = 0; i < count; i++)
            {
                if (_savedDs2BonfireLevels[i] == 0)
                    _memory.Write<byte>(arr + i * 24 + 2, 1);
            }
        }
        else if (_savedDs2BonfireLevels != null)
        {
            int n = Math.Min(count, _savedDs2BonfireLevels.Length);
            for (int i = 0; i < n; i++)
                _memory.Write<byte>(arr + i * 24 + 2, _savedDs2BonfireLevels[i]);
            _savedDs2BonfireLevels = null;
        }
    }

    private nint GetDs2BossCountersBase()
    {
        if (_addresses.WorldChrMan == 0) return 0;
        return _memory.FollowPointers(_addresses.WorldChrMan, [0x70, 0x28, 0x20, 0x08], true);
    }

    private void ClearDs2GeneratorKillCounts()
    {
        if (_addresses.WorldChrMan == 0) return;
        nint genMgr = _memory.FollowPointers(_addresses.WorldChrMan, [0x40, 0x10], true);
        if (genMgr < 0x10000) return;

        // 42 per-map generator tables at genMgr + 0x08 + i * 0xB10 (plus special table at +0x1D0A8):
        // +0x04 = ushort count (<= 256), +0x210 = byte killCounts[count]
        byte[] zeros = new byte[256];
        for (int i = 0; i <= 0x29; i++)
        {
            nint entry = genMgr + 0x08 + i * 0xB10;
            ushort count = _memory.Read<ushort>(entry + 0x04);
            if (count > 0 && count <= 256)
                _memory.WriteBytes(entry + 0x210, count == 256 ? zeros : new byte[count]);
        }
        nint special = genMgr + 0x1D0A8;
        ushort specialCount = _memory.Read<ushort>(special + 0x04);
        if (specialCount > 0 && specialCount <= 256)
            _memory.WriteBytes(special + 0x210, specialCount == 256 ? zeros : new byte[specialCount]);
    }

    private void CallDs2SetEventFlags(IReadOnlyList<int> flagIds, bool state)
    {
        if (flagIds.Count == 0 || _addresses.WorldChrMan == 0 || _addresses.SetEvent == 0) return;
        nint efMgr = _memory.FollowPointers(_addresses.WorldChrMan, [0x70, 0x20], true);
        if (efMgr < 0x10000) return;

        var code = new List<byte>(32 + flagIds.Count * 28);
        // push rbx; push rsi; sub rsp, 0x28
        code.AddRange([0x53, 0x56, 0x48, 0x83, 0xEC, 0x28]);
        // mov rbx, efMgr; mov rsi, SetEvent
        code.AddRange([0x48, 0xBB]); code.AddRange(BitConverter.GetBytes((long)efMgr));
        code.AddRange([0x48, 0xBE]); code.AddRange(BitConverter.GetBytes((long)_addresses.SetEvent));
        foreach (int fid in flagIds)
        {
            // mov rcx, rbx; mov edx, fid; mov r8d, state; call rsi
            code.AddRange([0x48, 0x89, 0xD9, 0xBA]); code.AddRange(BitConverter.GetBytes(fid));
            code.AddRange([0x41, 0xB8, state ? (byte)1 : (byte)0, 0x00, 0x00, 0x00, 0xFF, 0xD6]);
        }
        // add rsp, 0x28; pop rsi; pop rbx; ret
        code.AddRange([0x48, 0x83, 0xC4, 0x28, 0x5E, 0x5B, 0xC3]);
        _memory.AllocateAndExecute(code.ToArray());
    }

    public void ToggleUnlockBonfires(bool enable)
    {
        if (!_memory.IsAttached || !SupportsUnlockBonfires) return;
        if (enable && !IsGameLoaded) return;
        ApplyUnlockBonfiresMemory(enable);
        IsUnlockBonfiresEnabled = enable;
        if (_profile.Id == GameProfile.EldenRing.Id)
        {
            AppConfig.Current.GetGame(_profile.Id).SavedUnlockBonfires = enable;
            AppConfig.Current.Save();
        }
        StateChanged?.Invoke();
    }

    private static readonly int[] SekiroIdolFlags =
    [
        11100000, 11100006, 11100001, 11100002, 11100003, 11100004, 11100005, 11100007,
        11000000, 11000001, 11000002, 11000003, 11000005, 11000004,
        11110000, 11110001, 11110007, 11110002, 11110003, 11110006, 11110004, 11110005,
        11120001, 11120000, 11300000, 11300001,
        12000000, 12000001, 12000002, 12000003, 12000004, 12000005, 12000006,
        11700007, 11700000, 11700001, 11700002, 11700008, 11700003,
        11700005, 11700004, 11700006, 11500000, 11500001, 11500002, 11500003,
        12500000, 12500001, 12500006, 12500002, 12500003, 12500004, 12500007, 12500008, 12500005
    ];

    private static readonly int[] Ds3BonfireFlags =
    [
        13000000, // Enable warp to High Wall of Lothric
        14000000, 14000001, 14000002, 14000003, 14000004,
        13000009, 13000005, 13000002, 13000004, 13000001,
        13100004, 13100000, 13100002, 13100003, 13100001,
        13300006, 13300000, 13300007, 13300002, 13300003, 13300004, 13300008, 13300005, 13300001,
        13500003, 13500000, 13500002, 13500001,
        13800006, 13800000, 13800001, 13800002, 13800003, 13800004,
        13700007, 13700004, 13700000, 13700005, 13700001, 13700006, 13700003, 13700008, 13700002,
        13900000, 13900002, 13900001,
        13010000, 13010002, 13010001,
        13410001, 13410000,
        13200000, 13200003, 13200002, 13200001,
        14100000, 14100001,
        14500001, 14500002, 14500003, 14500004, 14500005, 14500000, 14500007, 14500006,
        15000001, 15000002, 15000003, 15000000,
        15100002, 15100003, 15100004, 15100005, 15100000, 15100001,
        15110001, 15110000
    ];

    private bool TryGetSprjEventFlagAddress(uint flagId, bool isDs3, out nint addr, out uint mask)
    {
        addr = 0;
        mask = 0;
        if (_addresses.EventFlags == 0 || _addresses.FieldArea == 0) return false;
        nint efMan = _memory.Read<nint>(_addresses.EventFlags);
        if (efMan < 0x10000) return false;

        int div10m = (int)(flagId / 10000000) % 10;
        int area = (int)(flagId / 100000) % 100;
        int div10k = (int)(flagId / 10000) % 10;
        int div1k = (int)(flagId / 1000) % 10;

        int category = -1;
        if (area >= 90 || area + div10k == 0)
        {
            category = 0;
        }
        else
        {
            nint fa = _memory.Read<nint>(_addresses.FieldArea);
            if (fa < 0x10000) return false;
            nint worldInfoOwner = _memory.Read<nint>(fa + (isDs3 ? 0x10 : 0x18));
            if (worldInfoOwner < 0x10000) return false;
            int size = _memory.Read<int>(worldInfoOwner + 0x8);
            nint vector = _memory.Read<nint>(worldInfoOwner + 0x10);
            if (vector < 0x10000 || size <= 0 || size > 64) return false;

            int blockStride = isDs3 ? 0x70 : 0xB0;
            for (int i = 0; i < size; i++)
            {
                if (_memory.Read<byte>(vector + i * 0x38 + 0xB) == area)
                {
                    int count = _memory.Read<byte>(vector + i * 0x38 + 0x20);
                    nint blockVec = _memory.Read<nint>(vector + i * 0x38 + 0x28);
                    if (blockVec >= 0x10000 && count > 0)
                    {
                        for (int idx = 0; idx < count; idx++)
                        {
                            int flag = _memory.Read<int>(blockVec + idx * blockStride + 0x8);
                            if (((flag >> 16) & 0xFF) == div10k && (flag >> 24) == area)
                            {
                                category = _memory.Read<int>(blockVec + idx * blockStride + 0x20) + 1;
                                break;
                            }
                        }
                    }
                    break;
                }
            }
        }
        if (category < 0) return false;

        nint baseArr = _memory.FollowFromPointer(efMan, [0x218, div10m * 0x18], true);
        if (baseArr < 0x10000) return false;
        nint flagPtr = _memory.Read<nint>(baseArr + (div1k << 4) + category * 0xA8);
        if (flagPtr < 0x10000) return false;

        int rem = (int)(flagId % 1000);
        addr = flagPtr + ((rem >> 5) * 4);
        mask = 1u << (31 - (rem & 31));
        return true;
    }

    private bool ReadSprjEventFlag(uint flagId, bool isDs3)
    {
        if (!TryGetSprjEventFlagAddress(flagId, isDs3, out nint addr, out uint mask)) return false;
        return (_memory.Read<uint>(addr) & mask) != 0;
    }

    private void WriteSprjEventFlag(uint flagId, bool isDs3, bool state)
    {
        if (!TryGetSprjEventFlagAddress(flagId, isDs3, out nint addr, out uint mask)) return;
        uint cur = _memory.Read<uint>(addr);
        uint next = state ? (cur | mask) : (cur & ~mask);
        if (next != cur) _memory.Write(addr, next);
    }

    private static readonly int[] BbLampFlags =
    [
        12117810,                               // Abandoned Old Workshop
        12207810, 12207830,                     // Hemwick Charnel Lane, Witch's Abode
        12307810, 12307830, 12307850,           // Old Yharnam, Church of the Good Chalice, Graveyard of the Darkbeast
        12407810, 12407830,                     // Cathedral Ward, Grand Cathedral
        12417810, 12417830, 12417850, 12417870, // 1st Floor Sickroom, Central Yharnam, Great Bridge, Tomb of Oedon
        12427810, 12427830, 12427850,           // Upper Cathedral Ward, Lumenflower Gardens, Altar of Despair
        12507810, 12507830, 12507850,           // Forsaken Castle Cainhurst, Logarius' Seat, Vileblood Queen's Chamber
        12607810, 12607830, 12607850, 12607870, // Nightmare of Mensis, Mergo's Loft Base/Middle, Wet Nurse's Lunarium
        12707810, 12707830,                     // Forbidden Woods, Forbidden Grave
        12807810, 12807830, 12807850, 12807870, // Yahar'gul Unseen Village, Chapel, Advent Plaza, Hypogean Gaol
        13207810, 13207830, 13207850, 13207870, // Lecture Building 1F, Byrgenwerth, Lecture Building 2F, Moonside Lake
        13307810, 13307830,                     // Nightmare Frontier, Amygdala's Chamber
        13407810, 13407830, 13407850, 13407870, // Hunter's Nightmare, Nightmare Church, Underground Corpse Pile, Grand Cathedral (DLC)
        13507810, 13507830, 13507850,           // Research Hall, Lumenwood Garden, Astral Clocktower (DLC)
        13607810, 13607830, 13607850            // Fishing Hamlet, Lighthouse Hut, Coast (DLC)
    ];

    private void ApplyUnlockBonfiresMemory(bool enable)
    {
        if (_profile.Id == GameProfile.Bloodborne.Id)
        {
            if (_addresses.VirtualMemFlag == 0) return;
            if (enable)
            {
                if (_savedDsrBonfireFlags == null)
                {
                    _savedDsrBonfireFlags = new Dictionary<int, bool>(BbLampFlags.Length);
                    foreach (int flag in BbLampFlags)
                        _savedDsrBonfireFlags[flag] = ReadErEventFlag(flag);
                }
                foreach (int flag in BbLampFlags)
                    WriteErEventFlag(flag, true);
            }
            else if (_savedDsrBonfireFlags != null)
            {
                foreach (var kv in _savedDsrBonfireFlags)
                    if (!kv.Value) WriteErEventFlag(kv.Key, false);
                _savedDsrBonfireFlags = null;
            }
            return;
        }
        if (_profile.Id == GameProfile.EldenRing.Id)
        {
            if (_addresses.MapDebugFlags != 0)
            {
                _memory.Write(_addresses.MapDebugFlags + 0x1, (byte)0); // clear stray debug border flag if previously set
                _memory.Write(_addresses.MapDebugFlags, enable ? (byte)1 : (byte)0); // MapDebugFlags.ShowAllGraces
            }
            return;
        }
        if (_profile.Id == GameProfile.Sekiro.Id || _profile.Id == GameProfile.DarkSouls3.Id)
        {
            if (_addresses.EventFlags == 0) return;
            bool isDs3 = _profile.Id == GameProfile.DarkSouls3.Id;
            int[] flags = isDs3 ? Ds3BonfireFlags : SekiroIdolFlags;
            if (enable)
            {
                if (_savedDsrBonfireFlags == null)
                {
                    _savedDsrBonfireFlags = new Dictionary<int, bool>(flags.Length);
                    foreach (int flag in flags)
                        _savedDsrBonfireFlags[flag] = ReadSprjEventFlag((uint)flag, isDs3);
                }
                foreach (int flag in flags)
                    WriteSprjEventFlag((uint)flag, isDs3, true);
            }
            else if (_savedDsrBonfireFlags != null)
            {
                foreach (var kv in _savedDsrBonfireFlags)
                    if (!kv.Value) WriteSprjEventFlag((uint)kv.Key, isDs3, false);
                _savedDsrBonfireFlags = null;
            }
            return;
        }
        if (_profile.Id == GameProfile.DarkSouls2Sotfs.Id)
        {
            ApplyDs2UnlockBonfiresMemory(enable);
            return;
        }
        if (_addresses.EventFlags == 0) return;
        if (enable)
        {
            if (_savedDsrBonfireFlags == null)
            {
                _savedDsrBonfireFlags = new Dictionary<int, bool>(DsrWarpBonfireFlags.Length);
                foreach (int flag in DsrWarpBonfireFlags)
                    _savedDsrBonfireFlags[flag] = ReadDsrEventFlag(flag);
            }
            foreach (int flag in DsrWarpBonfireFlags)
                WriteDsrEventFlag(flag, true);
        }
        else if (_savedDsrBonfireFlags != null)
        {
            foreach (var kv in _savedDsrBonfireFlags)
                if (!kv.Value) WriteDsrEventFlag(kv.Key, false);
            _savedDsrBonfireFlags = null;
        }
    }

    private bool TryGetErEventFlagAddress(long flagId, out nint byteAddr, out byte bitMask)
    {
        byteAddr = 0;
        bitMask = 0;
        if (_addresses.VirtualMemFlag == 0 || flagId < 0) return false;
        nint fm = _memory.Read<nint>(_addresses.VirtualMemFlag);
        if (fm < 0x10000) return false;
        uint fpb = _memory.Read<uint>(fm + 0x1C);
        if (fpb == 0) return false;

        uint blockId = (uint)((ulong)flagId / fpb);
        nint tree = _memory.Read<nint>(fm + 0x38);
        if (tree < 0x10000) return false;
        nint node = _memory.Read<nint>(tree + 0x8);
        nint match = 0;
        int guard = 0;
        while (node >= 0x10000 && _memory.Read<byte>(node + 0x19) == 0 && guard++ < 64)
        {
            if (_memory.Read<uint>(node + 0x20) < blockId)
                node = _memory.Read<nint>(node + 0x10);
            else
            {
                match = node;
                node = _memory.Read<nint>(node + 0x0);
            }
        }
        if (match < 0x10000 || _memory.Read<uint>(match + 0x20) != blockId) return false;

        int locType = _memory.Read<int>(match + 0x28);
        nint block = 0;
        if (locType == 1)
        {
            int idxVal = _memory.Read<int>(match + 0x30);
            if (idxVal >= 0)
                block = _memory.Read<nint>(fm + 0x28) + (nint)idxVal * _memory.Read<int>(fm + 0x20);
        }
        else if (locType == 2)
        {
            block = _memory.Read<nint>(match + 0x30);
        }
        if (block < 0x10000) return false;

        int idx = (int)((ulong)flagId % fpb);
        byteAddr = block + (idx >> 3);
        bitMask = (byte)(1 << (7 - (idx & 7)));
        return true;
    }

    private bool ReadErEventFlag(long flagId)
    {
        if (!TryGetErEventFlagAddress(flagId, out nint addr, out byte mask)) return false;
        return (_memory.Read<byte>(addr) & mask) != 0;
    }

    private void WriteErEventFlag(long flagId, bool state)
    {
        if (TryGetErEventFlagAddress(flagId, out nint addr, out byte mask))
        {
            byte cur = _memory.Read<byte>(addr);
            byte next = state ? (byte)(cur | mask) : (byte)(cur & ~mask);
            if (next != cur) _memory.Write(addr, next);
            return;
        }
        if (state && _addresses.SetEvent != 0)
            SetEvent(flagId, true);
    }

    public IReadOnlyList<BossEntry> GetAvailableBosses() =>
        SupportsBossRespawn ? BossCatalog.GetBosses(_profile.Id) : [];

    public bool? IsBossDefeated(BossEntry boss)
    {
        if (!IsGameLoaded || !SupportsBossRespawn) return null;
        if (_profile.Id == GameProfile.DarkSoulsRemastered.Id)
            return ReadDsrEventFlag((int)boss.PrimaryFlag);
        if (_profile.Id == GameProfile.DarkSouls2Sotfs.Id)
        {
            nint bc = GetDs2BossCountersBase();
            return bc >= 0x10000 ? _memory.Read<int>(bc + (nint)boss.PrimaryFlag) > 0 : null;
        }
        if (_profile.Id == GameProfile.EldenRing.Id || _profile.Id == GameProfile.Bloodborne.Id)
            return ReadErEventFlag(boss.PrimaryFlag);
        if (_profile.Id == GameProfile.Sekiro.Id || _profile.Id == GameProfile.DarkSouls3.Id)
            return ReadSprjEventFlag((uint)boss.PrimaryFlag, _profile.Id == GameProfile.DarkSouls3.Id);
        return null;
    }

    private bool ApplyBossRespawnInternal(BossEntry boss)
    {
        if (_profile.Id == GameProfile.DarkSoulsRemastered.Id)
        {
            WriteDsrEventFlag((int)boss.PrimaryFlag, false);
            foreach (long flag in boss.ExtraClearFlags)
            {
                int fid = (int)flag;
                WriteDsrEventFlag(fid, false);
                if (_savedDsrBonfireFlags != null && _savedDsrBonfireFlags.ContainsKey(fid))
                    _savedDsrBonfireFlags[fid] = false;
            }
            foreach (long flag in boss.ExtraSetFlags)
                WriteDsrEventFlag((int)flag, true);
            return true;
        }
        if (_profile.Id == GameProfile.DarkSouls2Sotfs.Id)
        {
            nint bc = GetDs2BossCountersBase();
            if (bc < 0x10000) return false;
            _memory.Write<int>(bc + (nint)boss.PrimaryFlag, 0);
            if (boss.ExtraClearFlags.Length > 0)
                CallDs2SetEventFlags(boss.ExtraClearFlags.Select(f => (int)f).ToArray(), false);
            ClearDs2GeneratorKillCounts();
            return true;
        }
        if (_profile.Id == GameProfile.EldenRing.Id || _profile.Id == GameProfile.Bloodborne.Id)
        {
            WriteErEventFlag(boss.PrimaryFlag, false);
            foreach (long flag in boss.ExtraClearFlags)
            {
                WriteErEventFlag(flag, false);
                if (_savedDsrBonfireFlags != null && flag <= int.MaxValue && _savedDsrBonfireFlags.ContainsKey((int)flag))
                    _savedDsrBonfireFlags[(int)flag] = false;
            }
            foreach (long flag in boss.ExtraSetFlags)
                WriteErEventFlag(flag, true);
            return true;
        }
        if (_profile.Id == GameProfile.Sekiro.Id || _profile.Id == GameProfile.DarkSouls3.Id)
        {
            bool isDs3 = _profile.Id == GameProfile.DarkSouls3.Id;
            WriteSprjEventFlag((uint)boss.PrimaryFlag, isDs3, false);
            foreach (long flag in boss.ExtraClearFlags)
            {
                int fid = (int)flag;
                WriteSprjEventFlag((uint)fid, isDs3, false);
                if (_savedDsrBonfireFlags != null && _savedDsrBonfireFlags.ContainsKey(fid))
                    _savedDsrBonfireFlags[fid] = false;
            }
            foreach (long flag in boss.ExtraSetFlags)
                WriteSprjEventFlag((uint)flag, isDs3, true);
            return true;
        }
        return false;
    }

    public bool RespawnBoss(BossEntry boss)
    {
        if (!IsGameLoaded || !SupportsBossRespawn) return false;
        if (!ApplyBossRespawnInternal(boss)) return false;
        StateChanged?.Invoke();
        return true;
    }

    public int RespawnAllBosses()
    {
        if (!IsGameLoaded || !SupportsBossRespawn) return 0;
        var list = GetAvailableBosses();
        if (_profile.Id == GameProfile.DarkSouls2Sotfs.Id)
        {
            nint bc = GetDs2BossCountersBase();
            if (bc < 0x10000) return 0;
            var allFlags = new List<int>(list.Count);
            foreach (var boss in list)
            {
                _memory.Write<int>(bc + (nint)boss.PrimaryFlag, 0);
                foreach (long f in boss.ExtraClearFlags) allFlags.Add((int)f);
            }
            CallDs2SetEventFlags(allFlags, false);
            ClearDs2GeneratorKillCounts();
            if (list.Count > 0) StateChanged?.Invoke();
            return list.Count;
        }
        int count = 0;
        foreach (var boss in list)
            if (ApplyBossRespawnInternal(boss)) count++;
        if (count > 0) StateChanged?.Invoke();
        return count;
    }

    private void StartFastNoLogoPatcher(nint addr, byte[] expected, byte[] patch)
    {
        if (addr == 0 || expected.Length == 0 || patch.Length == 0) return;
        _ = Task.Run(async () =>
        {
            long deadline = Stopwatch.GetTimestamp() + Stopwatch.Frequency * 8;
            while (Stopwatch.GetTimestamp() < deadline && _memory.IsAttached)
            {
                var cur = _memory.ReadBytes(addr, expected.Length);
                if (cur.SequenceEqual(expected))
                {
                    _memory.WriteBytes(addr, patch, protect: true);
                    if (_profile.IsDirectFollowCamFreeCam)
                        _memory.WriteBytes(addr + 0x18, [0x00, 0x00, 0x00, 0x00], protect: true);
                    return;
                }
                if (cur.Length >= patch.Length && cur.Take(patch.Length).SequenceEqual(patch))
                    return;
                await Task.Delay(10);
            }
        });
    }

    public void ApplyNoLogo(bool enable)
    {
        if (!_memory.IsAttached || _addresses.NoLogo == 0) return;
        if (enable)
        {
            _memory.WriteBytes(_addresses.NoLogo, _profile.NoLogoPatchBytes, protect: true);
            if (_profile.IsDirectFollowCamFreeCam)
                _memory.WriteBytes(_addresses.NoLogo + 0x18, [0x00, 0x00, 0x00, 0x00], protect: true);
        }
        else
        {
            if (_origNoLogo != null) _memory.WriteBytes(_addresses.NoLogo, _origNoLogo, protect: true);
            if (_profile.IsDirectFollowCamFreeCam && _origNoLogoFade != null)
                _memory.WriteBytes(_addresses.NoLogo + 0x18, _origNoLogoFade, protect: true);
        }
    }

    private void ApplyGameSpeedMemory(bool enable)
    {
        if (_profile.IsBbPortEngine)
        {
            UpdateBbSpeedHook();
            return;
        }
        if (_addresses.WorldStepLoad != 0)
        {
            UpdateDsrWorldStep();
            return;
        }
        if (_addresses.Ds2SpeedHook != 0)
        {
            UpdateDs2SpeedHook();
            return;
        }
        if (_addresses.DirectGameSpeed != 0)
        {
            UpdateDirectGameSpeed();
            return;
        }
        if (_addresses.CSFlipperImp == 0) return;
        var flipper = _memory.Read<nint>(_addresses.CSFlipperImp);
        if (flipper == 0) return;
        float target = enable ? Compat.Clamp(AppConfig.Current.GetGame(_profile.Id).GameSpeedValue, 0.05f, 20f) : 1.0f;
        _memory.Write(flipper + _profile.GameSpeedOffset, target);
    }

    private void UpdateDs2SpeedHook()
    {
        if (!_memory.IsAttached || _addresses.Ds2SpeedHook == 0 || _origDs2SpeedHook == null) return;

        nint updateEntry = _addresses.Ds2SpeedHook - 0x25;
        var entryBytes = _memory.ReadBytes(updateEntry, 4);
        bool validEntry = entryBytes.Length == 4 && entryBytes[1] == 0x53 && entryBytes[2] == 0x55 && entryBytes[3] == 0x56;

        bool useUpdateHalt = IsFreezeWorldEnabled;
        bool needSpeedHook = IsGameSpeedEnabled && !useUpdateHalt;

        if (useUpdateHalt)
        {
            // Snapshot live WorldCam and transition CamMode -> 0 for ~2 frames BEFORE halting GameManagerImp::Update
            // so vanilla DS2 settles into the exact same CamMode=0 state as Free Cam + Freeze World.
            if (!IsFreeCamEnabled && _addresses.FieldArea != 0)
            {
                nint worldCam = _memory.FollowPointers(_addresses.FieldArea, [0x1158], true);
                nint camMan = _memory.FollowPointers(_addresses.FieldArea, [_profile.GameRendOffset], true);
                if (worldCam >= 0x10000)
                {
                    var snap = _memory.ReadBytes(worldCam, 80);
                    if (snap.Length == 80)
                    {
                        var m64 = new byte[64];
                        Buffer.BlockCopy(snap, 0, m64, 0, 64);
                        _ds2FrozenCamMat = snap;
                        _ds2FrozenCamMat64 = m64;
                        _ds2PlayerCamMat = snap;
                        _ds2PlayerCamMat64 = m64;
                        if (camMan >= 0x10000)
                        {
                            nint op0 = _memory.Read<nint>(camMan + 0x18);
                            nint op2 = _memory.Read<nint>(camMan + 0x28);
                            if (op0 >= 0x10000) _memory.WriteBytes(op0 + _profile.DebugCamMatrixOffset, m64);
                            if (op2 >= 0x10000) _memory.WriteBytes(op2 + _profile.DebugCamMatrixOffset, m64);
                        }
                    }
                }
                var camMode = _memory.FollowPointers(_addresses.FieldArea, [_profile.GameRendOffset, _profile.CamModeOffset], false);
                if (camMode != 0)
                    _memory.Write(camMode, _profile.FreeCamEnableMode);
            }

            if (validEntry && entryBytes[0] == 0x40)
                _memory.WriteBytes(updateEntry, [0xC3], protect: true);
        }
        else
        {
            if (validEntry && entryBytes[0] == 0xC3)
                _memory.WriteBytes(updateEntry, [0x40], protect: true);

            _ds2FrozenCamMat = null;
            _ds2FrozenCamMat64 = null;
            if (!IsFreeCamEnabled)
            {
                _ds2PlayerCamMat = null;
                _ds2PlayerCamMat64 = null;
            }

            if (!IsFreeCamEnabled && _addresses.FieldArea != 0)
            {
                var camMode = _memory.FollowPointers(_addresses.FieldArea, [_profile.GameRendOffset, _profile.CamModeOffset], false);
                if (camMode != 0)
                    _memory.Write(camMode, _profile.FreeCamDisableMode);
            }
        }

        if (needSpeedHook)
        {
            bool newlyAllocated = false;
            if (_ds2SpeedCave == 0)
            {
                _ds2SpeedCave = _memory.AllocateNear(_addresses.Ds2SpeedHook, 64);
                if (_ds2SpeedCave == 0) return;
                newlyAllocated = true;
            }
            float speed = Compat.Clamp(AppConfig.Current.GetGame(_profile.Id).GameSpeedValue, 0.05f, 20f);
            nint speedAddr = _ds2SpeedCave + 0x30;
            _memory.Write(speedAddr, speed);

            if (newlyAllocated)
            {
                // ReduceSpeed64: movss xmm0,[rdx]; mulss xmm0,[speed]; movss [rdx],xmm0; movss xmm6,[rdx]; xor ebx,ebx; jmp ret
                byte[] code =
                [
                    0xF3, 0x0F, 0x10, 0x02,
                    0xF3, 0x0F, 0x59, 0x05, 0, 0, 0, 0,
                    0xF3, 0x0F, 0x11, 0x02,
                    0xF3, 0x0F, 0x10, 0x32,
                    0x31, 0xDB,
                    0xE9, 0, 0, 0, 0
                ];
                PatchRel32(code, _ds2SpeedCave, 4, 8, 8, speedAddr);
                PatchRel32(code, _ds2SpeedCave, 22, 5, 23, _addresses.Ds2SpeedHook + 6);
                _memory.WriteBytes(_ds2SpeedCave, code);

                byte[] jmp = [0xE9, 0, 0, 0, 0, 0x90];
                Buffer.BlockCopy(BitConverter.GetBytes((int)((long)_ds2SpeedCave - ((long)_addresses.Ds2SpeedHook + 5))), 0, jmp, 1, 4);
                _memory.WriteBytes(_addresses.Ds2SpeedHook, jmp, protect: true);
            }
        }
        else if (_ds2SpeedCave != 0)
        {
            _memory.WriteBytes(_addresses.Ds2SpeedHook, _origDs2SpeedHook, protect: true);
            Thread.Sleep(25);
            _memory.FreeMemory(_ds2SpeedCave);
            _ds2SpeedCave = 0;
        }
    }

    private void UpdateBbSpeedHook(bool forceCleanup = false)
    {
        if (!_memory.IsAttached || !_profile.IsBbPortEngine || _profile.BbSpeedHookRva == 0 || _origBbSpeedHook == null) return;
        nint hookAddr = _memory.BaseAddress + _profile.BbSpeedHookRva; // 0x2034CF0: vmovss [r12+0x264], xmm0 (10 bytes)
        nint wsHookAddr = _profile.BbWorldStepDtHookRva != 0 ? _memory.BaseAddress + _profile.BbWorldStepDtHookRva : 0; // 0x193AC1D: sub rsp, 0x1C8 (7 bytes)

        bool active = !forceCleanup && (IsFreezeWorldEnabled || IsGameSpeedEnabled);
        if (active)
        {
            bool newlyAllocated = false;
            if (_bbSpeedCave == 0)
            {
                _bbSpeedCave = _memory.AllocateNear(hookAddr, 64);
                if (_bbSpeedCave == 0) return;
                newlyAllocated = true;
            }
            float speed = IsFreezeWorldEnabled
                ? 0f
                : Compat.Clamp(AppConfig.Current.GetGame(_profile.Id).GameSpeedValue, 0.05f, 20f);
            nint speedAddr = _bbSpeedCave + 0x30;
            _memory.Write(speedAddr, speed);

            if (newlyAllocated)
            {
                // 1) SprjFlipper+0x264 hook: vmulss xmm0, xmm0, [rip+speedAddr] (8) + orig (10) + jmp (5)
                byte[] code = new byte[23];
                code[0] = 0xC5; code[1] = 0xFA; code[2] = 0x59; code[3] = 0x05;
                Buffer.BlockCopy(_origBbSpeedHook, 0, code, 8, 10);
                code[18] = 0xE9;
                PatchRel32(code, _bbSpeedCave, 0, 8, 4, speedAddr);
                PatchRel32(code, _bbSpeedCave, 18, 5, 19, hookAddr + 10);
                _memory.WriteBytes(_bbSpeedCave, code);

                byte[] jmp = [0xE9, 0, 0, 0, 0, 0x90, 0x90, 0x90, 0x90, 0x90];
                Buffer.BlockCopy(BitConverter.GetBytes((int)((long)_bbSpeedCave - ((long)hookAddr + 5))), 0, jmp, 1, 4);
                _memory.WriteBytes(hookAddr, jmp, protect: true);
            }

            // 2) SprjWorldStep dt hook (scales world/chr/anim/AI dt to 0.0f on Freeze World, or GameSpeed)
            if (wsHookAddr != 0 && _origBbWorldStepDtHook != null && _bbWorldStepDtCave == 0)
            {
                _bbWorldStepDtCave = _memory.AllocateNear(wsHookAddr, 64);
                if (_bbWorldStepDtCave != 0)
                {
                    // push rax; movabs rax, speedAddr; vmulss xmm0, xmm0, [rax]; pop rax; orig sub rsp,0x1C8 (7); jmp wsHookAddr+7
                    byte[] wsCode = new byte[29];
                    wsCode[0] = 0x50;                                         // push rax
                    wsCode[1] = 0x48; wsCode[2] = 0xB8;                       // movabs rax, speedAddr
                    Buffer.BlockCopy(BitConverter.GetBytes((long)speedAddr), 0, wsCode, 3, 8);
                    wsCode[11] = 0xC5; wsCode[12] = 0xFA; wsCode[13] = 0x59; wsCode[14] = 0x00; // vmulss xmm0, xmm0, [rax]
                    wsCode[15] = 0x58;                                        // pop rax
                    Buffer.BlockCopy(_origBbWorldStepDtHook, 0, wsCode, 16, 7);
                    wsCode[23] = 0xE9;
                    PatchRel32(wsCode, _bbWorldStepDtCave, 23, 5, 24, wsHookAddr + 7);
                    _memory.WriteBytes(_bbWorldStepDtCave, wsCode);

                    byte[] wsJmp = [0xE9, 0, 0, 0, 0, 0x90, 0x90];
                    Buffer.BlockCopy(BitConverter.GetBytes((int)((long)_bbWorldStepDtCave - ((long)wsHookAddr + 5))), 0, wsJmp, 1, 4);
                    _memory.WriteBytes(wsHookAddr, wsJmp, protect: true);
                }
            }
        }
        else if (_bbSpeedCave != 0)
        {
            if (forceCleanup)
            {
                if (_bbWorldStepDtCave != 0 && wsHookAddr != 0 && _origBbWorldStepDtHook != null)
                {
                    _memory.WriteBytes(wsHookAddr, _origBbWorldStepDtHook, protect: true);
                }
                _memory.WriteBytes(hookAddr, _origBbSpeedHook, protect: true);
                Thread.Sleep(25);
                if (_bbWorldStepDtCave != 0) { _memory.FreeMemory(_bbWorldStepDtCave); _bbWorldStepDtCave = 0; }
                _memory.FreeMemory(_bbSpeedCave);
                _bbSpeedCave = 0;
            }
            else
            {
                // Keep caves patched for the session and atomically restore 1.0f (race-free during FrameStep)
                _memory.Write(_bbSpeedCave + 0x30, 1.0f);
            }
        }
    }

    private void UpdateDsrWorldStep(bool forceCleanup = false)
    {
        if (!_memory.IsAttached || _addresses.WorldStepLoad == 0 || _origWorldStepDisp == null) return;

        bool active = !forceCleanup && (IsFreezeWorldEnabled || IsGameSpeedEnabled);
        if (active)
        {
            if (_dsrStepCave == 0)
            {
                _dsrStepCave = _memory.AllocateNear(_addresses.WorldStepLoad, 64);
                if (_dsrStepCave == 0) return;
                _memory.Write(_dsrStepCave, 1f / 60f);
                int rel = (int)((long)_dsrStepCave - ((long)_addresses.WorldStepLoad + 8));
                _memory.WriteBytes(_addresses.WorldStepLoad + 4, BitConverter.GetBytes(rel), protect: true);
            }
            float speed = IsFreezeWorldEnabled ? 0f : Compat.Clamp(AppConfig.Current.GetGame(_profile.Id).GameSpeedValue, 0.05f, 20f);
            _memory.Write(_dsrStepCave, speed / 60f);
        }
        else if (_dsrStepCave != 0)
        {
            if (forceCleanup)
            {
                _memory.WriteBytes(_addresses.WorldStepLoad + 4, _origWorldStepDisp, protect: true);
                Thread.Sleep(25);
                _memory.FreeMemory(_dsrStepCave);
                _dsrStepCave = 0;
            }
            else
            {
                // Keep cave patched for the session and atomically restore 1/60f (avoids repeated code re-patching races)
                _memory.Write(_dsrStepCave, 1f / 60f);
            }
        }
    }

    private void ApplyGodModeMemory(bool enable)
    {
        if (enable ? !IsGameLoaded : !_memory.IsAttached) return;
        if (_profile.IsDesPortEngine)
        {
            byte val = enable ? (byte)1 : (byte)0;
            if (_profile.DesPlayerNoDeadRva != 0) _memory.Write(_memory.BaseAddress + _profile.DesPlayerNoDeadRva, val);
            if (_profile.DesPlayerNoDamageRva != 0) _memory.Write(_memory.BaseAddress + _profile.DesPlayerNoDamageRva, val);
            return;
        }
        if (_profile.IsDs2Engine)
        {
            var playerIns = GetPlayerIns();
            if (playerIns != 0)
                _memory.Write(playerIns + _profile.ChrDataFlagsOffset, enable ? 1 : -99999); // MinHp
            ApplyDs2PlayerNoDamageHook(enable);
            return;
        }
        if (_profile.GodModeOnPlayerIns)
        {
            var playerIns = GetPlayerIns();
            if (playerIns != 0)
                _memory.SetBit(playerIns + _profile.ChrDataFlagsOffset,
                    _profile.ChrNoDeathBit | _profile.ChrNoDamageBit, enable);
            if (_addresses.ChrDbgFlags != 0)
                _memory.Write(_addresses.ChrDbgFlags, enable ? (byte)1 : (byte)0);
            return;
        }

        var chrDataFlagsPtr = _profile.ChrModulesInline
            ? _memory.FollowPointers(_addresses.WorldChrMan, [_profile.PlayerInsOffset, _profile.ChrDataModuleOffset, _profile.ChrDataFlagsOffset], false)
            : _memory.FollowPointers(_addresses.WorldChrMan, [_profile.PlayerInsOffset, _profile.ChrModulesOffset, _profile.ChrDataModuleOffset, _profile.ChrDataFlagsOffset], false);
        if (chrDataFlagsPtr != 0)
        {
            if (_profile.ChrNoDeathBit != 0) _memory.SetBit(chrDataFlagsPtr, _profile.ChrNoDeathBit, enable);
            if (_profile.ChrNoDamageBit != 0) _memory.SetBit(chrDataFlagsPtr, _profile.ChrNoDamageBit, enable);
        }

        if (_addresses.ChrDbgFlags != 0)
            _memory.Write(_addresses.ChrDbgFlags, enable ? (byte)1 : (byte)0);
    }

    private void ApplyNoHitMemory(bool enable)
    {
        if (enable ? !IsGameLoaded : !_memory.IsAttached) return;
        if (_profile.IsDesPortEngine)
        {
            if (_profile.DesPlayerNoHitRva != 0)
            {
                nint hookAddr = _memory.BaseAddress + _profile.DesPlayerNoHitRva; // 0x32CF20 (6 bytes: 55 48 89 E5 41 57)
                if (enable)
                {
                    nint cave = _memory.BaseAddress + 0x1E7B040;
                    nint wcmAddr = _addresses.WorldChrMan;
                    byte[] code =
                    [
                        0x48, 0x8B, 0x05, 0, 0, 0, 0,             // 0x00: mov rax, [rip+WorldChrMan]
                        0x48, 0x85, 0xC0,                         // 0x07: test rax, rax
                        0x74, 0x0C,                               // 0x0A: jz orig (0x18)
                        0x48, 0x3B, 0xB8, 0x58, 0x02, 0x00, 0x00, // 0x0C: cmp rdi, [rax+0x258] (PlayerIns)
                        0x75, 0x03,                               // 0x13: jne orig (0x18)
                        0x31, 0xC0,                               // 0x15: xor eax, eax
                        0xC3,                                     // 0x17: ret
                        0x55, 0x48, 0x89, 0xE5, 0x41, 0x57,       // 0x18: orig: push rbp; mov rbp,rsp; push r15
                        0xE9, 0, 0, 0, 0                          // 0x1E: jmp hookAddr + 6
                    ];
                    PatchRel32(code, cave, 0, 7, 3, wcmAddr);
                    PatchRel32(code, cave, 0x1E, 5, 0x1F, hookAddr + 6);
                    _memory.WriteBytes(cave, code, protect: true);

                    byte[] jmp = [0xE9, 0, 0, 0, 0, 0x90];
                    Buffer.BlockCopy(BitConverter.GetBytes((int)((long)cave - ((long)hookAddr + 5))), 0, jmp, 1, 4);
                    _memory.WriteBytes(hookAddr, jmp, protect: true);
                }
                else
                {
                    _memory.WriteBytes(hookAddr, [0x55, 0x48, 0x89, 0xE5, 0x41, 0x57], protect: true);
                }
            }
            return;
        }
        if (_profile.IsDs2Engine)
        {
            var playerIns = GetPlayerIns();
            if (playerIns != 0)
            {
                var chrFlagsPtr = _memory.Read<nint>(playerIns + _profile.ChrFlagsOffset);
                if (chrFlagsPtr != 0) _memory.SetBit(chrFlagsPtr, _profile.ChrNoHitBit, enable);
            }
            if (_addresses.Ds2NoHitPatch != 0)
                _memory.WriteBytes(_addresses.Ds2NoHitPatch,
                    enable ? [0x90, 0x90, 0x90] : (_origDs2NoHit ?? [0x83, 0x20, 0xFE]),
                    protect: true);
            return;
        }
        if (_profile.GodModeOnPlayerIns)
        {
            var playerIns = GetPlayerIns();
            if (playerIns != 0)
            {
                if (_profile.ChrNoHitBit != 0)
                    _memory.SetBit(playerIns + _profile.ChrDataFlagsOffset, _profile.ChrNoHitBit, enable);
                if (_profile.InfinitePoiseOffset != 0)
                    _memory.SetBit(playerIns + _profile.InfinitePoiseOffset, _profile.InfinitePoiseBit, enable);
                if (_profile.NeedsDsrDebugDrawHook)
                    ApplyDsrNoHitVtableHook(playerIns, enable);
            }
            else if (!enable && _dsrNoHitCave != 0)
            {
                ApplyDsrNoHitVtableHook(0, false);
            }
            return;
        }

        if (_profile.IsBbPortEngine)
        {
            var dataFlags = _memory.FollowPointers(_addresses.WorldChrMan, [_profile.PlayerInsOffset, _profile.ChrModulesOffset, _profile.ChrDataModuleOffset, _profile.ChrDataFlagsOffset], false);
            if (dataFlags != 0 && _profile.ChrNoHitBit != 0)
                _memory.SetBit(dataFlags, _profile.ChrNoHitBit, enable);
            return;
        }

        var flagsPtr = _memory.FollowPointers(_addresses.WorldChrMan, [_profile.PlayerInsOffset, _profile.ChrFlagsOffset], false);
        if (flagsPtr != 0 && _profile.ChrNoHitBit != 0)
            _memory.SetBit(flagsPtr, _profile.ChrNoHitBit, enable);

        if (_profile.ChrSuperArmorModuleOffset != 0 && _profile.InfinitePoiseBit != 0)
        {
            var saPtr = _memory.FollowPointers(_addresses.WorldChrMan, [_profile.PlayerInsOffset, _profile.ChrModulesOffset, _profile.ChrSuperArmorModuleOffset, _profile.InfinitePoiseOffset], false);
            if (saPtr != 0) _memory.SetBit(saPtr, _profile.InfinitePoiseBit, enable);
        }
    }

    private void ApplyDsrNoHitVtableHook(nint playerIns, bool enable)
    {
        if (!_memory.IsAttached) return;
        if (enable)
        {
            if (_dsrNoHitCave != 0 || playerIns == 0 || _addresses.WorldChrMan == 0) return;
            nint vt = _memory.Read<nint>(playerIns);
            if (vt < 0x10000) return;
            nint slot = vt + 0x468; // ChrIns::ApplyDamage (called by melee, bullets/magic, grabs, traps)
            nint origFn = _memory.Read<nint>(slot);
            if (origFn < 0x10000) return;

            nint cave = _memory.Allocate(64);
            if (cave == 0) return;

            // if (rcx == [[WorldChrMan]+0x68]) return; else jmp origFn
            byte[] code =
            [
                0x48, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0, // 0x00: movabs rax, WorldChrMan
                0x48, 0x8B, 0x00,                   // 0x0A: mov rax, [rax]
                0x48, 0x85, 0xC0,                   // 0x0D: test rax, rax
                0x74, 0x09,                         // 0x10: jz orig (0x1B)
                0x48, 0x3B, 0x48, 0x68,             // 0x12: cmp rcx, [rax+0x68] (PlayerIns)
                0x75, 0x03,                         // 0x16: jne orig (0x1B)
                0x31, 0xC0,                         // 0x18: xor eax, eax
                0xC3,                               // 0x1A: ret
                0x48, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0, // 0x1B: orig: movabs rax, origFn
                0xFF, 0xE0                          // 0x25: jmp rax
            ];
            Buffer.BlockCopy(BitConverter.GetBytes((long)_addresses.WorldChrMan), 0, code, 2, 8);
            Buffer.BlockCopy(BitConverter.GetBytes((long)origFn), 0, code, 0x1D, 8);
            _memory.WriteBytes(cave, code);
            _memory.WriteBytes(slot, BitConverter.GetBytes((long)cave), protect: true);

            _dsrNoHitVtSlot = slot;
            _dsrNoHitOrigFn = origFn;
            _dsrNoHitCave = cave;
        }
        else if (_dsrNoHitCave != 0)
        {
            if (_dsrNoHitVtSlot != 0 && _dsrNoHitOrigFn != 0)
                _memory.WriteBytes(_dsrNoHitVtSlot, BitConverter.GetBytes((long)_dsrNoHitOrigFn), protect: true);
            Thread.Sleep(25);
            _memory.FreeMemory(_dsrNoHitCave);
            _dsrNoHitVtSlot = 0;
            _dsrNoHitOrigFn = 0;
            _dsrNoHitCave = 0;
        }
    }

    private void ApplyDs2PlayerNoDamageHook(bool enable)
    {
        if (!_memory.IsAttached || _addresses.Ds2PlayerNoDamageHook == 0 || _origDs2PlayerNoDamage == null) return;
        if (enable)
        {
            if (_ds2NoDamageCave != 0) return;
            var cave = _memory.AllocateNear(_addresses.Ds2PlayerNoDamageHook, 64);
            if (cave == 0) return;

            byte[] code =
            [
                0x51,
                0x48, 0xB9, 0, 0, 0, 0, 0, 0, 0, 0,
                0x48, 0x8B, 0x09,
                0x48, 0x8B, 0x89, 0xD0, 0x00, 0x00, 0x00,
                0x48, 0x39, 0xD9,
                0x75, 0x06,
                0x8B, 0x81, 0x68, 0x01, 0x00, 0x00,
                0x59,
                0x89, 0x83, 0x68, 0x01, 0x00, 0x00,
                0xE9, 0, 0, 0, 0
            ];
            Buffer.BlockCopy(BitConverter.GetBytes((long)_addresses.WorldChrMan), 0, code, 3, 8);
            PatchRel32(code, cave, 39, 5, 40, _addresses.Ds2PlayerNoDamageHook + 6);
            _memory.WriteBytes(cave, code);

            byte[] jmp = [0xE9, 0, 0, 0, 0, 0x90];
            Buffer.BlockCopy(BitConverter.GetBytes((int)((long)cave - ((long)_addresses.Ds2PlayerNoDamageHook + 5))), 0, jmp, 1, 4);
            _memory.WriteBytes(_addresses.Ds2PlayerNoDamageHook, jmp, protect: true);
            _ds2NoDamageCave = cave;
        }
        else if (_ds2NoDamageCave != 0)
        {
            _memory.WriteBytes(_addresses.Ds2PlayerNoDamageHook, _origDs2PlayerNoDamage, protect: true);
            Thread.Sleep(25);
            _memory.FreeMemory(_ds2NoDamageCave);
            _ds2NoDamageCave = 0;
        }
    }

    private void ApplyInvisibleMemory(bool enable)
    {
        if (_profile.IsDs2Engine)
        {
            if (_addresses.Ds2SilentPatch != 0)
                _memory.WriteBytes(_addresses.Ds2SilentPatch,
                    enable ? [0x31, 0xC0, 0x90, 0x90, 0x90] : (_origDs2Silent ?? [0xE8, 0x85, 0xFE, 0xFF, 0xFF]),
                    protect: true);
            if (_addresses.Ds2HiddenPatch != 0)
                _memory.WriteBytes(_addresses.Ds2HiddenPatch,
                    enable ? [0x0F, 0x85] : (_origDs2Hidden ?? [0x0F, 0x84]),
                    protect: true);
            return;
        }
        if (_addresses.ChrDbgFlags == 0) return;
        byte val = enable ? (byte)1 : (byte)0;
        _memory.Write(_addresses.ChrDbgFlags + _profile.DbgHiddenOffset, val);
        _memory.Write(_addresses.ChrDbgFlags + _profile.DbgSilentOffset, val);
    }

    private void ApplyWarpAnywhereMemory(bool enable)
    {
        if (_addresses.CanFastTravel != 0)
            _memory.WriteBytes(_addresses.CanFastTravel,
                enable ? [0xB0, 0x01, 0x90, 0x90, 0x90] : (_origCanFastTravel ?? [0x84, 0xC0, 0x0F, 0x94, 0xC0]),
                protect: true);

        if (_addresses.OpenMap != 0)
            _memory.WriteBytes(_addresses.OpenMap,
                enable ? [0xEB] : (_origOpenMap ?? [0x74]),
                protect: true);

        if (_addresses.CloseMap != 0)
            _memory.WriteBytes(_addresses.CloseMap,
                enable ? [0x90, 0x90, 0x90] : (_origCloseMap ?? [0xFF, 0x50, 0x60]),
                protect: true);
    }

    public void ToggleDrawHitboxes(bool enable)
    {
        if (!_memory.IsAttached || !SupportsHitboxes) return;
        IsDrawHitboxesEnabled = enable;
        ApplyDrawHitboxesMemory(enable);
        AppConfig.Current.GetGame(_profile.Id).SavedDrawHitboxes = enable;
        AppConfig.Current.Save();
        StateChanged?.Invoke();
    }

    public void ToggleDrawRagdoll(bool enable)
    {
        if (!_memory.IsAttached || !SupportsRagdoll) return;
        IsDrawRagdollEnabled = enable;
        ApplyDrawRagdollMemory(enable);
        AppConfig.Current.GetGame(_profile.Id).SavedDrawRagdoll = enable;
        AppConfig.Current.Save();
        StateChanged?.Invoke();
    }

    private void ApplyDrawHitboxesMemory(bool enable)
    {
        if (_profile.IsDs2Engine)
        {
            ApplyDs2DrawFlag(0, enable);
            return;
        }
        if (_profile.IsBbPortEngine) return;
        if (_addresses.DamageManager == 0) return;
        bool anyDebugDraw = enable || IsDrawRagdollEnabled || IsDrawCollisionEnabled || IsDrawGeometryEnabled;
        if (_profile.NeedsDsrDebugDrawHook)
        {
            if (anyDebugDraw) EnsureDsrDebugDrawEnabled();
            SetDsrTaaBypass(anyDebugDraw);
        }
        if (anyDebugDraw && _addresses.DebugFont != 0)
            _memory.WriteBytes(_addresses.DebugFont, [0x90, 0x90, 0x90, 0x90, 0x90], protect: true);
        if (_addresses.DbgDrawFlag != 0)
            _memory.WriteBytes(_addresses.DbgDrawFlag, [anyDebugDraw ? (byte)1 : (byte)0], protect: true);
        if (_addresses.WorldChrManDbg != 0 && _profile.EnableDebugDrawOffset != 0)
        {
            var dbg = _memory.Read<nint>(_addresses.WorldChrManDbg);
            if (dbg != 0) _memory.Write(dbg + _profile.EnableDebugDrawOffset, anyDebugDraw ? (byte)1 : (byte)0);
        }
        var dm = _memory.Read<nint>(_addresses.DamageManager);
        if (dm != 0) _memory.Write(dm + _profile.HitboxViewOffset, enable ? (byte)1 : (byte)0);
    }

    private void ApplyDrawRagdollMemory(bool enable)
    {
        if (_profile.IsDs2Engine)
        {
            ApplyDs2DrawFlag(3, enable);
            return;
        }
        if (_profile.IsBbPortEngine)
        {
            UpdateBbOverlayState();
            return;
        }
        bool anyDebugDraw = enable || IsDrawHitboxesEnabled || IsDrawCollisionEnabled || IsDrawGeometryEnabled;
        if (_profile.NeedsDsrDebugDrawHook)
        {
            if (anyDebugDraw) EnsureDsrDebugDrawEnabled();
            SetDsrTaaBypass(anyDebugDraw);
            var playerIns = GetPlayerIns();
            if (playerIns != 0)
                _memory.SetBit(playerIns + _profile.ChrDataFlagsOffset, 1 << 2, enable); // DSR ChrFlags2.DrawHit
            return;
        }
        if (anyDebugDraw && _addresses.DebugFont != 0)
            _memory.WriteBytes(_addresses.DebugFont, [0x90, 0x90, 0x90, 0x90, 0x90], protect: true);
        if (_addresses.DbgDrawFlag != 0)
            _memory.WriteBytes(_addresses.DbgDrawFlag, [anyDebugDraw ? (byte)1 : (byte)0], protect: true);
        if (_addresses.WorldChrManDbg != 0 && _profile.EnableDebugDrawOffset != 0)
        {
            var dbg = _memory.Read<nint>(_addresses.WorldChrManDbg);
            if (dbg != 0) _memory.Write(dbg + _profile.EnableDebugDrawOffset, anyDebugDraw ? (byte)1 : (byte)0);
        }
        if (_addresses.WorldHitMan != 0 && _profile.RagdollOffset >= 0)
        {
            if (enable)
            {
                InstallRagdollFilterHooks();
                if (_profile.RagdollModeOffset >= 0 && !((IsDrawCollisionEnabled || IsDrawGeometryEnabled) && _profile.CollisionModeOffset == _profile.RagdollModeOffset))
                    _memory.Write(_addresses.WorldHitMan + _profile.RagdollModeOffset, (byte)1);
                _memory.Write(_addresses.WorldHitMan + _profile.RagdollOffset, (byte)1);
            }
            else
            {
                _memory.Write(_addresses.WorldHitMan + _profile.RagdollOffset, (byte)0);
                RemoveRagdollFilterHooks();
            }
        }
    }

    public void ToggleDrawCollision(bool enable)
    {
        if (!_memory.IsAttached || !SupportsCollision) return;
        IsDrawCollisionEnabled = enable;
        ApplyDrawCollisionMemory();
        AppConfig.Current.GetGame(_profile.Id).SavedDrawCollision = enable;
        AppConfig.Current.Save();
        StateChanged?.Invoke();
    }

    public void ToggleDrawGeometry(bool enable)
    {
        if (!_memory.IsAttached || !SupportsGeometry) return;
        IsDrawGeometryEnabled = enable;
        ApplyDrawCollisionMemory();
        AppConfig.Current.GetGame(_profile.Id).SavedDrawGeometry = enable;
        AppConfig.Current.Save();
        if (enable && SupportsGroupMask && !IsHideMapEnabled)
        {
            IsHideMapEnabled = true;
            ApplyHideMapMemory(true);
            _hideMapAutoEnabledByGeometry = true;
            StateChanged?.Invoke();
        }
        else if (!enable && _hideMapAutoEnabledByGeometry)
        {
            _hideMapAutoEnabledByGeometry = false;
            if (IsHideMapEnabled)
            {
                IsHideMapEnabled = false;
                ApplyHideMapMemory(false);
            }
            StateChanged?.Invoke();
        }
        else
        {
            if (enable) _hideMapAutoEnabledByGeometry = false;
            StateChanged?.Invoke();
        }
    }

    private void ApplyDrawCollisionMemory()
    {
        if (_profile.IsDs2Engine)
        {
            ApplyDs2DrawFlag(7, IsDrawCollisionEnabled); // DrawType.CollisionKillbox
            ApplyDs2DrawFlag(6, IsDrawGeometryEnabled);  // DrawType.CollisionWireframe
            return;
        }
        if (_addresses.WorldHitMan == 0 || _profile.CollisionOffsets.Length == 0) return;
        bool anyCollision = IsDrawCollisionEnabled || IsDrawGeometryEnabled;
        bool anyDebugDraw = anyCollision || IsDrawHitboxesEnabled || IsDrawRagdollEnabled;
        if (anyDebugDraw && _addresses.DebugFont != 0)
            _memory.WriteBytes(_addresses.DebugFont, [0x90, 0x90, 0x90, 0x90, 0x90], protect: true);
        if (_addresses.DbgDrawFlag != 0)
            _memory.WriteBytes(_addresses.DbgDrawFlag, [anyDebugDraw ? (byte)1 : (byte)0], protect: true);
        if (_addresses.WorldChrManDbg != 0 && _profile.EnableDebugDrawOffset != 0)
        {
            var dbg = _memory.Read<nint>(_addresses.WorldChrManDbg);
            if (dbg != 0) _memory.Write(dbg + _profile.EnableDebugDrawOffset, anyDebugDraw ? (byte)1 : (byte)0);
        }
        if (anyCollision)
        {
            byte mask = (byte)((IsDrawCollisionEnabled ? 1 : 0) | (IsDrawGeometryEnabled ? 2 : 0));
            InstallOrUpdateKillplaneFilterHook(mask);
            if (_profile.CollisionModeOffset >= 0)
                _memory.Write(_addresses.WorldHitMan + _profile.CollisionModeOffset, _profile.CollisionModeValue);
            foreach (int off in _profile.CollisionOffsets)
                _memory.Write(_addresses.WorldHitMan + off, (byte)1);
        }
        else
        {
            foreach (int off in _profile.CollisionOffsets)
                _memory.Write(_addresses.WorldHitMan + off, (byte)0);
            if (_profile.CollisionModeOffset >= 0 && (!IsDrawRagdollEnabled || _profile.RagdollModeOffset != _profile.CollisionModeOffset))
                _memory.Write(_addresses.WorldHitMan + _profile.CollisionModeOffset, (byte)0);
            RemoveKillplaneFilterHook();
        }
    }

    private void InstallOrUpdateKillplaneFilterHook(byte filterMask)
    {
        if (_addresses.KillplaneDrawCall == 0) return;
        if (_killplaneFilterCave != 0)
        {
            _memory.Write(_killplaneFilterCave + _killplaneMaskOffset, filterMask);
            return;
        }
        var origCall = _memory.ReadBytes(_addresses.KillplaneDrawCall, 5);
        if (origCall[0] != 0xE8) return;
        nint origTarget = _addresses.KillplaneDrawCall + 5 + BitConverter.ToInt32(origCall, 1);

        var cave = _memory.AllocateNear(_addresses.KillplaneDrawCall, 96);
        if (cave == 0) return;

        // Filter CSHitIns (rbx in Sekiro, rdi in DS3) by MSB Part.Collision.HitFilterID ([[reg+partOff]+typeDataOff]):
        // maskByte: bit 0 (1) = Killplanes (0x0D DeathCam, 0x0F Fall/Killplane), bit 1 (2) = Map Geometry (other).
        var asm = new List<byte>(64);
        void Emit(params byte[] b) => asm.AddRange(b);

        byte partModRm = _profile.KillplaneUsesRdi ? (byte)0x47 : (byte)0x43; // [rdi+disp8] vs [rbx+disp8]
        Emit(0x48, 0x8B, partModRm, (byte)_profile.KillplanePartOffset);       // mov rax, [reg+partOff]
        Emit(0x48, 0x85, 0xC0);                                                // test rax, rax
        int jzSkip1 = asm.Count; Emit(0x74, 0x00);                             // jz skip
        Emit(0x48, 0x8B, 0x80);                                                // mov rax, [rax+disp32]
        Emit(BitConverter.GetBytes(_profile.KillplaneTypeDataOffset));
        Emit(0x48, 0x85, 0xC0);                                                // test rax, rax
        int jzSkip2 = asm.Count; Emit(0x74, 0x00);                             // jz skip
        Emit(0x0F, 0xB6, 0x00);                                                // movzx eax, byte ptr [rax]
        Emit(0x3C, 0x0D);                                                      // cmp al, 0x0D (DeathCam)
        int jeKp = asm.Count; Emit(0x74, 0x00);                                // je is_kp
        Emit(0x3C, 0x0F);                                                      // cmp al, 0x0F (Killplane / Fall)
        int jneGeo = asm.Count; Emit(0x75, 0x00);                              // jne is_geo

        int lblKp = asm.Count;
        int testKpDisp = asm.Count + 2;
        Emit(0xF6, 0x05, 0x00, 0x00, 0x00, 0x00, 0x01);                        // test byte ptr [rip+disp], 1
        int jnzDraw1 = asm.Count; Emit(0x75, 0x00);                            // jnz draw
        Emit(0xC3);                                                            // ret

        int lblGeo = asm.Count;
        int testGeoDisp = asm.Count + 2;
        Emit(0xF6, 0x05, 0x00, 0x00, 0x00, 0x00, 0x02);                        // test byte ptr [rip+disp], 2
        int jnzDraw2 = asm.Count; Emit(0x75, 0x00);                            // jnz draw

        int lblSkip = asm.Count;
        Emit(0xC3);                                                            // skip: ret

        int lblDraw = asm.Count;
        Emit(0xE9, 0x00, 0x00, 0x00, 0x00);                                    // draw: jmp origTarget

        int maskOff = asm.Count;
        Emit(filterMask);

        byte[] code = asm.ToArray();
        code[jzSkip1 + 1] = (byte)(lblSkip - (jzSkip1 + 2));
        code[jzSkip2 + 1] = (byte)(lblSkip - (jzSkip2 + 2));
        code[jeKp + 1] = (byte)(lblKp - (jeKp + 2));
        code[jneGeo + 1] = (byte)(lblGeo - (jneGeo + 2));
        code[jnzDraw1 + 1] = (byte)(lblDraw - (jnzDraw1 + 2));
        code[jnzDraw2 + 1] = (byte)(lblDraw - (jnzDraw2 + 2));
        Buffer.BlockCopy(BitConverter.GetBytes(maskOff - (testKpDisp + 5)), 0, code, testKpDisp, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(maskOff - (testGeoDisp + 5)), 0, code, testGeoDisp, 4);
        int rel = (int)((long)origTarget - ((long)cave + lblDraw + 5));
        Buffer.BlockCopy(BitConverter.GetBytes(rel), 0, code, lblDraw + 1, 4);

        _memory.WriteBytes(cave, code);
        _killplaneMaskOffset = maskOff;
        _origKillplaneDrawCall = origCall;
        byte[] hookCall = [0xE8, 0, 0, 0, 0];
        Buffer.BlockCopy(BitConverter.GetBytes((int)((long)cave - ((long)_addresses.KillplaneDrawCall + 5))), 0, hookCall, 1, 4);
        _memory.WriteBytes(_addresses.KillplaneDrawCall, hookCall, protect: true);
        _killplaneFilterCave = cave;
    }

    private void RemoveKillplaneFilterHook()
    {
        if (_addresses.KillplaneDrawCall != 0 && _origKillplaneDrawCall != null)
        {
            _memory.WriteBytes(_addresses.KillplaneDrawCall, _origKillplaneDrawCall, protect: true);
            _origKillplaneDrawCall = null;
        }
        if (_killplaneFilterCave != 0)
        {
            Thread.Sleep(25);
            _memory.FreeMemory(_killplaneFilterCave);
            _killplaneFilterCave = 0;
        }
    }

    private void InstallRagdollFilterHooks()
    {
        if (_addresses.RagdollExtraPatchAddrs.Length > 0)
        {
            _origRagdollExtraPatches ??= new byte[_addresses.RagdollExtraPatchAddrs.Length][];
            for (int i = 0; i < _addresses.RagdollExtraPatchAddrs.Length; i++)
            {
                var addr = _addresses.RagdollExtraPatchAddrs[i];
                if (addr == 0) continue;
                var spec = _profile.RagdollExtraPatches[i];
                _origRagdollExtraPatches[i] = CaptureIfUnpatched(addr, spec.PatchBytes.Length, spec.PatchBytes)
                    ?? _origRagdollExtraPatches[i] ?? spec.OriginalBytes;
                _memory.WriteBytes(addr, spec.PatchBytes, protect: true);
            }
        }

        if (_addresses.RagdollDrawCall != 0 && _ragdollDistCave == 0 && _addresses.FieldArea != 0)
        {
            var origCall = _memory.ReadBytes(_addresses.RagdollDrawCall, 5);
            byte branchOp = origCall[0];
            if (branchOp != 0xE8 && branchOp != 0xE9) return;
            nint origTarget = _addresses.RagdollDrawCall + 5 + BitConverter.ToInt32(origCall, 1);

            var cave = _memory.AllocateNear(_addresses.RagdollDrawCall, 192);
            if (cave == 0) return;

            var asm = new List<byte>(160);
            void Emit(params byte[] b) => asm.AddRange(b);
            void EmitI32(int v) => asm.AddRange(BitConverter.GetBytes(v));
            void EmitI64(long v) => asm.AddRange(BitConverter.GetBytes(v));

            var doDrawJumps = new List<int>();
            // mov rax, FieldArea_ptr; mov rax, [rax]; test rax, rax; jz do_draw
            Emit(0x48, 0xB8); EmitI64((long)_addresses.FieldArea);
            Emit(0x48, 0x8B, 0x00);
            Emit(0x48, 0x85, 0xC0);
            doDrawJumps.Add(asm.Count); Emit(0x0F, 0x84, 0x00, 0x00, 0x00, 0x00);

            // Check FreeCam: r10 = [rax + GameRendOffset]; if [r10 + CamModeOffset] == 1 -> rax = [r10 + DebugCamOffset]
            Emit(0x4C, 0x8B, 0x90); EmitI32(_profile.GameRendOffset);
            Emit(0x4D, 0x85, 0xD2);
            int jzUseActive1 = asm.Count; Emit(0x74, 0x00);
            Emit(0x41, 0x80, 0xBA); EmitI32(_profile.CamModeOffset); Emit(0x01);
            int jneUseActive2 = asm.Count; Emit(0x75, 0x00);
            Emit(0x49, 0x8B, 0x82); EmitI32(_profile.DebugCamOffset);
            int jmpHaveCam = asm.Count; Emit(0xEB, 0x00);

            // use_active_cam: follow ActiveCamMatrixOffsets
            int useActiveLbl = asm.Count;
            asm[jzUseActive1 + 1] = (byte)(useActiveLbl - (jzUseActive1 + 2));
            asm[jneUseActive2 + 1] = (byte)(useActiveLbl - (jneUseActive2 + 2));
            foreach (int off in _profile.ActiveCamMatrixOffsets)
            {
                Emit(0x48, 0x8B, 0x80); EmitI32(off);
                Emit(0x48, 0x85, 0xC0);
                doDrawJumps.Add(asm.Count); Emit(0x0F, 0x84, 0x00, 0x00, 0x00, 0x00);
            }

            // have_cam:
            int haveCamLbl = asm.Count;
            asm[jmpHaveCam + 1] = (byte)(haveCamLbl - (jmpHaveCam + 2));
            Emit(0x48, 0x85, 0xC0);
            doDrawJumps.Add(asm.Count); Emit(0x0F, 0x84, 0x00, 0x00, 0x00, 0x00);

            if (_profile.RagdollPosMatrixPtrOffset >= 0)
            {
                // Sekiro transposed 3x4 matrix at [rcx + RagdollPosMatrixPtrOffset]: tx=+0x0C, ty=+0x1C, tz=+0x2C
                Emit(0x4C, 0x8B, 0x99); EmitI32(_profile.RagdollPosMatrixPtrOffset);
                Emit(0x4D, 0x85, 0xDB);
                doDrawJumps.Add(asm.Count); Emit(0x0F, 0x84, 0x00, 0x00, 0x00, 0x00);
                byte cx = (byte)_profile.CamCoordsOffset;
                Emit(0xF3, 0x41, 0x0F, 0x10, 0x43, 0x0C);
                Emit(0xF3, 0x0F, 0x5C, 0x40, cx);
                Emit(0xF3, 0x0F, 0x59, 0xC0);
                Emit(0xF3, 0x41, 0x0F, 0x10, 0x4B, 0x1C);
                Emit(0xF3, 0x0F, 0x5C, 0x48, (byte)(cx + 4));
                Emit(0xF3, 0x0F, 0x59, 0xC9);
                Emit(0xF3, 0x0F, 0x58, 0xC1);
                Emit(0xF3, 0x41, 0x0F, 0x10, 0x53, 0x2C);
                Emit(0xF3, 0x0F, 0x5C, 0x50, (byte)(cx + 8));
                Emit(0xF3, 0x0F, 0x59, 0xD2);
                Emit(0xF3, 0x0F, 0x58, 0xC2);
            }
            else
            {
                // ER / Nightreign vec4 world pos at [rcx + RagdollPosOffset]
                Emit(0x0F, 0x10, 0x81); EmitI32(_profile.RagdollPosOffset);
                Emit(0x0F, 0x10, 0x88); EmitI32(_profile.CamCoordsOffset);
                Emit(0x0F, 0x5C, 0xC1);
                Emit(0x0F, 0x59, 0xC0);
                Emit(0xF3, 0x0F, 0x16, 0xC8);
                Emit(0x0F, 0x12, 0xD0);
                Emit(0xF3, 0x0F, 0x58, 0xC1);
                Emit(0xF3, 0x0F, 0x58, 0xC2);
            }

            // comiss xmm0, [rip + disp32]
            int comissPos = asm.Count;
            Emit(0x0F, 0x2F, 0x05, 0x00, 0x00, 0x00, 0x00);
            // ja skip_draw
            int jaSkip = asm.Count; Emit(0x77, 0x00);

            // do_draw: jmp origTarget
            int doDrawLbl = asm.Count;
            int jmpOrigPos = asm.Count;
            Emit(0xE9, 0x00, 0x00, 0x00, 0x00);

            // skip_draw: ret
            int skipLbl = asm.Count;
            asm[jaSkip + 1] = (byte)(skipLbl - (jaSkip + 2));
            Emit(0xC3);

            // 4-byte aligned float maxDistSq
            while ((asm.Count & 3) != 0) Emit(0x90);
            int maxDistOff = asm.Count;
            float maxDistSq = _profile.RagdollMaxDistance * _profile.RagdollMaxDistance;
            asm.AddRange(BitConverter.GetBytes(maxDistSq));

            byte[] code = asm.ToArray();
            foreach (int jz in doDrawJumps)
                Buffer.BlockCopy(BitConverter.GetBytes(doDrawLbl - (jz + 6)), 0, code, jz + 2, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(maxDistOff - (comissPos + 7)), 0, code, comissPos + 3, 4);
            PatchRel32(code, cave, jmpOrigPos, 5, jmpOrigPos + 1, origTarget);

            _memory.WriteBytes(cave, code);
            _origRagdollDrawCall = origCall;
            byte[] hookCall = [branchOp, 0, 0, 0, 0];
            Buffer.BlockCopy(BitConverter.GetBytes((int)((long)cave - ((long)_addresses.RagdollDrawCall + 5))), 0, hookCall, 1, 4);
            _memory.WriteBytes(_addresses.RagdollDrawCall, hookCall, protect: true);
            _ragdollDistCave = cave;
        }
    }

    private void RemoveRagdollFilterHooks()
    {
        if (_origRagdollExtraPatches != null)
        {
            for (int i = 0; i < _addresses.RagdollExtraPatchAddrs.Length && i < _origRagdollExtraPatches.Length; i++)
            {
                var addr = _addresses.RagdollExtraPatchAddrs[i];
                var orig = _origRagdollExtraPatches[i];
                if (addr != 0 && orig != null)
                    _memory.WriteBytes(addr, orig, protect: true);
            }
        }
        if (_addresses.RagdollDrawCall != 0 && _origRagdollDrawCall != null)
        {
            _memory.WriteBytes(_addresses.RagdollDrawCall, _origRagdollDrawCall, protect: true);
            _origRagdollDrawCall = null;
        }
        if (_ragdollDistCave != 0)
        {
            Thread.Sleep(25);
            _memory.FreeMemory(_ragdollDistCave);
            _ragdollDistCave = 0;
        }
    }

    private void ApplyDs2DrawFlag(int flagIndex, bool enable)
    {
        if (!_memory.IsAttached || _memory.ModuleSize != 0x1D76000) return;
        try
        {
            if (_ds2DrawView == null)
            {
                _ds2DrawMmf = MemoryMappedFile.CreateOrOpen("DrawControl", 54);
                _ds2DrawView = _ds2DrawMmf.CreateViewAccessor(0, 54);
                for (int i = 0; i < 14; i++) _ds2DrawView.Write(i, (byte)0);
            }

            long b = (long)_memory.BaseAddress;
            _ds2DrawView.Write(14, b + 0x16148F0L); // GameManagerImp
            _ds2DrawView.Write(22, b + 0x3E8F0L);   // ParamLookup
            _ds2DrawView.Write(30, b + 0xF23E40L);  // SetRenderTargets
            _ds2DrawView.Write(38, b + 0x10E190L);  // CreateSoundEvent
            _ds2DrawView.Write(46, b + 0x429680L);  // GetEyePosition

            if (enable && _ds2DrawInjectedPid != _memory.ProcessId)
            {
                if (FindDs2DrawModuleBase() == 0)
                {
                    string dllPath = ExtractDs2DrawDll();
                    if (!string.IsNullOrEmpty(dllPath) && _memory.InjectDll(dllPath))
                        _ds2DrawInjectedPid = _memory.ProcessId;
                }
                else
                {
                    _ds2DrawInjectedPid = _memory.ProcessId;
                }
            }

            InstallDs2DrawCrashGuard();

            bool isLe = DetectDs2LightingEngine();
            if (isLe)
            {
                EnsureDs2LeD3dBypass();
                _ds2DrawView.Write(flagIndex, enable ? (byte)1 : (byte)0);
                UpdateDs2OverlayState();
                return;
            }

            if (flagIndex == 3)
            {
                if (enable) InstallDs2RagdollFilters();
                else RemoveDs2RagdollDistanceFilter();
            }

            if (enable) InstallDs2ViewportFix();

            _ds2DrawView.Write(flagIndex, enable ? (byte)1 : (byte)0);
            if (!enable && !IsDrawHitboxesEnabled && !IsDrawRagdollEnabled && !IsDrawCollisionEnabled && !IsDrawGeometryEnabled)
                RemoveDs2RagdollFilters();
        }
        catch { }
    }

    private bool DetectDs2LightingEngine()
    {
        if (_isDs2LightingEngine.HasValue) return _isDs2LightingEngine.Value;
        if (!_memory.IsAttached) return false;
        try
        {
            string sysDir = Environment.SystemDirectory;
            bool hasCustomDxgi = false;
            bool hasD3d12 = false;
            using var proc = Process.GetProcessById(_memory.ProcessId);
            foreach (ProcessModule m in proc.Modules)
            {
                if (m.ModuleName.Equals("dxgi.dll", StringComparison.OrdinalIgnoreCase) &&
                    !string.IsNullOrEmpty(m.FileName) &&
                    !m.FileName.StartsWith(sysDir, StringComparison.OrdinalIgnoreCase))
                {
                    hasCustomDxgi = true;
                }
                else if (m.ModuleName.Equals("d3d12.dll", StringComparison.OrdinalIgnoreCase) ||
                         m.ModuleName.Equals("d3d12core.dll", StringComparison.OrdinalIgnoreCase))
                {
                    hasD3d12 = true;
                }
            }
            bool detected = hasCustomDxgi && hasD3d12;
            if (detected) _isDs2LightingEngine = true;
            return detected;
        }
        catch { }
        _isDs2LightingEngine = false;
        return false;
    }

    private void EnsureDs2LeD3dBypass()
    {
        if (_ds2LeD3dBypassed) return;
        nint dllBase = _ds2DrawBase != 0 ? _ds2DrawBase : FindDs2DrawModuleBase();
        if (dllBase == 0)
        {
            Thread.Sleep(120);
            dllBase = FindDs2DrawModuleBase();
        }
        if (dllBase == 0) return;
        _ds2DrawBase = dllBase;

        // Skip ALL DrawScholar D3D11 draw loops so ZERO D3D11 calls touch DS2LE's DX11/DX12 swapchain:
        //   0x5041: Melee Hitboxes (74 58 -> EB 58)
        //   0x524D: Bullet Hitboxes (74 41 -> EB 41)
        //   0x5385: Event Hitboxes (74 3D -> EB 3D)
        //   0x5604: Grab Hitboxes (74 66 -> EB 66)
        //   0x5737: Ragdolls (E8 ... -> 90 90 90 90 90)
        // CPU collectors still populate MeleeVec (0x44170), HitboxVec (0x44158), and RagdollVec (0x44168) every frame.
        void PatchJmp2(int rva, byte expectedOff)
        {
            var cur = _memory.ReadBytes(dllBase + rva, 2);
            if (cur.Length == 2 && cur[0] == 0x74 && cur[1] == expectedOff)
                _memory.WriteBytes(dllBase + rva, [0xEB, expectedOff], protect: true);
        }
        PatchJmp2(0x5041, 0x58);
        PatchJmp2(0x524D, 0x41);
        PatchJmp2(0x5385, 0x3D);
        PatchJmp2(0x5604, 0x66);

        var ragCall = _memory.ReadBytes(dllBase + 0x5737, 5);
        if (ragCall.Length == 5 && ragCall[0] == 0xE8)
            _memory.WriteBytes(dllBase + 0x5737, [0x90, 0x90, 0x90, 0x90, 0x90], protect: true);

        _ds2LeD3dBypassed = true;
    }

    private void UpdateDs2OverlayState()
    {
        bool active = _profile.IsDs2Engine && _memory.IsAttached && DetectDs2LightingEngine()
                      && (IsDrawHitboxesEnabled || IsDrawRagdollEnabled);
        System.Windows.Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            if (active)
            {
                _ds2Overlay ??= new FromCam.UI.Ds2OverlayWindow(
                    _memory,
                    () => _addresses.FieldArea != 0 ? _memory.FollowPointer(_addresses.FieldArea, 0x1158, true) : 0,
                    () => _ds2DrawBase != 0 ? _ds2DrawBase : (_ds2DrawBase = FindDs2DrawModuleBase()),
                    () => IsDrawHitboxesEnabled,
                    () => IsDrawRagdollEnabled);
                _ds2Overlay.Start();
            }
            else
            {
                _ds2Overlay?.Stop();
            }
        });
    }

    private void StopDs2Overlay()
    {
        var ov = _ds2Overlay;
        if (ov == null) return;
        System.Windows.Application.Current?.Dispatcher.BeginInvoke(() => ov.Stop());
    }

    private void UpdateBbOverlayState()
    {
        bool active = _profile.IsBbPortEngine && _memory.IsAttached && IsDrawRagdollEnabled;
        System.Windows.Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            if (active)
            {
                _bbOverlay ??= new FromCam.UI.BbOverlayWindow(
                    _memory,
                    () => _addresses.FieldArea,
                    () => _addresses.WorldChrMan,
                    () => IsDrawRagdollEnabled);
                _bbOverlay.Start();
            }
            else
            {
                _bbOverlay?.Stop();
            }
        });
    }

    private void StopBbOverlay()
    {
        var ov = _bbOverlay;
        if (ov == null) return;
        System.Windows.Application.Current?.Dispatcher.BeginInvoke(() => ov.Stop());
    }

    private nint FindDs2DrawModuleBase()
    {
        if (!_memory.IsAttached) return 0;
        try
        {
            using var proc = Process.GetProcessById(_memory.ProcessId);
            foreach (ProcessModule m in proc.Modules)
            {
                if (m.ModuleName.IndexOf("DrawScholar", StringComparison.OrdinalIgnoreCase) >= 0)
                    return m.BaseAddress;
            }
        }
        catch { }
        return 0;
    }

    private void InstallDs2RagdollFilters()
    {
        nint dllBase = _ds2DrawBase != 0 ? _ds2DrawBase : FindDs2DrawModuleBase();
        if (dllBase == 0)
        {
            Thread.Sleep(120);
            dllBase = FindDs2DrawModuleBase();
        }
        if (dllBase == 0) return;
        _ds2DrawBase = dllBase;

        // 1. Always bind g_depthState in DrawRagdolls (NOP jz at RVA 0x102C2)
        //    and skip CommonStates::DepthDefault override before DrawIndexed (RVA 0x1082F: jnz -> jmp)
        var jzBytes = _memory.ReadBytes(dllBase + 0x102C2, 2);
        if (jzBytes[0] == 0x74 && jzBytes[1] == 0x1F)
            _memory.WriteBytes(dllBase + 0x102C2, [0x90, 0x90], protect: true);
        var jnzDepth = _memory.ReadBytes(dllBase + 0x1082F, 2);
        if (jnzDepth[0] == 0x75 && jnzDepth[1] == 0x26)
            _memory.WriteBytes(dllBase + 0x1082F, [0xEB, 0x26], protect: true);

        // 2. Ragdolls use DSV=NULL (via InstallDs2ViewportFix) so they draw on top of armor & walls
        //    without disabling g_depthState (which Killplanes rely on for reversed-Z floor/wall occlusion).

        // 3. Install 75m camera distance filter at RVA 0x1039B (movups xmm1,[r13-0x3C]; movups [rbp+0x40],xmm1)
        if (_ds2RagdollDistCave != 0) return;
        nint hookAddr = dllBase + 0x1039B;
        var orig = _memory.ReadBytes(hookAddr, 9);
        if (orig[0] != 0x41 || orig[1] != 0x0F || orig[2] != 0x10) return;

        var cave = _memory.AllocateNear(hookAddr, 128);
        if (cave == 0) return;

        var asm = new List<byte>(112);
        void Emit(params byte[] b) => asm.AddRange(b);
        void EmitI64(long v) => asm.AddRange(BitConverter.GetBytes(v));

        // Original 9 bytes: movups xmm1, [r13-0x3C]; movups [rbp+0x40], xmm1
        Emit(0x41, 0x0F, 0x10, 0x4D, 0xC4, 0x0F, 0x11, 0x4D, 0x40);
        // mov rax, g_WorldCam_ptr; mov rax, [rax]; test rax, rax; jz do_draw
        Emit(0x48, 0xB8); EmitI64((long)(dllBase + 0x44150));
        Emit(0x48, 0x8B, 0x00);
        Emit(0x48, 0x85, 0xC0);
        int jzDraw = asm.Count; Emit(0x74, 0x00);
        // movups xmm0, [rax+0x40]; subps xmm0, xmm1; mulps xmm0, xmm0
        Emit(0x0F, 0x10, 0x40, 0x40);
        Emit(0x0F, 0x5C, 0xC1);
        Emit(0x0F, 0x59, 0xC0);
        // movshdup xmm2, xmm0 (F3 0F 16 D0); movhlps xmm1, xmm0 (0F 12 C8)
        Emit(0xF3, 0x0F, 0x16, 0xD0);
        Emit(0x0F, 0x12, 0xC8);
        // addss xmm0, xmm2; addss xmm0, xmm1
        Emit(0xF3, 0x0F, 0x58, 0xC2);
        Emit(0xF3, 0x0F, 0x58, 0xC1);
        // comiss xmm0, [rip + maxDistSq]; ja skip_body
        int comissPos = asm.Count;
        Emit(0x0F, 0x2F, 0x05, 0x00, 0x00, 0x00, 0x00);
        int jaSkip = asm.Count; Emit(0x77, 0x00);

        // do_draw: jmp hookAddr + 9
        int doDrawLbl = asm.Count;
        asm[jzDraw + 1] = (byte)(doDrawLbl - (jzDraw + 2));
        int jmpResumePos = asm.Count;
        Emit(0xE9, 0x00, 0x00, 0x00, 0x00);

        // skip_body: jmp dllBase + 0x10901 (loop continue)
        int skipLbl = asm.Count;
        asm[jaSkip + 1] = (byte)(skipLbl - (jaSkip + 2));
        int jmpSkipPos = asm.Count;
        Emit(0xE9, 0x00, 0x00, 0x00, 0x00);

        while ((asm.Count & 3) != 0) Emit(0x90);
        int maxDistOff = asm.Count;
        float maxDistSq = _profile.RagdollMaxDistance * _profile.RagdollMaxDistance;
        asm.AddRange(BitConverter.GetBytes(maxDistSq));

        byte[] code = asm.ToArray();
        Buffer.BlockCopy(BitConverter.GetBytes(maxDistOff - (comissPos + 7)), 0, code, comissPos + 3, 4);
        PatchRel32(code, cave, jmpResumePos, 5, jmpResumePos + 1, hookAddr + 9);
        PatchRel32(code, cave, jmpSkipPos, 5, jmpSkipPos + 1, dllBase + 0x10901);

        _memory.WriteBytes(cave, code);
        byte[] jmpHook = [0xE9, 0, 0, 0, 0, 0x90, 0x90, 0x90, 0x90];
        Buffer.BlockCopy(BitConverter.GetBytes((int)((long)cave - ((long)hookAddr + 5))), 0, jmpHook, 1, 4);
        _memory.WriteBytes(hookAddr, jmpHook, protect: true);
        _ds2RagdollDistCave = cave;
    }

    private nint _ds2CrashGuardCave;
    private nint _ds2ViewportCave;
    private nint _ds2DsvFilterCave;

    private void InstallDs2ViewportFix()
    {
        if (_ds2ViewportCave != 0) return;
        nint dllBase = _ds2DrawBase != 0 ? _ds2DrawBase : FindDs2DrawModuleBase();
        if (dllBase == 0)
        {
            Thread.Sleep(120);
            dllBase = FindDs2DrawModuleBase();
        }
        if (dllBase == 0) return;
        _ds2DrawBase = dllBase;

        // DrawScholar.dll binds g_rtv + g_dsv in OMSetRenderTargets:
        //   0xE203 (DrawHitboxes / DrawRagdolls helper): DSV=NULL so hitboxes & ragdolls always draw on top of armor/walls.
        //   0x10B9F (DrawCollision / DrawKillplanes) and 0x1135F: MUST keep real scene depth buffer (g_dsv) so level geometry occludes them!
        // We filter g_dsv at 0x4E44 to only accept fullscreen DSVs matching the swapchain dimensions (ignoring half-res post-process DSVs when HUD is hidden).
        void PatchNullDsv(int rva, byte b0, byte b1, byte b2)
        {
            var cur = _memory.ReadBytes(dllBase + rva, 3);
            if (cur.Length == 3 && cur[0] == b0 && cur[1] == b1 && cur[2] == b2)
                _memory.WriteBytes(dllBase + rva, [0x4D, 0x31, 0xC9], protect: true);
        }
        void RestoreDsv(int rva, byte b0, byte b1, byte b2)
        {
            var cur = _memory.ReadBytes(dllBase + rva, 3);
            if (cur.Length == 3 && cur[0] == 0x4D && cur[1] == 0x31 && cur[2] == 0xC9)
                _memory.WriteBytes(dllBase + rva, [b0, b1, b2], protect: true);
        }
        PatchNullDsv(0xE203, 0x4C, 0x8B, 0xCE);  // DrawHitboxes/Ragdolls: mov r9, rsi -> xor r9, r9
        RestoreDsv(0x10B9F, 0x4D, 0x8B, 0xCD);   // DrawCollision/Killplanes: restore mov r9, r13
        RestoreDsv(0x1135F, 0x4D, 0x8B, 0xCD);   // DrawGeometry: restore mov r9, r13

        // Ensure g_depthState has DS2's reversed-Z depth test (DepthEnable=1, DepthWriteMask=0, DepthFunc=GREATER=5)
        // so Killplanes are properly occluded by level geometry (even if an older DrawScholar_meo.dll was loaded).
        if (!_ds2DepthStateRecreated && _memory.Read<int>(dllBase + 0x3CF10) == 0)
        {
            _memory.WriteBytes(dllBase + 0x3CF10, [0x01, 0x00, 0x00, 0x00], protect: true);
            nint d3dDev = _memory.Read<nint>(dllBase + 0x441E8);
            if (d3dDev != 0)
            {
                byte[] shell =
                [
                    0x48, 0x83, 0xEC, 0x28,
                    0x48, 0xB9, 0,0,0,0,0,0,0,0,
                    0x48, 0x8D, 0x15, 0x1B,0x00,0x00,0x00,
                    0x49, 0xB8, 0,0,0,0,0,0,0,0,
                    0x48, 0x8B, 0x01,
                    0xFF, 0x90, 0xA8, 0x00, 0x00, 0x00,
                    0x48, 0x83, 0xC4, 0x28,
                    0xC3,
                    0x90, 0x90, 0x90,
                    // D3D11_DEPTH_STENCIL_DESC: DepthEnable=TRUE, DepthWriteMask=ZERO, DepthFunc=GREATER(5)
                    0x01,0x00,0x00,0x00,
                    0x00,0x00,0x00,0x00,
                    0x05,0x00,0x00,0x00,
                    0x00,0x00,0x00,0x00,
                    0xFF,0xFF,0x00,0x00,
                    0x01,0x00,0x00,0x00, 0x01,0x00,0x00,0x00, 0x01,0x00,0x00,0x00, 0x08,0x00,0x00,0x00,
                    0x01,0x00,0x00,0x00, 0x01,0x00,0x00,0x00, 0x01,0x00,0x00,0x00, 0x08,0x00,0x00,0x00
                ];
                Buffer.BlockCopy(BitConverter.GetBytes((long)d3dDev), 0, shell, 6, 8);
                Buffer.BlockCopy(BitConverter.GetBytes((long)(dllBase + 0x44200)), 0, shell, 23, 8);
                _memory.AllocateAndExecute(shell);
                _ds2DepthStateRecreated = true;
            }
        }

        // Also hook the 5-byte call at RVA 0x4F60 (call 0x3990) to restore a fullscreen viewport from IDXGISwapChain::GetDesc (r15)
        // and unbind any stray Geometry/Hull/Domain shaders.
        nint hookAddr = dllBase + 0x4F60;
        nint swapSizeSlot = 0;
        var orig = _memory.ReadBytes(hookAddr, 5);
        if (orig.Length == 5 && orig[0] == 0xE8 && orig[1] == 0x2B && orig[2] == 0xEA && orig[3] == 0xFF && orig[4] == 0xFF)
        {
            nint cave = _memory.AllocateNear(hookAddr, 0x200);
            if (cave != 0)
            {
                swapSizeSlot = cave + 0x1E0;
                _memory.Write(swapSizeSlot, 0L);

                long origTarget = (long)dllBase + 0x3990;
                long gCtxPtrAddr = (long)dllBase + 0x441F0;
                var code = new List<byte>(280);
                var fixups = new List<int>();

                // sub rsp, 0x98 (16-byte aligned on entry after call; shadow [0..1F], viewport [20..37], desc [40..8F])
                code.AddRange([0x48, 0x81, 0xEC, 0x98, 0x00, 0x00, 0x00]);
                // mov rax, origTarget; call rax
                code.AddRange([0x48, 0xB8]); code.AddRange(BitConverter.GetBytes(origTarget));
                code.AddRange([0xFF, 0xD0]);
                // test r15, r15; jz done
                code.AddRange([0x4D, 0x85, 0xFF, 0x0F, 0x84]); fixups.Add(code.Count); code.AddRange([0, 0, 0, 0]);
                // mov rax, gCtxPtrAddr; mov rax, [rax]; test rax, rax; jz done
                code.AddRange([0x48, 0xB8]); code.AddRange(BitConverter.GetBytes(gCtxPtrAddr));
                code.AddRange([0x48, 0x8B, 0x00, 0x48, 0x85, 0xC0, 0x0F, 0x84]); fixups.Add(code.Count); code.AddRange([0, 0, 0, 0]);
                // r15->GetDesc(&desc): mov rcx, r15; lea rdx, [rsp+0x40]; mov rax, [r15]; call [rax+0x60]
                code.AddRange([0x4C, 0x89, 0xF9, 0x48, 0x8D, 0x54, 0x24, 0x40, 0x49, 0x8B, 0x07, 0xFF, 0x50, 0x60]);
                // test eax, eax; js done
                code.AddRange([0x85, 0xC0, 0x0F, 0x88]); fixups.Add(code.Count); code.AddRange([0, 0, 0, 0]);
                // mov eax, [rsp+0x40] (Width); test eax, eax; jz done
                code.AddRange([0x8B, 0x44, 0x24, 0x40, 0x85, 0xC0, 0x0F, 0x84]); fixups.Add(code.Count); code.AddRange([0, 0, 0, 0]);
                // mov edx, [rsp+0x44] (Height); test edx, edx; jz done
                code.AddRange([0x8B, 0x54, 0x24, 0x44, 0x85, 0xD2, 0x0F, 0x84]); fixups.Add(code.Count); code.AddRange([0, 0, 0, 0]);
                // Save (Width, Height) to swapSizeSlot: mov rcx, swapSizeSlot; mov [rcx], eax; mov [rcx+4], edx
                code.AddRange([0x48, 0xB9]); code.AddRange(BitConverter.GetBytes((long)swapSizeSlot));
                code.AddRange([0x89, 0x01, 0x89, 0x51, 0x04]);
                // D3D11_VIEWPORT at [rsp+0x20]: {0, 0, (float)W, (float)H, 0.0f, 1.0f}
                code.AddRange([0x0F, 0x57, 0xC0]);                         // xorps xmm0, xmm0
                code.AddRange([0x66, 0x0F, 0xD6, 0x44, 0x24, 0x20]);       // movq [rsp+0x20], xmm0
                code.AddRange([0xF3, 0x0F, 0x2A, 0xC0]);                   // cvtsi2ss xmm0, eax
                code.AddRange([0xF3, 0x0F, 0x11, 0x44, 0x24, 0x28]);       // movss [rsp+0x28], xmm0
                code.AddRange([0xF3, 0x0F, 0x2A, 0xC2]);                   // cvtsi2ss xmm0, edx
                code.AddRange([0xF3, 0x0F, 0x11, 0x44, 0x24, 0x2C]);       // movss [rsp+0x2C], xmm0
                code.AddRange([0xC7, 0x44, 0x24, 0x30, 0x00, 0x00, 0x00, 0x00]); // MinDepth = 0.0f
                code.AddRange([0xC7, 0x44, 0x24, 0x34, 0x00, 0x00, 0x80, 0x3F]); // MaxDepth = 1.0f
                // g_ctx->RSSetViewports(1, &vp): mov rax, gCtxPtrAddr; mov rcx, [rax]; mov edx, 1; lea r8, [rsp+0x20]; mov rax, [rcx]; call [rax+0x160]
                code.AddRange([0x48, 0xB8]); code.AddRange(BitConverter.GetBytes(gCtxPtrAddr));
                code.AddRange([0x48, 0x8B, 0x08, 0xBA, 0x01, 0x00, 0x00, 0x00, 0x4C, 0x8D, 0x44, 0x24, 0x20, 0x48, 0x8B, 0x01, 0xFF, 0x90, 0x60, 0x01, 0x00, 0x00]);
                // g_ctx->GSSetShader(NULL, NULL, 0) (+0xB8), HSSetShader (+0x1E0), DSSetShader (+0x200)
                code.AddRange([0x48, 0xB8]); code.AddRange(BitConverter.GetBytes(gCtxPtrAddr));
                code.AddRange([0x48, 0x8B, 0x08, 0x33, 0xD2, 0x45, 0x33, 0xC0, 0x45, 0x33, 0xC9, 0x48, 0x8B, 0x01, 0xFF, 0x90, 0xB8, 0x00, 0x00, 0x00]);
                code.AddRange([0x48, 0xB8]); code.AddRange(BitConverter.GetBytes(gCtxPtrAddr));
                code.AddRange([0x48, 0x8B, 0x08, 0x33, 0xD2, 0x45, 0x33, 0xC0, 0x45, 0x33, 0xC9, 0x48, 0x8B, 0x01, 0xFF, 0x90, 0xE0, 0x01, 0x00, 0x00]);
                code.AddRange([0x48, 0xB8]); code.AddRange(BitConverter.GetBytes(gCtxPtrAddr));
                code.AddRange([0x48, 0x8B, 0x08, 0x33, 0xD2, 0x45, 0x33, 0xC0, 0x45, 0x33, 0xC9, 0x48, 0x8B, 0x01, 0xFF, 0x90, 0x00, 0x02, 0x00, 0x00]);

                int doneOff = code.Count;
                code.AddRange([0x48, 0x81, 0xC4, 0x98, 0x00, 0x00, 0x00, 0xC3]);

                var arr = code.ToArray();
                foreach (int pos in fixups)
                    Buffer.BlockCopy(BitConverter.GetBytes(doneOff - (pos + 4)), 0, arr, pos, 4);

                _memory.WriteBytes(cave, arr);
                var call5 = new byte[5];
                call5[0] = 0xE8;
                Buffer.BlockCopy(BitConverter.GetBytes((int)(cave - (hookAddr + 5))), 0, call5, 1, 4);
                _memory.WriteBytes(hookAddr, call5, protect: true);
                _ds2ViewportCave = cave;
            }
        }
        else if (orig.Length == 5 && orig[0] == 0xE8)
        {
            // Already hooked from a prior session; recover swapSizeSlot from existing cave
            nint existingCave = hookAddr + 5 + BitConverter.ToInt32(orig, 1);
            if (existingCave >= 0x10000) swapSizeSlot = existingCave + 0x1E0;
        }

        // Hook DrawScholar+0x4E44 (7 bytes: 48 89 05 FD F2 03 00 = mov [g_dsv], rax) to ignore non-fullscreen DSVs
        if (_ds2DsvFilterCave == 0 && swapSizeSlot != 0)
        {
            nint dsvHook = dllBase + 0x4E44;
            var dsvOrig = _memory.ReadBytes(dsvHook, 7);
            if (dsvOrig.Length == 7 && dsvOrig[0] == 0x48 && dsvOrig[1] == 0x89 && dsvOrig[2] == 0x05 &&
                dsvOrig[3] == 0xFD && dsvOrig[4] == 0xF2 && dsvOrig[5] == 0x03 && dsvOrig[6] == 0x00)
            {
                nint fCave = _memory.AllocateNear(dsvHook, 0x140);
                if (fCave != 0)
                {
                    long gDsvAddr = (long)dllBase + 0x44148;
                    var fc = new List<byte>(160);
                    var skipFixups = new List<int>();
                    var storeFixups = new List<int>();

                    // sub rsp, 0x80 (16-byte aligned for D3D11 calls: shadow [0..1F], savedDsv [20], pRes [28], D3D11_TEXTURE2D_DESC [30..67])
                    fc.AddRange([0x48, 0x81, 0xEC, 0x80, 0x00, 0x00, 0x00]);
                    // mov [rsp+0x20], rax; test rax, rax; jz skip
                    fc.AddRange([0x48, 0x89, 0x44, 0x24, 0x20, 0x48, 0x85, 0xC0, 0x0F, 0x84]); skipFixups.Add(fc.Count); fc.AddRange([0, 0, 0, 0]);
                    // mov rcx, swapSizeSlot; mov edx, [rcx]; test edx, edx; jz store
                    fc.AddRange([0x48, 0xB9]); fc.AddRange(BitConverter.GetBytes((long)swapSizeSlot));
                    fc.AddRange([0x8B, 0x11, 0x85, 0xD2, 0x0F, 0x84]); storeFixups.Add(fc.Count); fc.AddRange([0, 0, 0, 0]);
                    // dsv->GetResource(&pRes): mov qword [rsp+0x28], 0; mov rcx, rax; lea rdx, [rsp+0x28]; mov rax, [rcx]; call [rax+0x38]
                    fc.AddRange([0x48, 0xC7, 0x44, 0x24, 0x28, 0x00, 0x00, 0x00, 0x00]);
                    fc.AddRange([0x48, 0x89, 0xC1, 0x48, 0x8D, 0x54, 0x24, 0x28, 0x48, 0x8B, 0x01, 0xFF, 0x50, 0x38]);
                    // mov rcx, [rsp+0x28]; test rcx, rcx; jz skip
                    fc.AddRange([0x48, 0x8B, 0x4C, 0x24, 0x28, 0x48, 0x85, 0xC9, 0x0F, 0x84]); skipFixups.Add(fc.Count); fc.AddRange([0, 0, 0, 0]);
                    // res->GetDesc(&desc): lea rdx, [rsp+0x30]; mov rax, [rcx]; call [rax+0x50]
                    fc.AddRange([0x48, 0x8D, 0x54, 0x24, 0x30, 0x48, 0x8B, 0x01, 0xFF, 0x50, 0x50]);
                    // res->Release(): mov rcx, [rsp+0x28]; mov rax, [rcx]; call [rax+0x10]
                    fc.AddRange([0x48, 0x8B, 0x4C, 0x24, 0x28, 0x48, 0x8B, 0x01, 0xFF, 0x50, 0x10]);
                    // Compare desc.Width/Height ([rsp+0x30], [rsp+0x34]) with swapSizeSlot ([rcx], [rcx+4])
                    fc.AddRange([0x48, 0xB9]); fc.AddRange(BitConverter.GetBytes((long)swapSizeSlot));
                    fc.AddRange([0x8B, 0x44, 0x24, 0x30, 0x3B, 0x01, 0x0F, 0x85]); skipFixups.Add(fc.Count); fc.AddRange([0, 0, 0, 0]);
                    fc.AddRange([0x8B, 0x44, 0x24, 0x34, 0x3B, 0x41, 0x04, 0x0F, 0x85]); skipFixups.Add(fc.Count); fc.AddRange([0, 0, 0, 0]);

                    int storeOff = fc.Count;
                    // mov rax, [rsp+0x20]; mov rcx, gDsvAddr; mov [rcx], rax
                    fc.AddRange([0x48, 0x8B, 0x44, 0x24, 0x20]);
                    fc.AddRange([0x48, 0xB9]); fc.AddRange(BitConverter.GetBytes(gDsvAddr));
                    fc.AddRange([0x48, 0x89, 0x01]);

                    int skipOff = fc.Count;
                    // add rsp, 0x80; jmp dsvHook + 7
                    fc.AddRange([0x48, 0x81, 0xC4, 0x80, 0x00, 0x00, 0x00]);
                    int jmpBackPos = fc.Count;
                    fc.AddRange([0xE9, 0, 0, 0, 0]);

                    var farr = fc.ToArray();
                    foreach (int pos in storeFixups)
                        Buffer.BlockCopy(BitConverter.GetBytes(storeOff - (pos + 4)), 0, farr, pos, 4);
                    foreach (int pos in skipFixups)
                        Buffer.BlockCopy(BitConverter.GetBytes(skipOff - (pos + 4)), 0, farr, pos, 4);
                    PatchRel32(farr, fCave, jmpBackPos, 5, jmpBackPos + 1, dsvHook + 7);

                    _memory.WriteBytes(fCave, farr);
                    byte[] jmp7 = [0xE9, 0, 0, 0, 0, 0x90, 0x90];
                    Buffer.BlockCopy(BitConverter.GetBytes((int)(fCave - (dsvHook + 5))), 0, jmp7, 1, 4);
                    _memory.WriteBytes(dsvHook, jmp7, protect: true);
                    _ds2DsvFilterCave = fCave;
                }
            }
        }
    }

    private void InstallDs2DrawCrashGuard()
    {
        if (_ds2CrashGuardCave != 0) return;
        nint dllBase = _ds2DrawBase != 0 ? _ds2DrawBase : FindDs2DrawModuleBase();
        if (dllBase == 0)
        {
            Thread.Sleep(120);
            dllBase = FindDs2DrawModuleBase();
        }
        if (dllBase == 0) return;
        _ds2DrawBase = dllBase;

        // Guard RVA 0x1BA5 in DrawScholar.dll (mov r14, [rax+0x58]; test r14, r14; jz 0x1D72)
        // against non-pointer/misaligned values at [rax+0x58] that crash at 0x1BB2 (mov rax, [r14+0x20])
        nint hookAddr = dllBase + 0x1BA5;
        var orig = _memory.ReadBytes(hookAddr, 7);
        if (orig.Length != 7 || orig[0] != 0x4C || orig[1] != 0x8B || orig[2] != 0x70 || orig[3] != 0x58) return;

        nint cave = _memory.AllocateNear(hookAddr, 0x80);
        if (cave == 0) return;

        var code = new List<byte>(80);
        // mov r14, [rax+0x58]
        code.AddRange([0x4C, 0x8B, 0x70, 0x58]);
        // cmp r14, 0x10000; jb skip
        code.AddRange([0x49, 0x81, 0xFE, 0x00, 0x00, 0x01, 0x00, 0x72]);
        int jbSkip1 = code.Count; code.Add(0);
        // push rax; mov rax, 0x00007FFFFFFFFFFF; cmp rax, r14; pop rax; jb skip
        code.Add(0x50);
        code.AddRange([0x48, 0xB8, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x7F, 0x00, 0x00]);
        code.AddRange([0x4C, 0x39, 0xF0, 0x58, 0x72]);
        int jbSkip2 = code.Count; code.Add(0);
        // test r14, 7; jnz skip
        code.AddRange([0x49, 0xF7, 0xC6, 0x07, 0x00, 0x00, 0x00, 0x75]);
        int jnzSkip3 = code.Count; code.Add(0);
        // valid pointer: test r14, r14 (ZF=0); jmp hookAddr+7
        code.AddRange([0x4D, 0x85, 0xF6, 0xE9]);
        int jmpOkDisp = code.Count; code.AddRange([0, 0, 0, 0]);

        int skipPos = code.Count;
        // invalid pointer: xor eax, eax (ZF=1 -> takes jz 0x1D72 at hookAddr+7); jmp hookAddr+7
        code.AddRange([0x31, 0xC0, 0xE9]);
        int jmpSkipDisp = code.Count; code.AddRange([0, 0, 0, 0]);

        var arr = code.ToArray();
        arr[jbSkip1] = (byte)(skipPos - (jbSkip1 + 1));
        arr[jbSkip2] = (byte)(skipPos - (jbSkip2 + 1));
        arr[jnzSkip3] = (byte)(skipPos - (jnzSkip3 + 1));
        Buffer.BlockCopy(BitConverter.GetBytes((int)((hookAddr + 7) - (cave + jmpOkDisp + 4))), 0, arr, jmpOkDisp, 4);
        Buffer.BlockCopy(BitConverter.GetBytes((int)((hookAddr + 7) - (cave + jmpSkipDisp + 4))), 0, arr, jmpSkipDisp, 4);

        _memory.WriteBytes(cave, arr);
        var jmp7 = new byte[7];
        jmp7[0] = 0xE9;
        Buffer.BlockCopy(BitConverter.GetBytes((int)(cave - (hookAddr + 5))), 0, jmp7, 1, 4);
        jmp7[5] = 0x90; jmp7[6] = 0x90;
        _memory.WriteBytes(hookAddr, jmp7, protect: true);
        _ds2CrashGuardCave = cave;
    }

    private void RemoveDs2RagdollDistanceFilter()
    {
        if (_ds2DrawBase != 0 && _ds2RagdollDistCave != 0)
        {
            _memory.WriteBytes(_ds2DrawBase + 0x1039B, [0x41, 0x0F, 0x10, 0x4D, 0xC4, 0x0F, 0x11, 0x4D, 0x40], protect: true);
            Thread.Sleep(25);
            _memory.FreeMemory(_ds2RagdollDistCave);
            _ds2RagdollDistCave = 0;
        }
    }

    private void RemoveDs2RagdollFilters()
    {
        if (_ds2DrawBase != 0 && _ds2CrashGuardCave != 0)
        {
            _memory.WriteBytes(_ds2DrawBase + 0x1BA5, [0x4C, 0x8B, 0x70, 0x58, 0x4D, 0x85, 0xF6], protect: true);
            Thread.Sleep(25);
            _memory.FreeMemory(_ds2CrashGuardCave);
            _ds2CrashGuardCave = 0;
        }
        if (_ds2DrawBase != 0 && _ds2RagdollDistCave != 0)
        {
            _memory.WriteBytes(_ds2DrawBase + 0x1039B, [0x41, 0x0F, 0x10, 0x4D, 0xC4, 0x0F, 0x11, 0x4D, 0x40], protect: true);
            Thread.Sleep(25);
            _memory.FreeMemory(_ds2RagdollDistCave);
            _ds2RagdollDistCave = 0;
        }
        if (_ds2DrawBase != 0 && _ds2DsvFilterCave != 0)
        {
            _memory.WriteBytes(_ds2DrawBase + 0x4E44, [0x48, 0x89, 0x05, 0xFD, 0xF2, 0x03, 0x00], protect: true);
            Thread.Sleep(25);
            _memory.FreeMemory(_ds2DsvFilterCave);
            _ds2DsvFilterCave = 0;
        }
        if (_ds2DrawBase != 0 && _ds2ViewportCave != 0)
        {
            _memory.WriteBytes(_ds2DrawBase + 0x4F60, [0xE8, 0x2B, 0xEA, 0xFF, 0xFF], protect: true);
            Thread.Sleep(25);
            _memory.FreeMemory(_ds2ViewportCave);
            _ds2ViewportCave = 0;
        _ds2DsvFilterCave = 0;
        }
    }

    private static string ExtractDs2DrawDll()
    {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MeoTool");
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "DrawScholar_meo.dll");
        if (File.Exists(path) && new FileInfo(path).Length > 0x3B914)
        {
            var existing = File.ReadAllBytes(path);
            if (existing[0xFC2F] == 0xEB && existing[0x3B910] == 0x01) return path;
        }

        var asm = Assembly.GetExecutingAssembly();
        var resName = asm.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith("DrawScholar.dll", StringComparison.OrdinalIgnoreCase));
        if (resName == null) return string.Empty;

        using var stream = asm.GetManifestResourceStream(resName);
        if (stream == null) return string.Empty;
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        byte[] dllBytes = ms.ToArray();
        // Keep DepthEnable = 1 (reversed-Z GREATER) for Killplanes occlusion;
        // always bind g_depthState (RVA 0x102C2 -> raw 0xF6C2),
        // and skip CommonStates::DepthDefault override (RVA 0x1082F -> raw 0xFC2F)
        if (dllBytes.Length > 0xF6C4 && dllBytes[0xF6C2] == 0x74 && dllBytes[0xF6C3] == 0x1F)
        {
            dllBytes[0xF6C2] = 0x90;
            dllBytes[0xF6C3] = 0x90;
        }
        if (dllBytes.Length > 0xFC31 && dllBytes[0xFC2F] == 0x75 && dllBytes[0xFC30] == 0x26)
            dllBytes[0xFC2F] = 0xEB;
        try { File.WriteAllBytes(path, dllBytes); } catch { }
        return path;
    }

    private void SetDsrTaaBypass(bool bypass)
    {
        if (!_memory.IsAttached || _memory.ModuleSize != 0x319B000) return;
        nint pcOpt = _memory.FollowPointers(_memory.BaseAddress + 0x1C8A530, [0x68], true);
        if (pcOpt == 0) return;
        nint aaPtr = pcOpt + 0xF0;
        if (bypass)
        {
            int cur = _memory.Read<int>(aaPtr);
            if (cur == 3) // TAA breaks debug wireframe hitboxes during camera movement
            {
                _savedDsrAaMode ??= cur;
                _memory.Write(aaPtr, 2); // FXAA High
            }
        }
        else if (_savedDsrAaMode.HasValue)
        {
            _memory.Write(aaPtr, _savedDsrAaMode.Value);
            _savedDsrAaMode = null;
        }
    }

    private void EnsureDsrDebugDrawEnabled()
    {
        if (_dsrDrawHookInstalled || !_memory.IsAttached || _memory.ModuleSize != 0x319B000) return;

        nint b = _memory.BaseAddress;
        nint hgDrawBase = b + 0x1B68EC8;
        nint hookDraw = b + 0x2CEE84;
        nint hookHgCmd = b + 0x11BE7B5;
        nint fnSetTag = b + 0x11B3710;
        nint fnFinalize = b + 0x11B36B0;
        nint fnAlloc = b + 0xCC3E10;
        nint vtBegin = b + 0x160E5F0;
        nint vtEnd = b + 0x160DA40;
        nint vtPlan = b + 0x160EA80;

        if (_dsrDrawCave == 0)
        {
            _dsrDrawCave = _memory.AllocateNear(hookDraw, 1024);
            if (_dsrDrawCave == 0) return;
        }

        nint enableDrawCode = _dsrDrawCave;
        nint loadedDrawCode = _dsrDrawCave + 0x100;
        nint enableFlagAddr = _dsrDrawCave + 0x380;

        byte[] enableDrawBytes =
        [
            0x48, 0x8B, 0x05, 0, 0, 0, 0, 0x48, 0x8B, 0x40, 0x58, 0x8B, 0x58, 0x08, 0x41, 0x89,
            0xF0, 0xBA, 0x16, 0x00, 0x00, 0x00, 0x48, 0x89, 0xF9, 0xE8, 0, 0, 0, 0, 0x48, 0x8B,
            0x0F, 0x48, 0x83, 0xC1, 0x03, 0x48, 0x83, 0xE1, 0xFC, 0x48, 0x8D, 0x41, 0x04, 0x48, 0x89, 0x07,
            0xC7, 0x01, 0x05, 0x00, 0x01, 0x00, 0x48, 0x8B, 0x0F, 0x48, 0x83, 0xC1, 0x03, 0x48, 0x83, 0xE1,
            0xFC, 0x48, 0x8D, 0x41, 0x04, 0x48, 0x89, 0x07, 0x89, 0x19, 0x48, 0x89, 0xF9, 0xE8, 0, 0,
            0, 0, 0x41, 0x89, 0xF0, 0xBA, 0x16, 0x00, 0x00, 0x00, 0x48, 0x89, 0xF9, 0xE8, 0, 0,
            0, 0, 0x48, 0x8B, 0x0F, 0x48, 0x83, 0xC1, 0x03, 0x48, 0x83, 0xE1, 0xFC, 0x48, 0x8D, 0x41,
            0x04, 0x48, 0x89, 0x07, 0xC7, 0x01, 0x05, 0x00, 0x02, 0x00, 0x48, 0x89, 0xF9, 0xE8, 0, 0,
            0, 0, 0x41, 0x89, 0xF0, 0xBA, 0x16, 0x00, 0x00, 0x00, 0xE9, 0, 0, 0, 0
        ];
        PatchRel32(enableDrawBytes, enableDrawCode, 0x00, 7, 3, hgDrawBase);
        PatchRel32(enableDrawBytes, enableDrawCode, 0x19, 5, 0x1A, fnSetTag);
        PatchRel32(enableDrawBytes, enableDrawCode, 0x4D, 5, 0x4E, fnFinalize);
        PatchRel32(enableDrawBytes, enableDrawCode, 0x5D, 5, 0x5E, fnSetTag);
        PatchRel32(enableDrawBytes, enableDrawCode, 0x7D, 5, 0x7E, fnFinalize);
        PatchRel32(enableDrawBytes, enableDrawCode, 0x8A, 5, 0x8B, hookDraw + 8);
        _memory.WriteBytes(enableDrawCode, enableDrawBytes);

        _origDsrDrawHook ??= _memory.ReadBytes(hookDraw, 8);
        if (_origDsrDrawHook[0] != 0xE9)
        {
            byte[] jmp = [0xE9, 0, 0, 0, 0, 0x90, 0x90, 0x90];
            Buffer.BlockCopy(BitConverter.GetBytes((int)((long)enableDrawCode - ((long)hookDraw + 5))), 0, jmp, 1, 4);
            _memory.WriteBytes(hookDraw, jmp, protect: true);
        }
        _dsrDrawHookInstalled = true;

        if (!IsGameLoaded) return;

        byte[] loadedBytes =
        [
            0x80, 0x3D, 0, 0, 0, 0, 0x01, 0x0F, 0x85, 0x11, 0x02, 0x00, 0x00, 0xC6, 0x05, 0,
            0, 0, 0, 0x00, 0x50, 0x51, 0x52, 0x41, 0x50, 0x41, 0x51, 0x41, 0x52, 0x41, 0x53, 0x53,
            0x56, 0x57, 0x41, 0x54, 0x41, 0x55, 0x41, 0x56, 0x41, 0x57, 0x55, 0x48, 0x83, 0xEC, 0x60, 0x48,
            0x8B, 0x05, 0, 0, 0, 0, 0x48, 0x85, 0xC0, 0x0F, 0x84, 0xBD, 0x01, 0x00, 0x00, 0x48,
            0x8B, 0x58, 0x58, 0x48, 0x85, 0xDB, 0x0F, 0x84, 0xB0, 0x01, 0x00, 0x00, 0x44, 0x8B, 0x73, 0x08,
            0x48, 0x8B, 0x98, 0x38, 0x07, 0x00, 0x00, 0x48, 0x85, 0xDB, 0x0F, 0x84, 0x9C, 0x01, 0x00, 0x00,
            0x8B, 0x8B, 0xB8, 0x00, 0x00, 0x00, 0x48, 0x8B, 0x58, 0x08, 0x48, 0x85, 0xDB, 0x0F, 0x84, 0x89,
            0x01, 0x00, 0x00, 0x48, 0x8B, 0x1B, 0x48, 0x85, 0xDB, 0x0F, 0x84, 0x7D, 0x01, 0x00, 0x00, 0x48,
            0x8B, 0x5B, 0x68, 0x48, 0x85, 0xDB, 0x0F, 0x84, 0x70, 0x01, 0x00, 0x00, 0x48, 0x8B, 0x5B, 0x08,
            0x48, 0x85, 0xDB, 0x0F, 0x84, 0x63, 0x01, 0x00, 0x00, 0x4C, 0x8B, 0x23, 0x4D, 0x85, 0xE4, 0x0F,
            0x84, 0x57, 0x01, 0x00, 0x00, 0x48, 0x8B, 0x5B, 0x30, 0x48, 0x85, 0xDB, 0x0F, 0x84, 0x4A, 0x01,
            0x00, 0x00, 0x4C, 0x8B, 0x6B, 0x08, 0x4D, 0x85, 0xED, 0x0F, 0x84, 0x3D, 0x01, 0x00, 0x00, 0x0F,
            0xB7, 0xC9, 0x4D, 0x8B, 0x7C, 0xCD, 0x00, 0x4D, 0x85, 0xFF, 0x0F, 0x84, 0x2C, 0x01, 0x00, 0x00,
            0x49, 0x8B, 0x07, 0x48, 0xBB, 0, 0, 0, 0, 0, 0, 0, 0, 0x48, 0x39, 0xD8,
            0x0F, 0x85, 0x16, 0x01, 0x00, 0x00, 0x49, 0x8B, 0x77, 0x28, 0x49, 0x8B, 0x7F, 0x30, 0x49, 0x8B,
            0x5F, 0x38, 0x48, 0x8D, 0x47, 0x10, 0x48, 0x39, 0xD8, 0x0F, 0x87, 0xFD, 0x00, 0x00, 0x00, 0x48,
            0x89, 0xF8, 0x48, 0x29, 0xF0, 0x48, 0xC1, 0xE8, 0x03, 0x49, 0x89, 0xC5, 0x31, 0xC9, 0x67, 0x8D,
            0x51, 0x01, 0x44, 0x39, 0xEA, 0x0F, 0x8D, 0xE1, 0x00, 0x00, 0x00, 0x48, 0x8B, 0x04, 0xCE, 0x48,
            0x85, 0xC0, 0x74, 0x21, 0x81, 0x78, 0x08, 0x10, 0x00, 0x03, 0x00, 0x75, 0x18, 0x48, 0x8B, 0x04,
            0xD6, 0x48, 0x85, 0xC0, 0x74, 0x0F, 0x81, 0x78, 0x08, 0x05, 0x00, 0x02, 0x00, 0x75, 0x06, 0x67,
            0x8D, 0x69, 0x02, 0xEB, 0x04, 0xFF, 0xC1, 0xEB, 0xC5, 0x48, 0xC7, 0xC1, 0x18, 0x00, 0x00, 0x00,
            0x48, 0xC7, 0xC2, 0x08, 0x00, 0x00, 0x00, 0x4D, 0x89, 0xE0, 0xE8, 0, 0, 0, 0, 0x48,
            0x85, 0xC0, 0x0F, 0x84, 0x94, 0x00, 0x00, 0x00, 0x48, 0x89, 0xC3, 0x48, 0xC7, 0xC1, 0x10, 0x00,
            0x00, 0x00, 0x48, 0xC7, 0xC2, 0x08, 0x00, 0x00, 0x00, 0x4D, 0x89, 0xE0, 0xE8, 0, 0, 0,
            0, 0x48, 0x85, 0xC0, 0x74, 0x76, 0x49, 0x89, 0xC4, 0x48, 0x8D, 0x05, 0, 0, 0, 0,
            0x48, 0x89, 0x03, 0xC7, 0x43, 0x08, 0x05, 0x00, 0x01, 0x00, 0x44, 0x89, 0x73, 0x10, 0x48, 0x8D,
            0x05, 0, 0, 0, 0, 0x49, 0x89, 0x04, 0x24, 0x41, 0xC7, 0x44, 0x24, 0x08, 0x05, 0x00,
            0x02, 0x00, 0x4C, 0x8D, 0x04, 0xEE, 0x48, 0x89, 0xF8, 0x48, 0x89, 0xF9, 0x4C, 0x29, 0xC1, 0x48,
            0xC1, 0xE9, 0x03, 0xF7, 0xC1, 0x01, 0x00, 0x00, 0x00, 0x74, 0x0B, 0x48, 0x83, 0xE8, 0x08, 0x4C,
            0x8B, 0x08, 0x4C, 0x89, 0x48, 0x10, 0x4C, 0x39, 0xC0, 0x74, 0x0F, 0x48, 0x83, 0xE8, 0x10, 0x44,
            0x0F, 0x10, 0x38, 0x44, 0x0F, 0x11, 0x78, 0x10, 0xEB, 0xEC, 0x49, 0x89, 0x18, 0x4D, 0x89, 0x60,
            0x08, 0x49, 0x83, 0x47, 0x30, 0x10, 0x45, 0x0F, 0x57, 0xFF, 0xEB, 0x07, 0xC6, 0x05, 0, 0,
            0, 0, 0x01, 0x48, 0x83, 0xC4, 0x60, 0x5D, 0x41, 0x5F, 0x41, 0x5E, 0x41, 0x5D, 0x41, 0x5C,
            0x5F, 0x5E, 0x5B, 0x41, 0x5B, 0x41, 0x5A, 0x41, 0x59, 0x41, 0x58, 0x5A, 0x59, 0x58, 0x31, 0xF6,
            0x45, 0x31, 0xED, 0xE9, 0, 0, 0, 0
        ];
        PatchRel32(loadedBytes, loadedDrawCode, 0x00, 7, 0x02, enableFlagAddr);
        PatchRel32(loadedBytes, loadedDrawCode, 0x0D, 7, 0x0F, enableFlagAddr);
        PatchRel32(loadedBytes, loadedDrawCode, 0x2F, 7, 0x32, hgDrawBase);
        Buffer.BlockCopy(BitConverter.GetBytes((long)vtPlan), 0, loadedBytes, 0xD5, 8);
        PatchRel32(loadedBytes, loadedDrawCode, 0x15A, 5, 0x15B, fnAlloc);
        PatchRel32(loadedBytes, loadedDrawCode, 0x17C, 5, 0x17D, fnAlloc);
        PatchRel32(loadedBytes, loadedDrawCode, 0x189, 7, 0x18C, vtBegin);
        PatchRel32(loadedBytes, loadedDrawCode, 0x19E, 7, 0x1A1, vtEnd);
        PatchRel32(loadedBytes, loadedDrawCode, 0x1FC, 7, 0x1FE, enableFlagAddr);
        PatchRel32(loadedBytes, loadedDrawCode, 0x223, 5, 0x224, hookHgCmd + 5);

        _memory.Write(enableFlagAddr, (byte)1);
        _memory.WriteBytes(loadedDrawCode, loadedBytes);

        _origDsrHgCmdHook ??= _memory.ReadBytes(hookHgCmd, 5);
        if (_origDsrHgCmdHook[0] != 0xE9)
        {
            byte[] jmp2 = [0xE9, 0, 0, 0, 0];
            Buffer.BlockCopy(BitConverter.GetBytes((int)((long)loadedDrawCode - ((long)hookHgCmd + 5))), 0, jmp2, 1, 4);
            _memory.WriteBytes(hookHgCmd, jmp2, protect: true);

            _ = Task.Run(() =>
            {
                for (int i = 0; i < 40 && _memory.IsAttached && _dsrDrawHookInstalled; i++)
                {
                    if (_memory.Read<byte>(enableFlagAddr) == 0) break;
                    Thread.Sleep(25);
                }
                Thread.Sleep(50);
                if (_memory.IsAttached && _dsrDrawHookInstalled && _origDsrHgCmdHook != null)
                    _memory.WriteBytes(hookHgCmd, _origDsrHgCmdHook, protect: true);
            });
        }
    }

    private static void PatchRel32(byte[] buf, nint codeBase, int instrOff, int instrLen, int dispOff, nint target)
    {
        int rel = (int)((long)target - ((long)codeBase + instrOff + instrLen));
        Buffer.BlockCopy(BitConverter.GetBytes(rel), 0, buf, dispOff, 4);
    }

    private void UninstallDsrDebugDrawHooks()
    {
        if (!_dsrDrawHookInstalled) return;
        nint b = _memory.BaseAddress;
        if (_memory.IsAttached && _memory.ModuleSize == 0x319B000)
        {
            if (_origDsrDrawHook != null) _memory.WriteBytes(b + 0x2CEE84, _origDsrDrawHook, protect: true);
            if (_origDsrHgCmdHook != null) _memory.WriteBytes(b + 0x11BE7B5, _origDsrHgCmdHook, protect: true);
            Thread.Sleep(25);
        }
        if (_dsrDrawCave != 0)
        {
            _memory.FreeMemory(_dsrDrawCave);
            _dsrDrawCave = 0;
        }
        _dsrDrawHookInstalled = false;
    }

    public void ToggleHideMap(bool enable)
    {
        if (!_memory.IsAttached || !SupportsHideMap) return;
        _hideMapAutoEnabledByGeometry = false;
        IsHideMapEnabled = enable;
        ApplyHideMapMemory(enable);
        AppConfig.Current.GetGame(_profile.Id).SavedHideMap = enable;
        AppConfig.Current.Save();
        StateChanged?.Invoke();
    }

    private void ApplyHideMapMemory(bool enable)
    {
        if (_profile.IsDs2Engine)
        {
            if (_addresses.Ds2HideMapPatch != 0)
                _memory.WriteBytes(_addresses.Ds2HideMapPatch,
                    enable ? [0xE9, 0x87, 0x00, 0x00, 0x00, 0x90] : (_origDs2HideMap ?? [0x0F, 0x88, 0x86, 0x00, 0x00, 0x00]),
                    protect: true);
            return;
        }
        if (_addresses.GroupMask == 0 || _profile.HideMapOffsets.Length == 0) return;
        byte val = enable ? (byte)0 : (byte)1;
        foreach (int offset in _profile.HideMapOffsets)
            _memory.Write(_addresses.GroupMask + offset, val);
    }

    public void ToggleHideCharacters(bool enable)
    {
        if (!_memory.IsAttached || !SupportsGroupMask) return;
        IsHideCharactersEnabled = enable;
        ApplyHideCharactersMemory(enable);
        AppConfig.Current.GetGame(_profile.Id).SavedHideCharacters = enable;
        AppConfig.Current.Save();
        StateChanged?.Invoke();
    }

    public void ToggleHideSfx(bool enable)
    {
        if (!_memory.IsAttached || !SupportsHideSfx) return;
        IsHideSfxEnabled = enable;
        ApplyHideSfxMemory(enable);
        AppConfig.Current.GetGame(_profile.Id).SavedHideSfx = enable;
        AppConfig.Current.Save();
        StateChanged?.Invoke();
    }

    private void ApplyHideSfxMemory(bool enable)
    {
        if (!_memory.IsAttached) return;
        if (_profile.IsDs2Engine)
        {
            if (_addresses.FieldArea == 0) return;
            nint sfxMgr = _memory.FollowPointer(_addresses.FieldArea, 0xBC8, true);
            if (sfxMgr >= 0x10000)
                _memory.Write(sfxMgr + 0x46, enable ? (byte)0 : (byte)1);
            return;
        }
        if (_profile.IsDesPortEngine)
        {
            byte v = enable ? (byte)0 : (byte)1;
            if (_profile.DesShowParticleRva != 0)
                _memory.Write(_memory.BaseAddress + _profile.DesShowParticleRva, v);
            if (_profile.DesShowParticleModelsRva != 0)
                _memory.Write(_memory.BaseAddress + _profile.DesShowParticleModelsRva, v);
        }
        if (_addresses.GroupMask == 0 || _profile.HideSfxOffset < 0) return;
        _memory.Write(_addresses.GroupMask + _profile.HideSfxOffset, enable ? (byte)0 : (byte)1);
    }

    public void ToggleHideObjects(bool enable)
    {
        if (!_memory.IsAttached || !SupportsHideObjects) return;
        IsHideObjectsEnabled = enable;
        ApplyHideObjectsMemory(enable);
        AppConfig.Current.GetGame(_profile.Id).SavedHideObjects = enable;
        AppConfig.Current.Save();
        StateChanged?.Invoke();
    }

    private void ApplyHideObjectsMemory(bool enable)
    {
        if (!_memory.IsAttached || _addresses.GroupMask == 0 || _profile.HideObjectsOffset < 0) return;
        _memory.Write(_addresses.GroupMask + _profile.HideObjectsOffset, enable ? (byte)0 : (byte)1);
    }

    public void ToggleHideGrass(bool enable)
    {
        if (!_memory.IsAttached || !SupportsHideGrass) return;
        IsHideGrassEnabled = enable;
        ApplyHideGrassMemory(enable);
        AppConfig.Current.GetGame(_profile.Id).SavedHideGrass = enable;
        AppConfig.Current.Save();
        StateChanged?.Invoke();
    }

    private void ApplyHideGrassMemory(bool enable)
    {
        if (!_memory.IsAttached || _addresses.GroupMask == 0 || _profile.HideGrassOffsets.Length == 0) return;
        byte val = enable ? (byte)0 : (byte)1;
        foreach (int offset in _profile.HideGrassOffsets)
            _memory.Write(_addresses.GroupMask + offset, val);
    }

    public void ToggleHideExtraObjects(bool enable)
    {
        if (!_memory.IsAttached || !SupportsHideExtraObjects) return;
        IsHideExtraObjectsEnabled = enable;
        ApplyHideExtraObjectsMemory(enable);
        AppConfig.Current.GetGame(_profile.Id).SavedHideExtraObjects = enable;
        AppConfig.Current.Save();
        StateChanged?.Invoke();
    }

    private void ApplyHideExtraObjectsMemory(bool enable)
    {
        if (!_memory.IsAttached || _addresses.GroupMask == 0 || _profile.HideExtraObjectsOffsets.Length == 0) return;
        byte val = enable ? (byte)0 : (byte)1;
        foreach (int offset in _profile.HideExtraObjectsOffsets)
            _memory.Write(_addresses.GroupMask + offset, val);
    }

    public void ToggleBorderlessWindow(bool enable)
    {
        if (!SupportsBorderlessWindow) return;
        IsBorderlessWindowEnabled = enable;
        AppConfig.Current.GetGame(_profile.Id).SavedBorderlessWindow = enable;
        AppConfig.Current.Save();
        if (_memory.IsAttached)
            BorderlessWindowHelper.Apply(_memory.ProcessId, enable);
        StateChanged?.Invoke();
    }

    public void UpdateFov(float fovDegrees)
    {
        if (!_memory.IsAttached) return;
        SetTargetFovAnimated(fovDegrees);
    }

    public void AdjustFov(float deltaDegrees, bool save = true)
    {
        var cfg = AppConfig.Current.GetGame(_profile.Id);
        float cur = cfg.FovValue > 0f ? cfg.FovValue : _profile.DefaultFov;
        float next = Compat.Clamp(cur + deltaDegrees, 15f, 125f);
        cfg.FovValue = next;
        if (save) AppConfig.Current.Save();
        if (_memory.IsAttached)
            SetTargetFovAnimated(next);
        StateChanged?.Invoke();
    }

    public void ResetFov()
    {
        var cfg = AppConfig.Current.GetGame(_profile.Id);
        cfg.FovValue = 0f;
        AppConfig.Current.Save();
        if (_memory.IsAttached)
            SetTargetFovAnimated(_profile.DefaultFov);
        StateChanged?.Invoke();
    }

    private void SetTargetFovAnimated(float fovDegrees)
    {
        var cfg = AppConfig.Current.GetGame(_profile.Id);
        float defaultFov = _profile.DefaultFov;
        bool isDefault = fovDegrees <= 0f || MathF.Abs(fovDegrees - defaultFov) < 0.05f;
        float target = Compat.Clamp(isDefault ? defaultFov : fovDegrees, 15f, 130f);

        if (cfg.CamFovSmoothing <= 0.001f)
        {
            _currentFov = target;
            _targetFov = target;
            ApplyFovMemory(isDefault ? 0f : target);
            return;
        }

        if (_currentFov <= 1f) _currentFov = defaultFov;
        _targetFov = target;

        if (Interlocked.CompareExchange(ref _fovAnimRunning, 1, 0) != 0)
            return;

        Task.Run(() =>
        {
            var sw = Stopwatch.StartNew();
            double last = sw.Elapsed.TotalSeconds;
            try
            {
                while (_memory.IsAttached)
                {
                    double now = sw.Elapsed.TotalSeconds;
                    float dt = Compat.Clamp((float)(now - last), 0.001f, 0.05f);
                    last = now;

                    var curCfg = AppConfig.Current.GetGame(_profile.Id);
                    float tgt = _targetFov;
                    float s = Compat.Clamp(curCfg.CamFovSmoothing, 0f, 0.96f);
                    if (s <= 0.001f)
                    {
                        _currentFov = tgt;
                        bool backToDefault = curCfg.FovValue <= 0f && MathF.Abs(tgt - _profile.DefaultFov) < 0.05f;
                        ApplyFovMemory(backToDefault ? 0f : tgt);
                        break;
                    }

                    float rate = (1f - s) * 28f + 0.5f;
                    float alpha = 1f - MathF.Exp(-rate * dt);
                    _currentFov += (tgt - _currentFov) * alpha;

                    if (MathF.Abs(_currentFov - tgt) < 0.03f)
                    {
                        _currentFov = tgt;
                        bool backToDefault = curCfg.FovValue <= 0f && MathF.Abs(tgt - _profile.DefaultFov) < 0.05f;
                        ApplyFovMemory(backToDefault ? 0f : tgt);
                        if (MathF.Abs(_targetFov - tgt) < 0.01f) break;
                    }
                    else
                    {
                        ApplyFovMemory(_currentFov);
                    }

                    Thread.Sleep(4);
                }
            }
            catch { }
            finally
            {
                Interlocked.Exchange(ref _fovAnimRunning, 0);
            }
        });
    }

    public void StepSingleFrame()
    {
        if (!IsGameLoaded) return;
        if (!IsFreezeWorldEnabled)
        {
            ToggleFreezeWorld(true);
            return;
        }
        if (Interlocked.CompareExchange(ref _frameStepping, 1, 0) != 0) return;
        _ = Task.Run(() =>
        {
            try
            {
                ToggleFreezeWorld(false);
                Thread.Sleep(16);
                if (_memory.IsAttached && IsGameLoaded)
                    ToggleFreezeWorld(true);
            }
            finally
            {
                Interlocked.Exchange(ref _frameStepping, 0);
            }
        });
    }

    public bool SaveCameraSlot(int slot)
    {
        if (!IsFreeCamEnabled) return false;
        var kf = _input.CaptureCurrentKeyframe();
        if (!kf.HasValue) return false;
        _input.PathEngine.SaveSlot(slot, kf.Value);
        StateChanged?.Invoke();
        return true;
    }

    public bool RestoreCameraSlot(int slot)
    {
        if (!IsFreeCamEnabled) return false;
        var kf = _input.PathEngine.GetSlot(slot);
        if (!kf.HasValue) return false;
        _input.PathEngine.Stop();
        _input.RestoreKeyframe(kf.Value);
        StateChanged?.Invoke();
        return true;
    }

    public bool AddPathNode()
    {
        if (!IsFreeCamEnabled) return false;
        var kf = _input.CaptureCurrentKeyframe();
        if (!kf.HasValue) return false;
        _input.PathEngine.AddNode(kf.Value);
        StateChanged?.Invoke();
        return true;
    }

    public void RemoveLastPathNode()
    {
        _input.PathEngine.RemoveLastNode();
        StateChanged?.Invoke();
    }

    public void ClearPathNodes()
    {
        _input.PathEngine.ClearNodes();
        StateChanged?.Invoke();
    }

    public void TogglePathPlayback()
    {
        if (!IsFreeCamEnabled) return;
        if (_input.PathEngine.IsPlaying)
        {
            _input.PathEngine.Stop();
            var savedFov = AppConfig.Current.GetGame(_profile.Id).FovValue;
            ApplyFovMemory(savedFov);
        }
        else
        {
            _input.PathEngine.Start();
        }
        StateChanged?.Invoke();
    }

    public void ToggleHideHud(bool enable)
    {
        if (!_memory.IsAttached || !SupportsHideHud) return;
        IsHideHudEnabled = enable;
        ApplyHideHudMemory(enable);
        AppConfig.Current.GetGame(_profile.Id).SavedHideHud = enable;
        AppConfig.Current.Save();
        StateChanged?.Invoke();
    }

    private void ApplyHideHudMemory(bool enable)
    {
        if (_profile.IsDs2Engine)
        {
            nint ds2Opts = _memory.FollowPointers(_addresses.WorldChrMan, [0xA8, 0xC8], true);
            if (ds2Opts == 0) return;
            nint ds2HudAddr = ds2Opts + 0x12; // DS2 Game Options -> HUD (0 = Auto, 1 = On, 2 = Off; checked at 0x507441)
            if (enable)
            {
                if (!DetectDs2LightingEngine() && FindDs2DrawModuleBase() != 0)
                    InstallDs2ViewportFix();
                byte cur = _memory.Read<byte>(ds2HudAddr);
                if (cur != 2) _savedHudType ??= cur;
                _memory.Write(ds2HudAddr, (byte)2);
            }
            else
            {
                _memory.Write(ds2HudAddr, _savedHudType ?? (byte)1);
                _savedHudType = null;
            }
            return;
        }
        if (_profile.HideHudPatch != null && _addresses.HideHudPatchAddr != 0)
        {
            ApplyCodePatch(_addresses.HideHudPatchAddr, _profile.HideHudPatch, enable);
            return;
        }
        if (_profile.IsBbPortEngine && _profile.FixedCodeBase != 0)
        {
            // Keep Scaleform's 3840x2160 UI render pass active while HUD is hidden (BGColor alpha=1/255, imperceptible)
            // so bb-probe's UiComposition / FSR / DLSS / XeSS upscaler still triggers every frame.
            nint bgColorAddr = (nint)((long)_profile.FixedCodeBase + 0x0DCEEF);
            byte[] orig = [0x8B, 0x83, 0xCC, 0x00, 0x00, 0x00]; // mov eax, [rbx+0xCC]
            byte[] patch = [0xB8, 0x00, 0x00, 0x00, 0x01, 0x90]; // mov eax, 0x01000000; nop
            if (_memory.TryReadBytes(bgColorAddr, 6, out var curBytes) &&
                (curBytes.SequenceEqual(orig) || curBytes.SequenceEqual(patch)))
            {
                _memory.WriteBytes(bgColorAddr, enable ? patch : orig, protect: true);
            }
        }
        if (_addresses.GameDataMan == 0) return;
        nint opts = _memory.FollowPointers(_addresses.GameDataMan, [_profile.GameDataOptionsOffset], true);
        if (opts == 0) return;
        nint hudAddr = opts + _profile.OptionsHudTypeOffset;
        if (enable)
        {
            byte cur = _memory.Read<byte>(hudAddr);
            if (cur != 0) _savedHudType ??= cur;
            _memory.Write(hudAddr, (byte)0); // 0 = Off, 1 = On, 2 = Auto in Elden Ring
        }
        else
        {
            _memory.Write(hudAddr, _savedHudType ?? (byte)1);
            _savedHudType = null;
        }
    }

    private void ApplyCodePatch(nint addr, CodePatchSpec? spec, bool enable)
    {
        if (!_memory.IsAttached || addr == 0 || spec == null) return;
        _memory.WriteBytes(addr, enable ? spec.PatchBytes : spec.OriginalBytes, protect: true);
    }

    private bool? _savedAllowMoveBeforeAuto;

    private void SetAutoAllowPlayerMove(bool desiredAllowMove)
    {
        _savedAllowMoveBeforeAuto ??= IsAllowPlayerMovementEnabled;
        IsAllowPlayerMovementEnabled = desiredAllowMove;
        SyncAttachedPlayerInputMode();
    }

    private void RestoreAutoAllowPlayerMove()
    {
        if (!_savedAllowMoveBeforeAuto.HasValue) return;
        IsAllowPlayerMovementEnabled = _savedAllowMoveBeforeAuto.Value;
        _savedAllowMoveBeforeAuto = null;
        if (IsFreeCamEnabled && IsGameLoaded)
            SyncAttachedPlayerInputMode();
    }

    public void ToggleCamFollowPlayer(bool enable)
    {
        if (enable && !IsGameLoaded) return;
        if (enable && !IsFreeCamEnabled)
            ToggleFreeCam(true);
        if (enable && IsTargetCamEnabled)
        {
            IsTargetCamEnabled = false;
            _input.SetTargetCam(false, null);
        }

        IsCamFollowPlayerEnabled = enable;
        _input.SetCamFollowPlayer(enable);
        if (enable) SetAutoAllowPlayerMove(true);
        else if (!IsTargetCamEnabled) RestoreAutoAllowPlayerMove();
        else SyncAttachedPlayerInputMode();
        StateChanged?.Invoke();
    }

    public void ToggleCamLockAngle(bool enable)
    {
        IsCamLockAngleEnabled = enable;
        _input.SetCamLockAngle(enable);
        StateChanged?.Invoke();
    }

    public void ToggleCamLookAtTarget(bool enable)
    {
        if (enable && !IsGameLoaded) return;
        if (enable && !Target.IsTargetHookEnabled && Target.SupportsTargetHook)
            Target.ToggleTargetHook(true);

        IsCamLookAtTargetEnabled = enable;
        _input.SetCamLookAtTarget(enable, enable ? Target.GetLiveLockedTargetPosition : null);
        ApplyFreeCamLockHooks(enable && IsFreeCamEnabled);
        if (enable && IsFreeCamEnabled && !IsCamFollowPlayerEnabled && !IsTargetCamEnabled)
            SetAutoAllowPlayerMove(false);
        else if (!enable && !IsCamFollowPlayerEnabled && !IsTargetCamEnabled)
            RestoreAutoAllowPlayerMove();
        else if (IsFreeCamEnabled && _profile.IsBbPortEngine)
            SetPlayerInputBlock(!IsAllowPlayerMovementEnabled);
        StateChanged?.Invoke();
    }

    private void ApplyFreeCamLockHooks(bool enable)
    {
        ApplyDs2FreeCamLockMemory(enable);
        ApplyDs3FreeCamLockMemory(enable);
        ApplyBbFreeCamLockMemory(enable);
        ApplySekiroFreeCamLockMemory(enable);
        ApplyNrFreeCamLockMemory(enable);
        ApplyErFreeCamLockMemory(enable);
        ApplyDsrFreeCamLockMemory(enable);
    }

    private nint _bbLockOriginCave;
    private bool _bbFreeCamLockPatched;

    private void ApplyBbFreeCamLockMemory(bool enable)
    {
        if (!_profile.IsBbPortEngine || !_memory.IsAttached) return;
        nint originHook = _addresses.BbLockOriginHook;
        nint ltmPtr = _addresses.LockTgtMan;
        if (originHook == 0 || ltmPtr == 0) return;

        nint ltm = _memory.Read<nint>(ltmPtr);
        if (enable)
        {
            if (_bbFreeCamLockPatched) return;

            if (_bbLockOriginCave == 0)
            {
                nint cave = _memory.AllocateNear(originHook, 128);
                if (cave != 0)
                {
                    // Hook at 0x188EFB0 (vmovaps [rbp-0x280], xmm1, 8 bytes):
                    // Override stack CamForward ([rbp-0x290]), CamPos ([rbp-0x320]), and PlayerPos ([rbp-0x280])
                    // from DebugCam ([[[FieldArea]+0x18]+0xD0] + 0x30 / + 0x40).
                    byte[] code =
                    [
                        0x50,                                     // 0x00: push rax
                        0x48, 0x83, 0xEC, 0x10,                   // 0x01: sub rsp, 0x10
                        0x0F, 0x11, 0x04, 0x24,                   // 0x05: movups [rsp], xmm0
                        0x48, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0,       // 0x09: movabs rax, fieldAreaAddr
                        0x48, 0x8B, 0x00,                         // 0x13: mov rax, [rax]
                        0x48, 0x85, 0xC0,                         // 0x16: test rax, rax
                        0x74, 0x40,                               // 0x19: jz fallback (0x5B)
                        0x48, 0x8B, 0x40, 0x18,                   // 0x1B: mov rax, [rax+0x18] (GameRend)
                        0x48, 0x85, 0xC0,                         // 0x1F: test rax, rax
                        0x74, 0x37,                               // 0x22: jz fallback (0x5B)
                        0x48, 0x8B, 0x80, 0xD0, 0x00, 0x00, 0x00, // 0x24: mov rax, [rax+0xD0] (DebugCam)
                        0x48, 0x85, 0xC0,                         // 0x2B: test rax, rax
                        0x74, 0x2B,                               // 0x2E: jz fallback (0x5B)
                        0x0F, 0x10, 0x40, 0x30,                   // 0x30: movups xmm0, [rax+0x30] (Forward)
                        0x0F, 0x11, 0x85, 0x70, 0xFD, 0xFF, 0xFF, // 0x34: movups [rbp-0x290], xmm0
                        0x0F, 0x10, 0x40, 0x40,                   // 0x3B: movups xmm0, [rax+0x40] (Pos)
                        0x0F, 0x11, 0x85, 0xE0, 0xFC, 0xFF, 0xFF, // 0x3F: movups [rbp-0x320], xmm0
                        0x0F, 0x11, 0x85, 0x80, 0xFD, 0xFF, 0xFF, // 0x46: movups [rbp-0x280], xmm0
                        0x0F, 0x10, 0x04, 0x24,                   // 0x4D: movups xmm0, [rsp]
                        0x48, 0x83, 0xC4, 0x10,                   // 0x51: add rsp, 0x10
                        0x58,                                     // 0x55: pop rax
                        0xE9, 0, 0, 0, 0,                         // 0x56: jmp originHook + 8
                        0x0F, 0x10, 0x04, 0x24,                   // 0x5B: fallback: movups xmm0, [rsp]
                        0x48, 0x83, 0xC4, 0x10,                   // 0x5F: add rsp, 0x10
                        0x58,                                     // 0x63: pop rax
                        0xC5, 0xF8, 0x29, 0x8D, 0x80, 0xFD, 0xFF, 0xFF, // 0x64: orig vmovaps [rbp-0x280], xmm1
                        0xE9, 0, 0, 0, 0                          // 0x6C: jmp originHook + 8
                    ];
                    Buffer.BlockCopy(BitConverter.GetBytes((long)_addresses.FieldArea), 0, code, 0x0B, 8);
                    PatchRel32(code, cave, 0x56, 5, 0x57, originHook + 8);
                    PatchRel32(code, cave, 0x6C, 5, 0x6D, originHook + 8);
                    _memory.WriteBytes(cave, code);
                    _bbLockOriginCave = cave;
                }
            }

            if (_bbLockOriginCave != 0)
            {
                byte[] jmp = [0xE9, 0, 0, 0, 0, 0x90, 0x90, 0x90];
                Buffer.BlockCopy(BitConverter.GetBytes((int)((long)_bbLockOriginCave - ((long)originHook + 5))), 0, jmp, 1, 4);
                _memory.WriteBytes(originHook, jmp, protect: true);
            }

            if (ltm >= 0x10000)
            {
                _memory.Write(ltm + 0x2918, 15.0f); // +15m bonus (2x lock range)
                _memory.Write(ltm + 0x2924, 44.0f); // 22m -> 44m break distance (2x)
            }
            _bbFreeCamLockPatched = true;
        }
        else if (_bbFreeCamLockPatched)
        {
            _memory.WriteBytes(originHook, [0xC5, 0xF8, 0x29, 0x8D, 0x80, 0xFD, 0xFF, 0xFF], protect: true);
            if (ltm >= 0x10000)
            {
                _memory.Write(ltm + 0x2918, 0.0f);
                _memory.Write(ltm + 0x2924, 22.0f);
            }
            _bbFreeCamLockPatched = false;
            Thread.Sleep(20);
            if (_bbLockOriginCave != 0) { _memory.FreeMemory(_bbLockOriginCave); _bbLockOriginCave = 0; }
        }
    }

    private nint _ds3LockOriginCave;
    private bool _ds3FreeCamLockPatched;
    private nint _sekiroLockOriginCave;
    private bool _sekiroFreeCamLockPatched;
    private nint _nrLockOriginCave;
    private bool _nrFreeCamLockPatched;
    private nint _erLockOriginCave;
    private bool _erFreeCamLockPatched;
    private nint _dsrLockOriginCave;
    private bool _dsrFreeCamLockPatched;
    private float[]? _savedDs3OmissionDists;

    private void ApplyDsrFreeCamLockMemory(bool enable)
    {
        if (_profile.Id != "dsr" || !_memory.IsAttached) return;
        nint originHook = _addresses.DsrLockOriginHook;
        nint ltmPtr = _addresses.LockedTargetHook; // DSR LockedTargetHook resolves LockTgtManImp
        if (originHook == 0 || ltmPtr == 0) return;

        nint ltm = _memory.Read<nint>(ltmPtr);
        if (enable)
        {
            if (_dsrFreeCamLockPatched) return;

            if (_dsrLockOriginCave == 0)
            {
                nint cave = _memory.AllocateNear(originHook, 128);
                if (cave != 0)
                {
                    // Copy full 4x4 matrix from DSR ActiveCam ([[FieldArea]+0x10]+0x10..0x4F) into
                    // LockTgtMan::Update's stack camera matrix [rbp-0x50..-0x11] and override PlayerEyePos (xmm15).
                    byte[] code =
                    [
                        0x48, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0, // 0x00: movabs rax, fieldAreaAddr (CameraMan)
                        0x48, 0x8B, 0x00,                   // 0x0A: mov rax, [rax]
                        0x48, 0x85, 0xC0,                   // 0x0D: test rax, rax
                        0x74, 0x29,                         // 0x10: jz fallback (0x3B)
                        0x48, 0x8B, 0x40, 0x10,             // 0x12: mov rax, [rax+0x10] (ActiveCam)
                        0x48, 0x85, 0xC0,                   // 0x16: test rax, rax
                        0x74, 0x20,                         // 0x19: jz fallback (0x3B)
                        0x0F, 0x10, 0x40, 0x10,             // 0x1B: movups xmm0, [rax+0x10] (Right)
                        0x0F, 0x11, 0x45, 0xB0,             // 0x1F: movups [rbp-0x50], xmm0
                        0x0F, 0x10, 0x40, 0x20,             // 0x23: movups xmm0, [rax+0x20] (Up)
                        0x0F, 0x11, 0x45, 0xC0,             // 0x27: movups [rbp-0x40], xmm0
                        0x0F, 0x10, 0x40, 0x30,             // 0x2B: movups xmm0, [rax+0x30] (Forward)
                        0x0F, 0x11, 0x45, 0xD0,             // 0x2F: movups [rbp-0x30], xmm0
                        0x0F, 0x10, 0x40, 0x40,             // 0x33: movups xmm0, [rax+0x40] (Pos)
                        0x0F, 0x11, 0x45, 0xE0,             // 0x37: movups [rbp-0x20], xmm0
                        0x0F, 0x28, 0x45, 0xE0,             // 0x3B: fallback: movaps xmm0, [rbp-0x20]
                        0x66, 0x0F, 0x7F, 0x45, 0x00,       // 0x3F: movdqa [rbp+0x00], xmm0
                        0x44, 0x0F, 0x28, 0xF8,             // 0x44: movaps xmm15, xmm0
                        0xE9, 0, 0, 0, 0                    // 0x48: jmp originHook + 9
                    ];
                    Buffer.BlockCopy(BitConverter.GetBytes((long)_addresses.FieldArea), 0, code, 2, 8);
                    PatchRel32(code, cave, 0x48, 5, 0x49, originHook + 9);
                    _memory.WriteBytes(cave, code);
                    _dsrLockOriginCave = cave;
                }
            }

            if (_dsrLockOriginCave != 0)
            {
                byte[] jmp = [0xE9, 0, 0, 0, 0, 0x90, 0x90, 0x90, 0x90];
                Buffer.BlockCopy(BitConverter.GetBytes((int)((long)_dsrLockOriginCave - ((long)originHook + 5))), 0, jmp, 1, 4);
                _memory.WriteBytes(originHook, jmp, protect: true);
            }

            if (ltm >= 0x10000)
            {
                _memory.Write(ltm + 0x1524, 15.0f); // +15m bonus (15m -> 30m, 2x)
                _memory.Write(ltm + 0x1550, 30.0f); // 15m -> 30m break distance (2x)
            }
            _dsrFreeCamLockPatched = true;
        }
        else if (_dsrFreeCamLockPatched)
        {
            _memory.WriteBytes(originHook, [0x0F, 0x28, 0x45, 0xE0, 0x66, 0x0F, 0x7F, 0x45, 0x00], protect: true);
            if (ltm >= 0x10000)
            {
                _memory.Write(ltm + 0x1524, 0.0f);
                _memory.Write(ltm + 0x1550, 15.0f);
            }
            _dsrFreeCamLockPatched = false;
            Thread.Sleep(20);
            if (_dsrLockOriginCave != 0) { _memory.FreeMemory(_dsrLockOriginCave); _dsrLockOriginCave = 0; }
        }
    }

    private void ApplyErFreeCamLockMemory(bool enable)
    {
        if (_profile.Id != "elden_ring" || !_memory.IsAttached) return;
        nint originHook = _addresses.ErLockOriginHook;
        nint ltmPtr = _addresses.LockTgtMan;
        if (originHook == 0 || ltmPtr == 0 || _addresses.FieldArea == 0) return;

        nint ltm = _memory.Read<nint>(ltmPtr);
        if (enable)
        {
            if (_erFreeCamLockPatched) return;

            if (_erLockOriginCave == 0)
            {
                nint cave = _memory.AllocateNear(originHook, 128);
                if (cave != 0)
                {
                    // Load DebugCam ([[[FieldArea]+0x20]+0xD0]) into rax and override PlayerPos regs/stack
                    // with DebugCam.Pos ([rax+0x40..0x4C]) so LockTgtMan::Update uses Free Cam matrix & origin.
                    byte[] code =
                    [
                        0x48, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0,       // 0x00: movabs rax, fieldAreaAddr
                        0x48, 0x8B, 0x00,                         // 0x0A: mov rax, [rax]
                        0x48, 0x85, 0xC0,                         // 0x0D: test rax, rax
                        0x74, 0x4A,                               // 0x10: jz fallback (0x5C)
                        0x48, 0x8B, 0x40, 0x20,                   // 0x12: mov rax, [rax+0x20] (GameRend)
                        0x48, 0x85, 0xC0,                         // 0x16: test rax, rax
                        0x74, 0x41,                               // 0x19: jz fallback (0x5C)
                        0x48, 0x8B, 0x80, 0xD0, 0x00, 0x00, 0x00, // 0x1B: mov rax, [rax+0xD0] (DebugCam)
                        0x48, 0x85, 0xC0,                         // 0x22: test rax, rax
                        0x74, 0x35,                               // 0x25: jz fallback (0x5C)
                        0xF3, 0x0F, 0x10, 0x78, 0x40,             // 0x27: movss xmm7, [rax+0x40]  (X)
                        0xF3, 0x0F, 0x11, 0x7C, 0x24, 0x60,       // 0x2C: movss [rsp+0x60], xmm7
                        0xF3, 0x0F, 0x10, 0x70, 0x44,             // 0x32: movss xmm6, [rax+0x44]  (Y)
                        0xF3, 0x0F, 0x11, 0x74, 0x24, 0x50,       // 0x37: movss [rsp+0x50], xmm6
                        0xF3, 0x44, 0x0F, 0x10, 0x60, 0x48,       // 0x3D: movss xmm12, [rax+0x48] (Z)
                        0xF3, 0x44, 0x0F, 0x11, 0x64, 0x24, 0x40, // 0x43: movss [rsp+0x40], xmm12
                        0xF3, 0x44, 0x0F, 0x10, 0x58, 0x4C,       // 0x4A: movss xmm11, [rax+0x4C] (W)
                        0xF3, 0x44, 0x0F, 0x11, 0x5C, 0x24, 0x70, // 0x50: movss [rsp+0x70], xmm11
                        0xE9, 0, 0, 0, 0,                         // 0x57: jmp originHook + 7
                        0x48, 0x8B, 0x86, 0x38, 0x28, 0x00, 0x00, // 0x5C: fallback: mov rax, [rsi+0x2838]
                        0xE9, 0, 0, 0, 0                          // 0x63: jmp originHook + 7
                    ];
                    Buffer.BlockCopy(BitConverter.GetBytes((long)_addresses.FieldArea), 0, code, 2, 8);
                    PatchRel32(code, cave, 0x57, 5, 0x58, originHook + 7);
                    PatchRel32(code, cave, 0x63, 5, 0x64, originHook + 7);
                    _memory.WriteBytes(cave, code);
                    _erLockOriginCave = cave;
                }
            }

            if (_erLockOriginCave != 0)
            {
                byte[] jmp = [0xE9, 0, 0, 0, 0, 0x90, 0x90];
                Buffer.BlockCopy(BitConverter.GetBytes((int)((long)_erLockOriginCave - ((long)originHook + 5))), 0, jmp, 1, 4);
                _memory.WriteBytes(originHook, jmp, protect: true);
            }

            if (ltm >= 0x10000)
            {
                _memory.Write(ltm + 0x2924, 15.0f); // +15m bonus (15m -> 30m, 2x)
                _memory.Write(ltm + 0x2960, 44.0f); // 22m -> 44m break distance (2x)
            }
            _erFreeCamLockPatched = true;
        }
        else if (_erFreeCamLockPatched)
        {
            _memory.WriteBytes(originHook, [0x48, 0x8B, 0x86, 0x38, 0x28, 0x00, 0x00], protect: true);
            if (ltm >= 0x10000)
            {
                _memory.Write(ltm + 0x2924, 0.0f);
                _memory.Write(ltm + 0x2960, 22.0f);
            }
            _erFreeCamLockPatched = false;
            Thread.Sleep(20);
            if (_erLockOriginCave != 0) { _memory.FreeMemory(_erLockOriginCave); _erLockOriginCave = 0; }
        }
    }

    private void ApplyNrFreeCamLockMemory(bool enable)
    {
        if (_profile.Id != "nightreign" || !_memory.IsAttached) return;
        nint originHook = _addresses.NrLockOriginHook;
        nint ltmPtr = _addresses.LockTgtMan;
        if (originHook == 0 || ltmPtr == 0 || _addresses.FieldArea == 0) return;

        nint ltm = _memory.Read<nint>(ltmPtr);
        if (enable)
        {
            if (_nrFreeCamLockPatched) return;

            if (_nrLockOriginCave == 0)
            {
                nint cave = _memory.AllocateNear(originHook, 128);
                if (cave != 0)
                {
                    // Load DebugCam ([[[FieldArea]+0x20]+0xB0]) into rax and override PlayerPos regs/stack
                    // with DebugCam.Pos ([rax+0x40..0x4C]) so LockTgtMan::Update uses Free Cam matrix & origin.
                    byte[] code =
                    [
                        0x48, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0,       // 0x00: movabs rax, fieldAreaAddr
                        0x48, 0x8B, 0x00,                         // 0x0A: mov rax, [rax]
                        0x48, 0x85, 0xC0,                         // 0x0D: test rax, rax
                        0x74, 0x45,                               // 0x10: jz fallback (0x57)
                        0x48, 0x8B, 0x40, 0x20,                   // 0x12: mov rax, [rax+0x20] (GameRend)
                        0x48, 0x85, 0xC0,                         // 0x16: test rax, rax
                        0x74, 0x3C,                               // 0x19: jz fallback (0x57)
                        0x48, 0x8B, 0x80, 0xB0, 0x00, 0x00, 0x00, // 0x1B: mov rax, [rax+0xB0] (DebugCam)
                        0x48, 0x85, 0xC0,                         // 0x22: test rax, rax
                        0x74, 0x30,                               // 0x25: jz fallback (0x57)
                        0xF3, 0x44, 0x0F, 0x10, 0x60, 0x40,       // 0x27: movss xmm12, [rax+0x40] (X)
                        0xF3, 0x44, 0x0F, 0x11, 0x64, 0x24, 0x7C, // 0x2D: movss [rsp+0x7C], xmm12
                        0xF3, 0x44, 0x0F, 0x10, 0x50, 0x44,       // 0x34: movss xmm10, [rax+0x44] (Y)
                        0xF3, 0x44, 0x0F, 0x11, 0x54, 0x24, 0x78, // 0x3A: movss [rsp+0x78], xmm10
                        0xF3, 0x0F, 0x10, 0x70, 0x48,             // 0x41: movss xmm6, [rax+0x48]  (Z)
                        0xF3, 0x0F, 0x11, 0x74, 0x24, 0x38,       // 0x46: movss [rsp+0x38], xmm6
                        0xF3, 0x44, 0x0F, 0x10, 0x40, 0x4C,       // 0x4C: movss xmm8, [rax+0x4C]  (W)
                        0xE9, 0, 0, 0, 0,                         // 0x52: jmp originHook + 7
                        0x49, 0x8B, 0x87, 0x38, 0x28, 0x00, 0x00, // 0x57: fallback: mov rax, [r15+0x2838]
                        0xE9, 0, 0, 0, 0                          // 0x5E: jmp originHook + 7
                    ];
                    Buffer.BlockCopy(BitConverter.GetBytes((long)_addresses.FieldArea), 0, code, 2, 8);
                    PatchRel32(code, cave, 0x52, 5, 0x53, originHook + 7);
                    PatchRel32(code, cave, 0x5E, 5, 0x5F, originHook + 7);
                    _memory.WriteBytes(cave, code);
                    _nrLockOriginCave = cave;
                }
            }

            if (_nrLockOriginCave != 0)
            {
                byte[] jmp = [0xE9, 0, 0, 0, 0, 0x90, 0x90];
                Buffer.BlockCopy(BitConverter.GetBytes((int)((long)_nrLockOriginCave - ((long)originHook + 5))), 0, jmp, 1, 4);
                _memory.WriteBytes(originHook, jmp, protect: true);
            }

            if (ltm >= 0x10000)
            {
                _memory.Write(ltm + 0x2928, 15.0f); // +15m bonus (15m -> 30m, 2x)
                _memory.Write(ltm + 0x2964, 44.0f); // 22m -> 44m break distance (2x)
            }
            _nrFreeCamLockPatched = true;
        }
        else if (_nrFreeCamLockPatched)
        {
            _memory.WriteBytes(originHook, [0x49, 0x8B, 0x87, 0x38, 0x28, 0x00, 0x00], protect: true);
            if (ltm >= 0x10000)
            {
                _memory.Write(ltm + 0x2928, 0.0f);
                _memory.Write(ltm + 0x2964, 22.0f);
            }
            _nrFreeCamLockPatched = false;
            Thread.Sleep(20);
            if (_nrLockOriginCave != 0) { _memory.FreeMemory(_nrLockOriginCave); _nrLockOriginCave = 0; }
        }
    }

    private void ApplySekiroFreeCamLockMemory(bool enable)
    {
        if (_profile.Id != "sekiro" || !_memory.IsAttached) return;
        nint originHook = _addresses.SekiroLockOriginHook;
        nint ltmPtr = _addresses.LockTgtMan;
        if (originHook == 0 || ltmPtr == 0 || _addresses.FieldArea == 0) return;

        nint ltm = _memory.Read<nint>(ltmPtr);
        if (enable)
        {
            if (_sekiroFreeCamLockPatched) return;

            if (_sekiroLockOriginCave == 0)
            {
                nint cave = _memory.AllocateNear(originHook, 128);
                if (cave != 0)
                {
                    // Load DebugCam Forward (+0x30) and Position (+0x40) from [[[FieldArea]+0x20]+0xE8]
                    // into LockTgtMan::Update's [rbp+0x80] (Fwd), [rbp-0x20] (CamPos), and [rbp-0x10]/xmm12 (PlayerEyePos).
                    byte[] code =
                    [
                        0x48, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0,       // 0x00: movabs rax, fieldAreaAddr
                        0x48, 0x8B, 0x00,                         // 0x0A: mov rax, [rax]
                        0x48, 0x85, 0xC0,                         // 0x0D: test rax, rax
                        0x74, 0x36,                               // 0x10: jz fallback (0x48)
                        0x48, 0x8B, 0x40, 0x20,                   // 0x12: mov rax, [rax+0x20] (GameRend)
                        0x48, 0x85, 0xC0,                         // 0x16: test rax, rax
                        0x74, 0x2D,                               // 0x19: jz fallback (0x48)
                        0x48, 0x8B, 0x80, 0xE8, 0x00, 0x00, 0x00, // 0x1B: mov rax, [rax+0xE8] (DebugCam)
                        0x48, 0x85, 0xC0,                         // 0x22: test rax, rax
                        0x74, 0x21,                               // 0x25: jz fallback (0x48)
                        0x0F, 0x10, 0x40, 0x30,                   // 0x27: movups xmm0, [rax+0x30] (DebugCam Forward)
                        0x0F, 0x29, 0x85, 0x80, 0x00, 0x00, 0x00, // 0x2B: movaps [rbp+0x80], xmm0
                        0x0F, 0x10, 0x78, 0x40,                   // 0x32: movups xmm7, [rax+0x40] (DebugCam Pos)
                        0x0F, 0x29, 0x7D, 0xE0,                   // 0x36: movaps [rbp-0x20], xmm7
                        0x44, 0x0F, 0x28, 0xE7,                   // 0x3A: movaps xmm12, xmm7
                        0x44, 0x0F, 0x29, 0x65, 0xF0,             // 0x3E: movaps [rbp-0x10], xmm12
                        0xE9, 0, 0, 0, 0,                         // 0x43: jmp originHook + 19
                        0x0F, 0x28, 0x47, 0x30,                   // 0x48: fallback: movaps xmm0, [rdi+0x30]
                        0x0F, 0x29, 0x85, 0x80, 0x00, 0x00, 0x00, // 0x4C: movaps [rbp+0x80], xmm0
                        0x0F, 0x28, 0x7F, 0x40,                   // 0x53: movaps xmm7, [rdi+0x40]
                        0x0F, 0x29, 0x7D, 0xE0,                   // 0x57: movaps [rbp-0x20], xmm7
                        0xE9, 0, 0, 0, 0                          // 0x5B: jmp originHook + 19
                    ];
                    Buffer.BlockCopy(BitConverter.GetBytes((long)_addresses.FieldArea), 0, code, 2, 8);
                    PatchRel32(code, cave, 0x43, 5, 0x44, originHook + 19);
                    PatchRel32(code, cave, 0x5B, 5, 0x5C, originHook + 19);
                    _memory.WriteBytes(cave, code);
                    _sekiroLockOriginCave = cave;
                }
            }

            if (_sekiroLockOriginCave != 0)
            {
                byte[] jmp = new byte[19];
                jmp[0] = 0xE9;
                Buffer.BlockCopy(BitConverter.GetBytes((int)((long)_sekiroLockOriginCave - ((long)originHook + 5))), 0, jmp, 1, 4);
                for (int i = 5; i < 19; i++) jmp[i] = 0x90;
                _memory.WriteBytes(originHook, jmp, protect: true);
            }

            if (ltm >= 0x10000)
                _memory.Write(ltm + 0x292C, 30.0f); // +30m bonus (30m -> 60m, 2x)
            _sekiroFreeCamLockPatched = true;
        }
        else if (_sekiroFreeCamLockPatched)
        {
            _memory.WriteBytes(originHook,
                [0x0F, 0x28, 0x47, 0x30, 0x0F, 0x29, 0x85, 0x80, 0x00, 0x00, 0x00, 0x0F, 0x28, 0x7F, 0x40, 0x0F, 0x29, 0x7D, 0xE0],
                protect: true);
            if (ltm >= 0x10000)
                _memory.Write(ltm + 0x292C, 0.0f);
            _sekiroFreeCamLockPatched = false;
            Thread.Sleep(20);
            if (_sekiroLockOriginCave != 0) { _memory.FreeMemory(_sekiroLockOriginCave); _sekiroLockOriginCave = 0; }
        }
    }

    private void ApplyDs3FreeCamOmissionFix(bool enable)
    {
        if (_profile.Id != "ds3" || !_memory.IsAttached || _addresses.WorldChrManDbg == 0) return;
        nint wcmd = _memory.Read<nint>(_addresses.WorldChrManDbg);
        if (wcmd < 0x10000) return;

        // WorldChrManDbg + 0x2C..0x44 holds 7 float Omission Lv2/Lv5 distance thresholds (meters)
        if (enable)
        {
            if (_savedDs3OmissionDists == null)
            {
                _savedDs3OmissionDists = new float[7];
                for (int i = 0; i < 7; i++)
                    _savedDs3OmissionDists[i] = _memory.Read<float>(wcmd + 0x2C + i * 4);
            }
            for (int i = 0; i < 7; i++)
                _memory.Write(wcmd + 0x2C + i * 4, 500.0f);
        }
        else if (_savedDs3OmissionDists != null)
        {
            for (int i = 0; i < 7; i++)
                _memory.Write(wcmd + 0x2C + i * 4, _savedDs3OmissionDists[i]);
            _savedDs3OmissionDists = null;
        }
    }

    private void ApplyDs3FreeCamLockMemory(bool enable)
    {
        if (_profile.Id != "ds3" || !_memory.IsAttached) return;
        nint originHook = _addresses.Ds3LockOriginHook;
        nint ltmPtr = _addresses.LockTgtMan;
        if (originHook == 0 || ltmPtr == 0) return;

        nint ltm = _memory.Read<nint>(ltmPtr);
        if (enable)
        {
            if (_ds3FreeCamLockPatched) return;

            if (_ds3LockOriginCave == 0)
            {
                nint cave = _memory.AllocateNear(originHook, 128);
                if (cave != 0)
                {
                    // Copy full 4x4 matrix (Right, Up, Forward, Pos) from DebugCam ([[[FieldArea]+0x18]+0xE8]+0x10..0x4F)
                    // into LockTgtMan::Update's stack camera matrix [rbp-0x30..+0x0F] and override PlayerPos [rbp-0x60].
                    byte[] code =
                    [
                        0x48, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0,       // 0x00: movabs rax, fieldAreaAddr
                        0x48, 0x8B, 0x00,                         // 0x0A: mov rax, [rax]
                        0x48, 0x85, 0xC0,                         // 0x0D: test rax, rax
                        0x74, 0x35,                               // 0x10: jz fallback (0x47)
                        0x48, 0x8B, 0x40, 0x18,                   // 0x12: mov rax, [rax+0x18] (GameRend)
                        0x48, 0x85, 0xC0,                         // 0x16: test rax, rax
                        0x74, 0x2C,                               // 0x19: jz fallback (0x47)
                        0x48, 0x8B, 0x80, 0xE8, 0x00, 0x00, 0x00, // 0x1B: mov rax, [rax+0xE8] (DebugCam)
                        0x48, 0x85, 0xC0,                         // 0x22: test rax, rax
                        0x74, 0x20,                               // 0x25: jz fallback (0x47)
                        0x0F, 0x10, 0x40, 0x10,                   // 0x27: movups xmm0, [rax+0x10] (Right)
                        0x0F, 0x11, 0x45, 0xD0,                   // 0x2B: movups [rbp-0x30], xmm0
                        0x0F, 0x10, 0x40, 0x20,                   // 0x2F: movups xmm0, [rax+0x20] (Up)
                        0x0F, 0x11, 0x45, 0xE0,                   // 0x33: movups [rbp-0x20], xmm0
                        0x0F, 0x10, 0x40, 0x30,                   // 0x37: movups xmm0, [rax+0x30] (Forward)
                        0x0F, 0x11, 0x45, 0xF0,                   // 0x3B: movups [rbp-0x10], xmm0
                        0x0F, 0x10, 0x40, 0x40,                   // 0x3F: movups xmm0, [rax+0x40] (Pos)
                        0x0F, 0x11, 0x45, 0x00,                   // 0x43: movups [rbp+0x00], xmm0
                        0x0F, 0x28, 0x45, 0x00,                   // 0x47: fallback: movaps xmm0, [rbp+0x00]
                        0x66, 0x0F, 0x7F, 0x45, 0x60,             // 0x4B: movdqa [rbp+0x60], xmm0
                        0x0F, 0x29, 0x45, 0xA0,                   // 0x50: movaps [rbp-0x60], xmm0
                        0xE9, 0, 0, 0, 0                          // 0x54: jmp originHook + 9
                    ];
                    Buffer.BlockCopy(BitConverter.GetBytes((long)_addresses.FieldArea), 0, code, 2, 8);
                    PatchRel32(code, cave, 0x54, 5, 0x55, originHook + 9);
                    _memory.WriteBytes(cave, code);
                    _ds3LockOriginCave = cave;
                }
            }

            if (_ds3LockOriginCave != 0)
            {
                byte[] jmp = [0xE9, 0, 0, 0, 0, 0x90, 0x90, 0x90, 0x90];
                Buffer.BlockCopy(BitConverter.GetBytes((int)((long)_ds3LockOriginCave - ((long)originHook + 5))), 0, jmp, 1, 4);
                _memory.WriteBytes(originHook, jmp, protect: true);
            }

            if (ltm >= 0x10000)
            {
                _memory.Write(ltm + 0x2914, 15.0f); // +15m bonus (15m -> 30m, 2x)
                _memory.Write(ltm + 0x294C, 44.0f); // 22m -> 44m break distance (2x)
            }
            _ds3FreeCamLockPatched = true;
        }
        else if (_ds3FreeCamLockPatched)
        {
            _memory.WriteBytes(originHook, [0x0F, 0x28, 0x45, 0x00, 0x66, 0x0F, 0x7F, 0x45, 0x60], protect: true);
            if (ltm >= 0x10000)
            {
                _memory.Write(ltm + 0x2914, 0.0f);
                _memory.Write(ltm + 0x294C, 22.0f);
            }
            _ds3FreeCamLockPatched = false;
            Thread.Sleep(20);
            if (_ds3LockOriginCave != 0) { _memory.FreeMemory(_ds3LockOriginCave); _ds3LockOriginCave = 0; }
        }
    }

    private nint _ds2LockOriginCave;
    private nint _ds2LockRangeCave;
    private bool _ds2FreeCamLockPatched;

    private void ApplyDs2FreeCamLockMemory(bool enable)
    {
        if (!_profile.IsDs2Engine || !_memory.IsAttached) return;
        nint originHook = _addresses.Ds2LockOriginHook;
        nint rangeHook = _addresses.Ds2LockRangeHook;
        nint evalBase = _addresses.Ds2LockEvalBase;
        if (originHook == 0 || rangeHook == 0 || evalBase == 0 || _addresses.FieldArea == 0) return;

        if (enable)
        {
            if (_ds2FreeCamLockPatched) return;

            // 1. TargetCtrl::Update originPos = WorldCam.Pos ([CameraManager + 0x1A0]) instead of PlayerCtrl->GetPos
            if (_ds2LockOriginCave == 0)
            {
                nint cave = _memory.AllocateNear(originHook, 128);
                if (cave != 0)
                {
                    byte[] code =
                    [
                        0x48, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0,       // 0x00: movabs rax, gmiPtrAddr
                        0x48, 0x8B, 0x00,                         // 0x0A: mov rax, [rax]
                        0x48, 0x85, 0xC0,                         // 0x0D: test rax, rax
                        0x74, 0x19,                               // 0x10: jz fallback (0x2B)
                        0x48, 0x8B, 0x40, 0x20,                   // 0x12: mov rax, [rax+0x20] (CameraManager)
                        0x48, 0x85, 0xC0,                         // 0x16: test rax, rax
                        0x74, 0x10,                               // 0x19: jz fallback (0x2B)
                        0x0F, 0x10, 0x80, 0xA0, 0x01, 0x00, 0x00, // 0x1B: movups xmm0, [rax+0x1A0] (WorldCam.Pos)
                        0x0F, 0x11, 0x45, 0x80,                   // 0x22: movups [rbp-0x80], xmm0
                        0xE9, 0, 0, 0, 0,                         // 0x26: jmp originHook + 6
                        0x49, 0x8B, 0x06,                         // 0x2B: fallback: mov rax, [r14]
                        0xFF, 0x90, 0x48, 0x01, 0x00, 0x00,       // 0x2E: call qword ptr [rax+0x148]
                        0xE9, 0, 0, 0, 0                          // 0x34: jmp originHook + 6
                    ];
                    Buffer.BlockCopy(BitConverter.GetBytes((long)_addresses.FieldArea), 0, code, 2, 8);
                    PatchRel32(code, cave, 0x26, 5, 0x27, originHook + 6);
                    PatchRel32(code, cave, 0x34, 5, 0x35, originHook + 6);
                    _memory.WriteBytes(cave, code);
                    _ds2LockOriginCave = cave;
                }
            }

            // 2. TargetCtrl::Update LockOnParam distances x2 ([r15+0x20], [r15+0x24], [r15+0x28])
            if (_ds2LockRangeCave == 0)
            {
                nint cave = _memory.AllocateNear(rangeHook, 128);
                if (cave != 0)
                {
                    byte[] code =
                    [
                        0x8B, 0x41, 0x1C,                         // mov eax, [rcx+0x1C]
                        0x41, 0x89, 0x47, 0x3C,                   // mov [r15+0x3C], eax
                        0xF3, 0x41, 0x0F, 0x10, 0x47, 0x20,       // movss xmm0, [r15+0x20]
                        0xF3, 0x0F, 0x58, 0xC0,                   // addss xmm0, xmm0
                        0xF3, 0x41, 0x0F, 0x11, 0x47, 0x20,       // movss [r15+0x20], xmm0
                        0xF3, 0x41, 0x0F, 0x10, 0x47, 0x24,       // movss xmm0, [r15+0x24]
                        0xF3, 0x0F, 0x58, 0xC0,                   // addss xmm0, xmm0
                        0xF3, 0x41, 0x0F, 0x11, 0x47, 0x24,       // movss [r15+0x24], xmm0
                        0xF3, 0x41, 0x0F, 0x10, 0x47, 0x28,       // movss xmm0, [r15+0x28]
                        0xF3, 0x0F, 0x58, 0xC0,                   // addss xmm0, xmm0
                        0xF3, 0x41, 0x0F, 0x11, 0x47, 0x28,       // movss [r15+0x28], xmm0
                        0xE9, 0, 0, 0, 0                          // jmp rangeHook + 7
                    ];
                    int jmpOff = code.Length - 5;
                    PatchRel32(code, cave, jmpOff, 5, jmpOff + 1, rangeHook + 7);
                    _memory.WriteBytes(cave, code);
                    _ds2LockRangeCave = cave;
                }
            }

            if (_ds2LockOriginCave != 0)
            {
                byte[] jmp1 = [0xE9, 0, 0, 0, 0, 0x90];
                Buffer.BlockCopy(BitConverter.GetBytes((int)((long)_ds2LockOriginCave - ((long)originHook + 5))), 0, jmp1, 1, 4);
                _memory.WriteBytes(originHook, jmp1, protect: true);
            }
            if (_ds2LockRangeCave != 0)
            {
                byte[] jmp2 = [0xE9, 0, 0, 0, 0, 0x90, 0x90];
                Buffer.BlockCopy(BitConverter.GetBytes((int)((long)_ds2LockRangeCave - ((long)rangeHook + 5))), 0, jmp2, 1, 4);
                _memory.WriteBytes(rangeHook, jmp2, protect: true);
            }

            // 3. TargetCtrl::EvaluateCandidates: xmm7 (EyePos) = xmm10 (CamPos), xmm8 (FootPos) = xmm10 (CamPos)
            _memory.WriteBytes(evalBase + 0x18, [0x41, 0x0F, 0x28, 0xFA, 0x90, 0x90], protect: true);
            _memory.WriteBytes(evalBase + 0x29, [0x90, 0x90, 0x90], protect: true);
            _memory.WriteBytes(evalBase + 0x54, [0x45, 0x0F, 0x28, 0xC2], protect: true);
            _ds2FreeCamLockPatched = true;
        }
        else if (_ds2FreeCamLockPatched)
        {
            _memory.WriteBytes(originHook, [0xFF, 0x90, 0x48, 0x01, 0x00, 0x00], protect: true);
            _memory.WriteBytes(rangeHook, [0x8B, 0x41, 0x1C, 0x41, 0x89, 0x47, 0x3C], protect: true);
            _memory.WriteBytes(evalBase + 0x18, [0xFF, 0x90, 0x40, 0x02, 0x00, 0x00], protect: true);
            _memory.WriteBytes(evalBase + 0x29, [0x0F, 0x28, 0x38], protect: true);
            _memory.WriteBytes(evalBase + 0x54, [0x44, 0x0F, 0x28, 0x00], protect: true);
            _ds2FreeCamLockPatched = false;
            Thread.Sleep(20);
            if (_ds2LockOriginCave != 0) { _memory.FreeMemory(_ds2LockOriginCave); _ds2LockOriginCave = 0; }
            if (_ds2LockRangeCave != 0) { _memory.FreeMemory(_ds2LockRangeCave); _ds2LockRangeCave = 0; }
        }
    }

    public void ToggleTargetCamDynamic(bool enable)
    {
        IsTargetCamDynamicEnabled = enable;
        if (!enable)
        {
            nint cur = Target.GetTargetPtr();
            if (cur != 0) _pinnedTargetCamPtr = cur;
        }
        StateChanged?.Invoke();
    }

    private Vector3? GetActiveTargetCamPos()
    {
        if (IsTargetCamDynamicEnabled)
            return Target.GetLiveLockedTargetPosition();
        return _pinnedTargetCamPtr != 0 ? Target.GetPositionForChr(_pinnedTargetCamPtr) : Target.GetTargetPosition();
    }

    public void ToggleTargetCam(bool enable)
    {
        if (enable && !IsGameLoaded) return;
        if (enable && Target.GetTargetPtr() == 0) return;
        if (enable && !IsFreeCamEnabled)
            ToggleFreeCam(true);
        if (enable && IsCamFollowPlayerEnabled)
        {
            IsCamFollowPlayerEnabled = false;
            _input.SetCamFollowPlayer(false);
        }

        if (enable)
            _pinnedTargetCamPtr = Target.GetTargetPtr();
        else
            _pinnedTargetCamPtr = 0;

        IsTargetCamEnabled = enable;
        _input.SetTargetCam(enable, enable ? GetActiveTargetCamPos : null, enable ? OnTargetCamDetachedChanged : null);
        StateChanged?.Invoke();
    }

    private void OnTargetCamDetachedChanged(bool detached)
    {
        if (!IsTargetCamEnabled || !IsFreeCamEnabled) return;
        StateChanged?.Invoke();
    }

    private void SyncAttachedPlayerInputMode()
    {
        if (!IsFreeCamEnabled) return;
        bool allowMove = IsAllowPlayerMovementEnabled;
        SetPlayerInputBlock(!allowMove);
        if (!_profile.IsDirectFollowCamFreeCam)
        {
            var camMode = _memory.FollowPointers(_addresses.FieldArea, _profile.GameRendOffset, _profile.CamModeOffset, false);
            if (camMode != 0)
                _memory.Write(camMode, allowMove ? _profile.FreeCamAllowMoveMode : _profile.FreeCamEnableMode);
        }
        _input.SetFreeCamCanControl(!allowMove);
        _input.SetAllowPlayerMove(allowMove);
    }

    public void ToggleUnlockFps(bool enable)
    {
        if (!SupportsUnlockFps) return;
        IsUnlockFpsEnabled = enable;
        if (_memory.IsAttached)
            ApplyUnlockFpsMemory(enable);
        AppConfig.Current.GetGame(_profile.Id).SavedUnlockFps = enable;
        AppConfig.Current.Save();
        StateChanged?.Invoke();
    }

    private void ApplyUnlockFpsMemory(bool enable)
    {
        if (!_memory.IsAttached) return;
        for (int i = 0; i < _addresses.UnlockFpsPatchAddrs.Length && i < _profile.UnlockFpsPatches.Length; i++)
            ApplyCodePatch(_addresses.UnlockFpsPatchAddrs[i], _profile.UnlockFpsPatches[i], enable);

        if (_profile.FlipperVsyncOffset >= 0 && _addresses.CSFlipperImp != 0)
        {
            var flipper = _memory.Read<nint>(_addresses.CSFlipperImp);
            if (flipper != 0)
                _memory.Write(flipper + _profile.FlipperVsyncOffset, enable ? (byte)0 : (byte)1);
        }
    }

    public void ToggleNoVignette(bool enable)
    {
        if (!SupportsVignette) return;
        IsNoVignetteEnabled = enable;
        if (_memory.IsAttached)
            ApplyCodePatch(_addresses.VignettePatchAddr, _profile.VignettePatch, enable);
        AppConfig.Current.GetGame(_profile.Id).SavedNoVignette = enable;
        AppConfig.Current.Save();
        StateChanged?.Invoke();
    }

    public void ToggleNoBlur(bool enable)
    {
        if (!SupportsNoBlur) return;
        IsNoBlurEnabled = enable;
        if (_memory.IsAttached)
            ApplyFreezeWorldPostProcess(IsFreezeWorldEnabled || Target.HasFrozenTargets);
        AppConfig.Current.GetGame(_profile.Id).SavedNoBlur = enable;
        AppConfig.Current.Save();
        StateChanged?.Invoke();
    }

    public void ToggleNoChromaticAberration(bool enable)
    {
        if (!SupportsChromaticAberration) return;
        IsNoChromaticAberrationEnabled = enable;
        if (_memory.IsAttached)
            ApplyChromaticAberrationMemory(enable);
        AppConfig.Current.GetGame(_profile.Id).SavedNoChromaticAberration = enable;
        AppConfig.Current.Save();
        StateChanged?.Invoke();
    }

    private void ApplyChromaticAberrationMemory(bool enable)
    {
        if (!_memory.IsAttached || _addresses.ChromaticAberrationPatchAddr == 0 || _profile.ChromaticAberrationPatch == null) return;
        var patch = _profile.ChromaticAberrationPatch.PatchBytes;
        if (enable)
        {
            _memory.WriteBytes(_addresses.ChromaticAberrationPatchAddr, patch, protect: true);
            if (_profile.ChromaticAberrationExtraOffset > 0)
                _memory.WriteBytes(_addresses.ChromaticAberrationPatchAddr + _profile.ChromaticAberrationExtraOffset, patch, protect: true);
        }
        else
        {
            var orig = _origCaBytes ?? (_profile.ChromaticAberrationPatch.OriginalBytes.Length > 0 ? _profile.ChromaticAberrationPatch.OriginalBytes : null);
            if (orig != null)
                _memory.WriteBytes(_addresses.ChromaticAberrationPatchAddr, orig, protect: true);
            if (_profile.ChromaticAberrationExtraOffset > 0 && _origCaExtraBytes != null)
                _memory.WriteBytes(_addresses.ChromaticAberrationPatchAddr + _profile.ChromaticAberrationExtraOffset, _origCaExtraBytes, protect: true);
        }
    }

    public void ToggleNoBlackBars(bool enable)
    {
        if (!SupportsNoBlackBars) return;
        IsNoBlackBarsEnabled = enable;
        if (_memory.IsAttached)
            ApplyCodePatch(_addresses.NoBlackBarsPatchAddr, _profile.NoBlackBarsPatch, enable);
        AppConfig.Current.GetGame(_profile.Id).SavedNoBlackBars = enable;
        AppConfig.Current.Save();
        StateChanged?.Invoke();
    }

    public void ToggleHigherLods(bool enable)
    {
        if (!SupportsHigherLods) return;
        IsHigherLodsEnabled = enable;
        AppConfig.Current.GetGame(_profile.Id).SavedHigherLods = enable;
        AppConfig.Current.Save();
        if (_memory.IsAttached)
            ApplyHigherLodsMemory(enable);
        StateChanged?.Invoke();
    }

    public void ToggleBlockModHotkeys(bool enable)
    {
        IsBlockModHotkeysEnabled = enable;
        if (_memory.IsAttached && SupportsBlockModHotkeys)
            ApplyBlockModHotkeysMemory(enable);
        AppConfig.Current.GetGame(_profile.Id).SavedBlockModHotkeys = enable;
        AppConfig.Current.Save();
        StateChanged?.Invoke();
    }

    private void ApplyBlockModHotkeysMemory(bool enable)
    {
        if (!_memory.IsAttached || !_profile.IsDs2Engine) return;
        if (_ds2LeKeyWriteAddr == 0)
        {
            try
            {
                string sysDir = Environment.SystemDirectory;
                nint dxgiBase = 0;
                int dxgiSize = 0;
                using var proc = Process.GetProcessById(_memory.ProcessId);
                foreach (ProcessModule m in proc.Modules)
                {
                    if (m.ModuleName.Equals("dxgi.dll", StringComparison.OrdinalIgnoreCase) &&
                        !string.IsNullOrEmpty(m.FileName) &&
                        !m.FileName.StartsWith(sysDir, StringComparison.OrdinalIgnoreCase))
                    {
                        dxgiBase = m.BaseAddress;
                        dxgiSize = m.ModuleMemorySize;
                        break;
                    }
                }
                if (dxgiBase == 0 || dxgiSize <= 0x1000) return;

                // Scan DS2LE dxgi.dll .text for HandleDs2LeHotkeys:
                // runtime->is_key_pressed(VK_F1=0x70): 48 8B 03 BA 70 00 00 00 48 8B CB FF 50 70
                // then walk back to the function prologue right after 0xCC padding (e.g. 0x121A20)
                int scanLen = Math.Min(dxgiSize, 0x500000);
                byte[] buf = _memory.ReadBytes(dxgiBase, scanLen);
                byte[] pat = [0x48, 0x8B, 0x03, 0xBA, 0x70, 0x00, 0x00, 0x00, 0x48, 0x8B, 0xCB, 0xFF, 0x50, 0x70];
                for (int i = 0x1000; i <= buf.Length - pat.Length; i++)
                {
                    bool ok = true;
                    for (int j = 0; j < pat.Length; j++)
                        if (buf[i + j] != pat[j]) { ok = false; break; }
                    if (ok)
                    {
                        int fnStart = i;
                        while (fnStart > 0x1000 && !(buf[fnStart - 1] == 0xCC && buf[fnStart - 2] == 0xCC) && (i - fnStart) < 0x200)
                            fnStart--;
                        if (fnStart > 0x1000 && buf[fnStart - 1] == 0xCC)
                        {
                            _ds2LeKeyWriteAddr = dxgiBase + fnStart;
                            var cur = _memory.ReadBytes(_ds2LeKeyWriteAddr, 1);
                            _origDs2LeKeyWrite = (cur.Length == 1 && cur[0] != 0xC3) ? cur : [0x48];
                            break;
                        }
                    }
                }
            }
            catch { }
        }
        if (_ds2LeKeyWriteAddr == 0) return;
        if (enable)
            _memory.WriteBytes(_ds2LeKeyWriteAddr, [0xC3], protect: true);
        else
            _memory.WriteBytes(_ds2LeKeyWriteAddr, _origDs2LeKeyWrite ?? [0x48], protect: true);
    }

    private void ApplyHigherLodsMemory(bool enable)
    {
        if (_profile.HigherLodsPatch != null)
            ApplyCodePatch(_addresses.HigherLodsPatchAddr, _profile.HigherLodsPatch, enable);

        if (_addresses.SoloParamRepository == 0) return;

        if (!enable)
        {
            foreach (var (addr, orig) in _savedLodParamRows)
                _memory.WriteBytes(addr, orig);
            _savedLodParamRows.Clear();
            return;
        }

        if (_savedLodParamRows.Count > 0) return; // Already applied

        const float lodMult = 10.0f;
        if (_profile.GrassLodParamIndex >= 0)
            ScaleParamTableFloats(_profile.GrassLodParamIndex, [0, 1, 2, 3, 4, 5], lodMult, 4000f);
        if (_profile.PartsDrawParamIndex >= 0)
            ScaleParamTableFloats(_profile.PartsDrawParamIndex, [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 13, 15, 17, 21, 22, 24, 26], lodMult, 9999f);
    }

    private void ScaleParamTableFloats(int tableIndex, int[] floatIndices, float multiplier, float maxVal)
    {
        nint repo = _memory.Read<nint>(_addresses.SoloParamRepository);
        if (repo == 0) return;
        nint tableBase = repo + tableIndex * 0x48;
        int cap = _memory.Read<int>(tableBase + 0x80);
        if (cap <= 0) return;
        nint resCap = _memory.Read<nint>(tableBase + 0x88);
        if (resCap == 0) return;
        nint p1 = _memory.Read<nint>(resCap + 0x80);
        if (p1 == 0) return;
        nint paramData = _memory.Read<nint>(p1 + 0x80);
        if (paramData == 0) return;

        int rowCount = _memory.Read<ushort>(paramData + 0x0A);
        if (rowCount <= 0 || rowCount > 4096) return;

        int maxIdx = 0;
        foreach (int idx in floatIndices) if (idx > maxIdx) maxIdx = idx;
        int byteLen = (maxIdx + 1) * 4;
        var descriptors = _memory.ReadBytes(paramData + 0x40, rowCount * 0x18);
        for (int i = 0; i < rowCount; i++)
        {
            int dataOff = (int)BitConverter.ToInt64(descriptors, i * 0x18 + 8);
            if (dataOff <= 0) continue;
            nint rowAddr = paramData + dataOff;
            var orig = _memory.ReadBytes(rowAddr, byteLen);
            if (orig.Length != byteLen) continue;

            var scaled = (byte[])orig.Clone();
            bool changed = false;
            foreach (int f in floatIndices)
            {
                float v = BitConverter.ToSingle(orig, f * 4);
                if (!float.IsNaN(v) && v > 0.01f && v < 5000f)
                {
                    float nv = Math.Min(v * multiplier, maxVal);
                    Buffer.BlockCopy(BitConverter.GetBytes(nv), 0, scaled, f * 4, 4);
                    changed = true;
                }
            }

            if (changed)
            {
                _savedLodParamRows.Add((rowAddr, orig));
                _memory.WriteBytes(rowAddr, scaled);
            }
        }
    }

    public float ReadTimeOfDayHours()
    {
        if (!_memory.IsAttached || _addresses.WorldAreaTime == 0) return _frozenTimeHours;
        nint wat = _memory.Read<nint>(_addresses.WorldAreaTime);
        if (wat == 0) return _frozenTimeHours;
        ulong packed = _memory.Read<ulong>(wat + 0x08);
        int h = (int)((packed >> 34) & 0x1F);
        int m = (int)((packed >> 39) & 0x3F);
        int s = (int)((packed >> 45) & 0x3F);
        return Compat.Clamp(h + m / 60f + s / 3600f, 0f, 23.99f);
    }

    public void SetTimeOfDay(float hours)
    {
        float clamped = Compat.Clamp(hours, 0f, 23.98f);
        _frozenTimeHours = clamped;
        AppConfig.Current.GetGame(_profile.Id).SavedTimeOfDay = clamped;
        AppConfig.Current.Save();
        if (_memory.IsAttached && SupportsTimeOfDay)
            ApplyTimeOfDayMemory(clamped);
    }

    public void ToggleFreezeTime(bool enable)
    {
        if (!SupportsTimeOfDay) return;
        IsFreezeTimeEnabled = enable;
        if (enable && _memory.IsAttached)
            _frozenTimeHours = ReadTimeOfDayHours();
        var cfg = AppConfig.Current.GetGame(_profile.Id);
        cfg.SavedFreezeTime = enable;
        cfg.SavedTimeOfDay = _frozenTimeHours;
        AppConfig.Current.Save();
        StateChanged?.Invoke();
    }

    private void ApplyTimeOfDayMemory(float hours)
    {
        if (_addresses.WorldAreaTime == 0) return;
        nint wat = _memory.Read<nint>(_addresses.WorldAreaTime);
        if (wat == 0) return;

        int totalSec = (int)Math.Round(Compat.Clamp(hours, 0f, 23.99f) * 3600f);
        ulong h = (ulong)((totalSec / 3600) % 24);
        ulong m = (ulong)((totalSec / 60) % 60);
        ulong s = (ulong)(totalSec % 60);

        ulong packed = _memory.Read<ulong>(wat + 0x08);
        const ulong mask = (0x1FUL << 34) | (0x3FUL << 39) | (0x3FUL << 45);
        packed = (packed & ~mask) | (h << 34) | (m << 39) | (s << 45);
        _memory.Write(wat + 0x08, packed);
    }

    private readonly object _fovLock = new();

    private void ApplyFovMemory(float fovDegrees, bool restoreDefault = false)
    {
        lock (_fovLock)
        {
            ApplyFovMemoryLocked(fovDegrees, restoreDefault);
        }
    }

    private void ApplyFovMemoryLocked(float fovDegrees, bool restoreDefault)
    {
        if (!_memory.IsAttached) return;
        bool isDefault = restoreDefault || fovDegrees <= 0f;
        float clamped = Compat.Clamp(isDefault ? _profile.DefaultFov : fovDegrees, 15f, 130f);
        _currentFov = clamped;
        float fovRad = clamped * 0.0174532925f;

        if (_addresses.FovHook != 0)
        {
            if (isDefault)
            {
                UninstallFovHook();
            }
            else if (_profile.IsDesPortEngine)
            {
                // Demon's Souls (Regaliant): use in-module .text padding cave at Base+0x1E7B000
                // (Regaliant reserves the 4GB region around 0x800000000 so AllocateNear cannot allocate there).
                nint cave = _memory.BaseAddress + 0x1E7B000;
                nint halfFovAddr = cave + 0x28;
                nint guardAddr = cave + 0x2C;
                nint tanfAddr = _memory.BaseAddress + 0x1E73EC0;
                if (_fovCave == 0)
                {
                    // vucomiss xmm0, [rip+guardAddr] (8); jae +8 (2); vmovss xmm0, [rip+halfFovAddr] (8); jmp tanf (5)
                    byte[] code = new byte[0x30];
                    code[0] = 0xC5; code[1] = 0xF8; code[2] = 0x2E; code[3] = 0x05; // vucomiss xmm0, [rip+guardAddr]
                    PatchRel32(code, cave, 0, 8, 4, guardAddr);
                    code[8] = 0x73; code[9] = 0x08;                                 // jae +8 (skip override for >=86 deg cubemaps)
                    code[10] = 0xC5; code[11] = 0xFA; code[12] = 0x10; code[13] = 0x05; // vmovss xmm0, [rip+halfFovAddr]
                    PatchRel32(code, cave, 10, 8, 14, halfFovAddr);
                    code[18] = 0xE9;                                                // jmp tanf
                    PatchRel32(code, cave, 18, 5, 19, tanfAddr);
                    Buffer.BlockCopy(BitConverter.GetBytes(fovRad * 0.5f), 0, code, 0x28, 4);
                    Buffer.BlockCopy(BitConverter.GetBytes(0.75f), 0, code, 0x2C, 4);
                    _memory.WriteBytes(cave, code, protect: true);

                    byte[] callCave = [0xE8, 0, 0, 0, 0];
                    Buffer.BlockCopy(BitConverter.GetBytes((int)((long)cave - ((long)_addresses.FovHook + 5))), 0, callCave, 1, 4);
                    _memory.WriteBytes(_addresses.FovHook, callCave, protect: true);
                    _fovCave = cave;
                }
                else
                {
                    _memory.WriteBytes(halfFovAddr, BitConverter.GetBytes(fovRad * 0.5f), protect: true);
                }
            }
            else
            {
                if (_fovCave == 0 && _origFovHook != null)
                {
                    var cave = _memory.AllocateNear(_addresses.FovHook, 64);
                    if (cave != 0)
                    {
                        nint fovValAddr = cave + 0x20;
                        _memory.Write(fovValAddr, fovRad);

                        if (_profile.FovHookIsPersCamXmm8)
                        {
                            // CSPersCam::MakeProjectionMatrix: replace movss xmm8, [rcx+0x50] (6 bytes)
                            byte[] code =
                            [
                                0xF3, 0x44, 0x0F, 0x10, 0x05, 0, 0, 0, 0, // movss xmm8, [rip+fovValAddr]
                                0xE9, 0, 0, 0, 0                           // jmp FovHook + 6
                            ];
                            PatchRel32(code, cave, 0, 9, 5, fovValAddr);
                            PatchRel32(code, cave, 9, 5, 10, _addresses.FovHook + 6);
                            _memory.WriteBytes(cave, code);

                            byte[] jmp = [0xE9, 0, 0, 0, 0, 0x90];
                            Buffer.BlockCopy(BitConverter.GetBytes((int)((long)cave - ((long)_addresses.FovHook + 5))), 0, jmp, 1, 4);
                            _memory.WriteBytes(_addresses.FovHook, jmp, protect: true);
                        }
                        else if (_profile.IsBbPortEngine)
                        {
                            // Bloodborne: replace 5-byte vmovss xmm0, [rdi+0x50] in CSPersCam::CopyToRenderCam (0x1D166B7)
                            byte[] code =
                            [
                                0xC5, 0xFA, 0x10, 0x05, 0, 0, 0, 0, // vmovss xmm0, [rip+fovValAddr]
                                0xE9, 0, 0, 0, 0                    // jmp FovHook + 5
                            ];
                            PatchRel32(code, cave, 0, 8, 4, fovValAddr);
                            PatchRel32(code, cave, 8, 5, 9, _addresses.FovHook + 5);
                            _memory.WriteBytes(cave, code);

                            byte[] jmp = [0xE9, 0, 0, 0, 0];
                            Buffer.BlockCopy(BitConverter.GetBytes((int)((long)cave - ((long)_addresses.FovHook + 5))), 0, jmp, 1, 4);
                            _memory.WriteBytes(_addresses.FovHook, jmp, protect: true);
                        }
                        else if (_profile.Id == "dsr")
                        {
                            // DSR: write FOV directly into [rsi+0x50] and skip DSR's built-in mulss [rsi+0x320] smoothing
                            byte[] code =
                            [
                                0xF3, 0x0F, 0x10, 0x0D, 0, 0, 0, 0, // movss xmm1, [rip+fovValAddr]
                                0xF3, 0x0F, 0x11, 0x4E, 0x50,       // movss [rsi+0x50], xmm1
                                0xE9, 0, 0, 0, 0                    // jmp FovHook + 23
                            ];
                            PatchRel32(code, cave, 0, 8, 4, fovValAddr);
                            PatchRel32(code, cave, 13, 5, 14, _addresses.FovHook + 23);
                            _memory.WriteBytes(cave, code);

                            byte[] jmp = [0xE9, 0, 0, 0, 0];
                            Buffer.BlockCopy(BitConverter.GetBytes((int)((long)cave - ((long)_addresses.FovHook + 5))), 0, jmp, 1, 4);
                            _memory.WriteBytes(_addresses.FovHook, jmp, protect: true);
                        }
                        else
                        {
                            byte[] code =
                            [
                                0xF3, 0x0F, 0x10, 0x0D, 0, 0, 0, 0,
                                _origFovHook[0], _origFovHook[1], _origFovHook[2], _origFovHook[3], _origFovHook[4],
                                0xE9, 0, 0, 0, 0
                            ];
                            PatchRel32(code, cave, 0, 8, 4, fovValAddr);
                            PatchRel32(code, cave, 13, 5, 14, _addresses.FovHook + 5);
                            _memory.WriteBytes(cave, code);

                            byte[] jmp = [0xE9, 0, 0, 0, 0];
                            Buffer.BlockCopy(BitConverter.GetBytes((int)((long)cave - ((long)_addresses.FovHook + 5))), 0, jmp, 1, 4);
                            _memory.WriteBytes(_addresses.FovHook, jmp, protect: true);
                        }
                        _fovCave = cave;
                    }
                }
                else if (_fovCave != 0)
                {
                    _memory.Write(_fovCave + 0x20, fovRad);
                }
            }
        }

        if (_profile.IsDesPortEngine)
        {
            var gr = _memory.FollowPointers(_addresses.FieldArea, [_profile.GameRendOffset], true);
            if (gr != 0) _memory.Write(gr + 0x17C, fovRad);
            return;
        }

        if (!_profile.IsDs2Engine)
        {
            var dbgCam = _profile.IsDirectFollowCamFreeCam
                ? _memory.FollowPointers(_addresses.FieldArea, [_profile.GameRendOffset], true)
                : _memory.FollowPointers(_addresses.FieldArea, [_profile.GameRendOffset, _profile.DebugCamOffset], true);
            if (dbgCam != 0) _memory.Write(dbgCam + 0x50, fovRad);

            var activeCam = _memory.FollowPointers(_addresses.FieldArea, _profile.ActiveCamMatrixOffsets, true);
            if (activeCam != 0) _memory.Write(activeCam + 0x50, fovRad);
        }
        else
        {
            var camParam = _memory.FollowPointers(_addresses.FieldArea, [0xD0, 0xE8, 0x18, 0x28], true);
            if (camParam != 0) WriteDs2CamParamAllCopies(camParam, 0xD04, fovRad);
            var worldCam = _memory.FollowPointers(_addresses.FieldArea, [0x1158], true);
            if (worldCam != 0) _memory.Write(worldCam + 0x50, fovRad);
        }
    }

    private void UninstallFovHook()
    {
        if (_memory.IsAttached && _addresses.FovHook != 0 && _origFovHook != null)
            _memory.WriteBytes(_addresses.FovHook, _origFovHook, protect: true);
        if (_fovCave == 0) return;
        Thread.Sleep(20);
        if (!_profile.IsDesPortEngine)
            _memory.FreeMemory(_fovCave);
        _currentFov = _profile.DefaultFov;
        _fovCave = 0;
    }

    public void ToggleDisableCamAutoRotate(bool enable)
    {
        if (!SupportsDisableCamAutoRotate) return;
        IsDisableCamAutoRotateEnabled = enable;
        AppConfig.Current.GetGame(_profile.Id).SavedDisableCamAutoRotate = enable;
        AppConfig.Current.Save();
        if (_memory.IsAttached)
            ApplyDisableCamAutoRotateMemory(enable);
        StateChanged?.Invoke();
    }

    private static readonly (int Offset, float DisabledValue, float StockDefault)[] Ds2AutoRotateOverrides =
    [
        (0xD1C, 0f, 2.5f),        // lrMoveDistanceMax
        (0xD20, 0f, 0.05f),       // lrMoveRateMin
        (0xD24, 0f, 0.35f),       // lrMoveRateMax
        (0xD28, 0f, 0.5f),        // fulcrumDistRate
        (0xD6C, 999999f, 1.5f),   // rotCtrlEndWaitTime
        (0xDE4, 0f, 0.15f),       // escapeWallRotAddY
        (0xDE8, 0f, 0.5f),        // escapeWallRotMaxY
    ];

    // Stock chase rates (0.2f) must NOT be raised to 1.0f: DS2 scales them by (dt * 60),
    // so chaseRate=1.0 causes explicit Euler instability (camera exploding vertically) below 30 FPS (e.g. DS2LE Path Tracing).
    private static readonly int[] Ds2ChaseRateOffsets = [0xD2C, 0xD30, 0xD34, 0xD3C, 0xD40];

    private void WriteDs2CamParamAllCopies(nint camParam, int offset, float value)
    {
        _memory.Write(camParam + offset, value);
        _memory.Write(camParam + offset - 0x134, value);
        _memory.Write(camParam + offset - 0x268, value);
    }

    private void ApplyDisableCamAutoRotateMemory(bool enable)
    {
        if (!_memory.IsAttached) return;
        if (_profile.IsDesPortEngine && _profile.DesCameraModeRva != 0)
        {
            _memory.Write(_memory.BaseAddress + _profile.DesCameraModeRva, enable ? 2 : 3); // cp11_cameraMode: Manual / UseUISetting
            _memory.Write(_memory.BaseAddress + 0x27AB7E0, enable ? (byte)0 : (byte)1);      // cp11_cameraHintVolumeEnable
            _memory.Write(_memory.BaseAddress + 0x27AC2A0, enable ? (byte)0 : (byte)1);      // cp11_cameraPreemptiveZoom
            return;
        }
        if (_profile.IsDs2Engine)
        {
            var camParam = _memory.FollowPointers(_addresses.FieldArea, [0xD0, 0xE8, 0x18, 0x28], true);
            if (camParam == 0) return;
            if (enable)
            {
                if (_origDs2CamAutoRotate == null)
                {
                    bool alreadyPatched = _memory.Read<float>(camParam + 0xD6C) > 900000f;
                    _origDs2CamAutoRotate = new float[Ds2AutoRotateOverrides.Length];
                    for (int i = 0; i < Ds2AutoRotateOverrides.Length; i++)
                        _origDs2CamAutoRotate[i] = alreadyPatched
                            ? Ds2AutoRotateOverrides[i].StockDefault
                            : _memory.Read<float>(camParam + Ds2AutoRotateOverrides[i].Offset);
                }
                foreach (var (off, val, _) in Ds2AutoRotateOverrides)
                    WriteDs2CamParamAllCopies(camParam, off, val);
                // Ensure chase rates stay at stock 0.2f (recovers any session previously patched to 1.0f)
                foreach (int off in Ds2ChaseRateOffsets)
                    if (_memory.Read<float>(camParam + off) > 0.5f)
                        WriteDs2CamParamAllCopies(camParam, off, 0.2f);
            }
            else
            {
                for (int i = 0; i < Ds2AutoRotateOverrides.Length; i++)
                {
                    float restoreVal = _origDs2CamAutoRotate != null
                        ? _origDs2CamAutoRotate[i]
                        : Ds2AutoRotateOverrides[i].StockDefault;
                    WriteDs2CamParamAllCopies(camParam, Ds2AutoRotateOverrides[i].Offset, restoreVal);
                }
                _origDs2CamAutoRotate = null;
            }
            return;
        }
        if (_addresses.CamAutoRotateAddrs.Length == 0) return;
        for (int i = 0; i < _addresses.CamAutoRotateAddrs.Length; i++)
        {
            var addr = _addresses.CamAutoRotateAddrs[i];
            if (addr == 0) continue;
            if (enable)
                _memory.WriteBytes(addr, _profile.CamAutoRotatePatches[i].PatchBytes, protect: true);
            else if (_origCamAutoRotate != null && i < _origCamAutoRotate.Length && _origCamAutoRotate[i] != null)
                _memory.WriteBytes(addr, _origCamAutoRotate[i]!, protect: true);
        }
    }

    public void ToggleFasterMenu(bool enable)
    {
        if (!SupportsFasterMenu) return;
        IsFasterMenuEnabled = enable;
        AppConfig.Current.GetGame(_profile.Id).SavedFasterMenu = enable;
        AppConfig.Current.Save();
        if (_memory.IsAttached && (!enable || IsGameLoaded))
            ApplyFasterMenuMemory(enable);
        StateChanged?.Invoke();
    }

    private void ApplyFasterMenuMemory(bool enable)
    {
        if (_addresses.Ds2MenuTransition != 0)
            _memory.WriteBytes(_addresses.Ds2MenuTransition, enable ? [0x74, 0xEA] : [0x75, 0xEA], protect: true);

        if (_addresses.Ds2FasterMenuHook == 0 || _origDs2FasterMenu == null) return;
        if (enable)
        {
            if (_ds2FasterMenuCave != 0) return;
            var cave = _memory.AllocateNear(_addresses.Ds2FasterMenuHook, 64);
            if (cave == 0) return;

            byte[] code =
            [
                0x48, 0x89, 0x84, 0x24, 0x50, 0x01, 0x00, 0x00,
                0x83, 0x7F, 0x08, 0x17,
                0x75, 0x07,
                0xC7, 0x47, 0x08, 0x47, 0x00, 0x00, 0x00,
                0xE9, 0x00, 0x00, 0x00, 0x00
            ];
            PatchRel32(code, cave, 21, 5, 22, _addresses.Ds2FasterMenuHook + 8);
            _memory.WriteBytes(cave, code);

            byte[] jmp = [0xE9, 0, 0, 0, 0, 0x90, 0x90, 0x90];
            Buffer.BlockCopy(BitConverter.GetBytes((int)((long)cave - ((long)_addresses.Ds2FasterMenuHook + 5))), 0, jmp, 1, 4);
            _memory.WriteBytes(_addresses.Ds2FasterMenuHook, jmp, protect: true);
            _ds2FasterMenuCave = cave;
        }
        else if (_ds2FasterMenuCave != 0)
        {
            _memory.WriteBytes(_addresses.Ds2FasterMenuHook, _origDs2FasterMenu, protect: true);
            Thread.Sleep(25);
            _memory.FreeMemory(_ds2FasterMenuCave);
            _ds2FasterMenuCave = 0;
        }
    }

    public void ToggleDisableDoubleClick(bool enable)
    {
        if (!SupportsDisableDoubleClick) return;
        IsDisableDoubleClickEnabled = enable;
        AppConfig.Current.GetGame(_profile.Id).SavedDisableDoubleClick = enable;
        AppConfig.Current.Save();
        if (_memory.IsAttached)
            ApplyDisableDoubleClickMemory(enable);
        StateChanged?.Invoke();
    }

    private void ApplyDisableDoubleClickMemory(bool enable)
    {
        if (_addresses.Ds2KatanaMainApp == 0) return;
        var ptr = _memory.FollowPointers(_addresses.Ds2KatanaMainApp, [0x60, 0x0, 0x8, 0x6D], false);
        if (ptr != 0) _memory.Write(ptr, enable ? (byte)1 : (byte)0);
    }

    private void ApplyHideCharactersMemory(bool enable)
    {
        if (_profile.IsDs2Engine)
        {
            if (_addresses.Ds2HideChrPatch != 0)
                _memory.WriteBytes(_addresses.Ds2HideChrPatch,
                    enable ? [0x90, 0x90] : (_origDs2HideChr ?? [0x74, 0x05]),
                    protect: true);
            return;
        }
        if (_addresses.GroupMask == 0 || _profile.HideCharactersOffset < 0) return;
        _memory.Write(_addresses.GroupMask + _profile.HideCharactersOffset, enable ? (byte)0 : (byte)1);
    }

    public void ToggleUnlockEverdarks(bool enable)
    {
        if (!_memory.IsAttached || !SupportsUnlockEverdarks) return;
        IsUnlockEverdarksEnabled = enable;
        ApplyUnlockEverdarksMemory(enable);
        AppConfig.Current.GetGame(_profile.Id).SavedUnlockEverdarks = enable;
        AppConfig.Current.Save();
        StateChanged?.Invoke();
    }

    private void ApplyUnlockEverdarksMemory(bool enable)
    {
        if (_addresses.UnlockEverdarks != 0)
            _memory.WriteBytes(_addresses.UnlockEverdarks,
                enable ? [0x90, 0x90] : (_origUnlockEverdarks ?? [0x74, 0x07]),
                protect: true);

        if (enable && IsGameLoaded && _addresses.VirtualMemFlag != 0 && _addresses.SetEvent != 0)
        {
            foreach (var flagId in NightreignExpeditionFlags)
                SetEvent(flagId, true);
        }
    }

    public void ToggleUnlimitedAbilities(bool enable)
    {
        if (!_memory.IsAttached || !SupportsUnlimitedAbilities) return;
        IsUnlimitedAbilitiesEnabled = enable;
        ApplyUnlimitedAbilitiesMemory(enable);
        AppConfig.Current.GetGame(_profile.Id).SavedUnlimitedAbilities = enable;
        AppConfig.Current.Save();
        StateChanged?.Invoke();
    }

    private void ApplyUnlimitedAbilitiesMemory(bool enable)
    {
        if (_addresses.NoSkillCooldown != 0)
            _memory.WriteBytes(_addresses.NoSkillCooldown,
                enable ? [0x90, 0x90, 0x90] : (_origNoSkillCooldown ?? [0xFE, 0x49, 0x20]),
                protect: true);
        if (_addresses.NoUltimateCooldown != 0)
            _memory.WriteBytes(_addresses.NoUltimateCooldown,
                enable ? [0x90, 0x90, 0x90, 0x90] : (_origNoUltimateCooldown ?? [0x0F, 0xB6, 0x41, 0x30]),
                protect: true);

        if (enable && IsGameLoaded)
            RefillNightreignAbilityGauges();
    }

    private void RefillNightreignAbilityGauges()
    {
        nint playerIns = GetPlayerIns();
        if (playerIns == 0) return;
        nint modules = _memory.Read<nint>(playerIns + _profile.ChrModulesOffset);
        if (modules == 0) return;
        nint skillMod = _memory.Read<nint>(modules + 0x148);
        if (skillMod == 0) return;

        // Fill Ultimate Art gauge to 100% (CurrentUltimateGauge = MaxUltimateGauge)
        float maxUlt = _memory.Read<float>(skillMod + 0x18);
        if (maxUlt > 0f && maxUlt < 100000f)
            _memory.Write(skillMod + 0x14, maxUlt);

        // Restore Character Skill charges to max and clear cooldown timer
        byte maxCharges = _memory.Read<byte>(skillMod + 0x21);
        if (maxCharges > 0 && maxCharges <= 10)
            _memory.Write(skillMod + 0x20, maxCharges);
        _memory.Write(skillMod + 0x24, 0f);
    }

    private static void LogWarp(string msg)
    {
        try
        {
            var dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MeoTool");
            System.IO.Directory.CreateDirectory(dir);
            string logPath = System.IO.Path.Combine(dir, "warp_debug.log");
            if (System.IO.File.Exists(logPath) && new System.IO.FileInfo(logPath).Length > 256 * 1024)
                System.IO.File.WriteAllText(logPath, "");
            System.IO.File.AppendAllText(logPath,
                $"[{DateTime.Now:HH:mm:ss.fff}] {msg}{Environment.NewLine}");
        }
        catch { }
    }

    public void ToggleInstantBossFight(bool enable)
    {
        if (!SupportsInstantBossFight) return;
        IsInstantBossFightEnabled = enable;
        AppConfig.Current.GetGame(_profile.Id).SavedInstantBossFight = enable;
        AppConfig.Current.Save();

        if (!enable)
        {
            _expeditionWarpCts?.Cancel();
            _bossWarpStage = BossWarpStage.Idle;
            LogWarp("Toggle OFF");
        }
        else if (IsGameLoaded)
        {
            var playerIns = GetPlayerIns();
            uint area = playerIns != 0 ? _memory.Read<uint>(playerIns + 0x5E0) >> 24 : 0;
            LogWarp($"Toggle ON: area={area} VMF=0x{(long)_addresses.VirtualMemFlag:X} GetEv=0x{(long)_addresses.GetEvent:X} SetEv=0x{(long)_addresses.SetEvent:X} EMK=0x{(long)_addresses.CSEmkSystem:X} Ctor=0x{(long)_addresses.EmkEventInsCtor:X} Sw=0x{(long)_addresses.EmevdSwitch:X} GM=0x{(long)_addresses.GameMan:X}");
            if (area == 10)
                _bossWarpStage = BossWarpStage.Armed;
            else if (area >= 20 && area != 0xFF)
            {
                _bossWarpStage = BossWarpStage.WaitingForExpedition;
                StartExpeditionWarpLoop();
            }
        }
        StateChanged?.Invoke();
    }

    private void TickInstantBossFight()
    {
        var playerIns = GetPlayerIns();
        if (playerIns == 0) return;

        uint area = _memory.Read<uint>(playerIns + 0x5E0) >> 24;
        if (area == 10) // Roundtable Hold
        {
            _bossWarpStage = BossWarpStage.Armed;
            return;
        }

        if (_bossWarpStage == BossWarpStage.WarpedToBossArena && (area == 16 || area == 18 || area == 19))
        {
            _bossWarpStage = BossWarpStage.Idle;
            return;
        }

        if (_bossWarpStage == BossWarpStage.Armed && area >= 20 && area != 0xFF)
        {
            _bossWarpStage = BossWarpStage.WaitingForExpedition;
            StartExpeditionWarpLoop();
        }
    }

    private void MoveToNightreignPosition(uint blockId, Vector3 coords, float angle)
    {
        if (_addresses.GameMan == 0) return;
        nint gameMan = _memory.Read<nint>(_addresses.GameMan);
        if (gameMan == 0) return;

        _memory.Write(gameMan + 0xAB0, blockId);
        _memory.Write(gameMan + 0xAB4, coords);
        _memory.Write(gameMan + 0xAC0, new Vector4(0f, angle, 0f, 0f));
        _memory.Write(gameMan + 0xAD4, 0);
        _memory.Write(gameMan + 0xAD8, (byte)1);
        _memory.Write(gameMan + 0x14, blockId);
        _memory.Write(gameMan + 0x10, (byte)1);
    }

    private void StartExpeditionWarpLoop()
    {
        _expeditionWarpCts?.Cancel();
        _expeditionWarpCts = new CancellationTokenSource();
        var ct = _expeditionWarpCts.Token;
        LogWarp($"StartExpeditionWarpLoop (stage={_bossWarpStage})");
        _ = Task.Run(() => RunExpeditionWarpLoopAsync(ct), ct);
    }

    private async Task RunExpeditionWarpLoopAsync(CancellationToken ct)
    {
        long startedAt = Stopwatch.GetTimestamp() * 1000 / Stopwatch.Frequency;
        long limveldFirstSeenAt = 0;
        long lastWarpAt = 0;
        uint lastLoggedArea = 0xFFFFFFFF;

        try
        {
            while (!ct.IsCancellationRequested && IsInstantBossFightEnabled && _memory.IsAttached)
            {
                long now = Stopwatch.GetTimestamp() * 1000 / Stopwatch.Frequency;
                if (now - startedAt > 60000)
                {
                    LogWarp("Loop timeout (60s)");
                    _bossWarpStage = BossWarpStage.Idle;
                    return;
                }

                var playerIns = GetPlayerIns();
                if (playerIns != 0)
                {
                    uint area = _memory.Read<uint>(playerIns + 0x5E0) >> 24;
                    if (area != lastLoggedArea)
                    {
                        lastLoggedArea = area;
                        LogWarp($"Loop area={area} elapsed={now - startedAt}ms");
                    }
                    if (area == 16 || area == 18 || area == 19)
                    {
                        LogWarp($"Reached boss arena area={area}");
                        _bossWarpStage = BossWarpStage.Idle;
                        return;
                    }
                    if (area == 10 && now - startedAt > 2000)
                    {
                        LogWarp("Back in Roundtable Hold -> Armed");
                        _bossWarpStage = BossWarpStage.Armed;
                        return;
                    }
                    if (area >= 20 && area != 0xFF)
                    {
                        if (limveldFirstSeenAt == 0)
                            limveldFirstSeenAt = now;

                        if (lastWarpAt == 0 || now - lastWarpAt >= 900)
                        {
                            var targetArena = ResolveTargetBossArena();
                            LogWarp($"Limveld check: targetArena={(targetArena != null ? $"{targetArena.Value.Area}/{targetArena.Value.Block}/{targetArena.Value.EntityId}" : "NULL")} limveldMs={now - limveldFirstSeenAt}");
                            if (targetArena != null)
                            {
                                lastWarpAt = now;
                                _bossWarpStage = BossWarpStage.WarpedToBossArena;
                                SetEvent(7500, true); // Day 1
                                SetEvent(7505, true); // Day 2
                                SetEvent(7510, true); // Day 3
                                ExecuteWarpPlayerWithPlayerNo(targetArena.Value.Area, targetArena.Value.Block, targetArena.Value.EntityId);
                                LogWarp("WarpPlayerWithPlayerNo executed");
                            }
                            else if (now - limveldFirstSeenAt > 4000)
                            {
                                _bossWarpStage = BossWarpStage.Idle;
                                MoveToNightreignPosition(0x0C000000, new Vector3(-10.681f, -7.800f, -99.500f), 0.0004f);
                                LogWarp("Fallback -> MoveToNightreignPosition(SpiritShelterDoorPos)");
                                return;
                            }
                        }
                    }
                }
                else if (lastWarpAt != 0)
                {
                    LogWarp("Loading screen detected after warp -> done");
                    _bossWarpStage = BossWarpStage.Idle;
                    return;
                }

                await Task.Delay(40, ct);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { LogWarp($"Loop exception: {ex.Message}"); }
    }

    private (byte Area, byte Block, uint EntityId)? ResolveTargetBossArena()
    {
        for (long flag = 9090; flag <= 9096; flag++)
        {
            if (GetEvent(flag)) return (19, 0, 19002300);
        }
        if (GetEvent(9097)) return (18, 0, 18002300); // Heolstor
        if (GetEvent(9098)) return (16, 0, 16002300); // Harmonia / Balancers
        if (GetEvent(9099)) return (16, 10, 16102300); // Straghess / Dreglord
        return null;
    }

    private void SetEvent(long eventId, bool value)
    {
        if (_addresses.VirtualMemFlag == 0 || _addresses.SetEvent == 0) return;
        nint vmf = _memory.Read<nint>(_addresses.VirtualMemFlag);
        if (vmf == 0) return;

        byte[] code =
        [
            0x48, 0x83, 0xEC, 0x28,
            0x48, 0xB9, 0, 0, 0, 0, 0, 0, 0, 0,
            0x48, 0xBA, 0, 0, 0, 0, 0, 0, 0, 0,
            0x49, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0,
            0x48, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0,
            0xFF, 0xD0,
            0x48, 0x83, 0xC4, 0x28,
            0xC3
        ];
        Buffer.BlockCopy(BitConverter.GetBytes((long)vmf), 0, code, 6, 8);
        Buffer.BlockCopy(BitConverter.GetBytes(eventId), 0, code, 16, 8);
        Buffer.BlockCopy(BitConverter.GetBytes(value ? 1L : 0L), 0, code, 26, 8);
        Buffer.BlockCopy(BitConverter.GetBytes((long)_addresses.SetEvent), 0, code, 36, 8);
        _memory.AllocateAndExecute(code);
    }

    private bool GetEvent(long eventId)
    {
        if (_addresses.VirtualMemFlag == 0 || _addresses.GetEvent == 0) return false;
        nint vmf = _memory.Read<nint>(_addresses.VirtualMemFlag);
        if (vmf == 0) return false;

        nint resultBuf = _memory.Allocate(16);
        if (resultBuf == 0) return false;
        try
        {
            byte[] code =
            [
                0x48, 0xB9, 0, 0, 0, 0, 0, 0, 0, 0,
                0x48, 0xBA, 0, 0, 0, 0, 0, 0, 0, 0,
                0x48, 0x83, 0xEC, 0x28,
                0x48, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0,
                0xFF, 0xD0,
                0x48, 0x83, 0xC4, 0x28,
                0x48, 0xB9, 0, 0, 0, 0, 0, 0, 0, 0,
                0x88, 0x01,
                0xC3
            ];
            Buffer.BlockCopy(BitConverter.GetBytes((long)vmf), 0, code, 2, 8);
            Buffer.BlockCopy(BitConverter.GetBytes(eventId), 0, code, 12, 8);
            Buffer.BlockCopy(BitConverter.GetBytes((long)_addresses.GetEvent), 0, code, 26, 8);
            Buffer.BlockCopy(BitConverter.GetBytes((long)resultBuf), 0, code, 42, 8);
            _memory.AllocateAndExecute(code);
            return _memory.Read<byte>(resultBuf) == 1;
        }
        finally
        {
            _memory.FreeMemory(resultBuf);
        }
    }

    public void WarpToRoundtableHold()
    {
        if (!IsGameLoaded || !SupportsInstantBossFight) return;
        if (IsFreezeWorldEnabled) ToggleFreezeWorld(false);
        if (IsFreeCamEnabled) ToggleFreeCam(false);
        if (IsNoclipEnabled) ToggleNoclip(false);
        _expeditionWarpCts?.Cancel();
        _bossWarpStage = BossWarpStage.Idle;
        ExecuteWarpPlayerWithPlayerNo(10, 0, 10004000);
    }

    public void RestoreDesHumanForm()
    {
        if (!IsGameLoaded || !_profile.IsDesPortEngine || _addresses.WorldChrMan == 0) return;

        nint hookAddr = _memory.BaseAddress + 0x3A92C8; // PadManipulator::Update (main game thread, 7 bytes: 4D 8B 6F 08 4D 85 ED)
        nint reviveFn = _memory.BaseAddress + 0x37B2E0; // PlayerIns::Revive(PlayerIns* rdi)
        nint cave = _memory.BaseAddress + 0x1E7B200;
        const int flagPtrOff = 0x70;
        const int wcmOff = 0x78;
        byte[] orig7 = [0x4D, 0x8B, 0x6F, 0x08, 0x4D, 0x85, 0xED];

        var cur = _memory.ReadBytes(hookAddr, 7);
        if (cur.Length != 7 || cur[0] == 0xE9) return;

        nint flagBuf = _memory.Allocate(16);
        if (flagBuf == 0) return;

        try
        {
            _memory.Write(flagBuf, (byte)1);

            var code = new List<byte>(112);
            // push rax; mov rax, [rip + flagPtrOff]; cmp byte ptr [rax], 0; jz pop_orig
            code.Add(0x50);
            code.AddRange([0x48, 0x8B, 0x05]);
            int flagPtrDispPos = code.Count; code.AddRange([0, 0, 0, 0]);
            code.AddRange([0x80, 0x38, 0x00, 0x74]);
            int jzPopOrig = code.Count; code.Add(0);
            // mov byte ptr [rax], 0 (write to RW flagBuf, never to RX .text!)
            code.AddRange([0xC6, 0x00, 0x00]);
            // Save remaining caller-saved GPRs + align stack to 16 bytes
            code.AddRange([0x51, 0x52, 0x56, 0x57, 0x41, 0x50, 0x41, 0x51, 0x41, 0x52, 0x41, 0x53]); // push rcx,rdx,rsi,rdi,r8-r11
            code.AddRange([0x55, 0x48, 0x89, 0xE5, 0x48, 0x83, 0xE4, 0xF0]); // push rbp; mov rbp, rsp; and rsp, -16
            // mov rax, [rip + wcmOff]; mov rax, [rax]; test rax, rax; jz skip
            code.AddRange([0x48, 0x8B, 0x05]);
            int wcmDispPos = code.Count; code.AddRange([0, 0, 0, 0]);
            code.AddRange([0x48, 0x8B, 0x00, 0x48, 0x85, 0xC0, 0x74]);
            int jzSkip = code.Count; code.Add(0);
            // mov rdi, [rax + 0x258] (PlayerIns); test rdi, rdi; jz skip
            code.AddRange([0x48, 0x8B, 0xB8, 0x58, 0x02, 0x00, 0x00, 0x48, 0x85, 0xFF, 0x74]);
            int jzSkip2 = code.Count; code.Add(0);
            // call PlayerIns::Revive (0x37B2E0)
            code.Add(0xE8);
            int callPos = code.Count; code.AddRange([0, 0, 0, 0]);

            int skipPos = code.Count;
            code.AddRange([0x48, 0x89, 0xEC, 0x5D]); // mov rsp, rbp; pop rbp
            code.AddRange([0x41, 0x5B, 0x41, 0x5A, 0x41, 0x59, 0x41, 0x58, 0x5F, 0x5E, 0x5A, 0x59]); // pop r11-r8,rdi,rsi,rdx,rcx

            int popOrigPos = code.Count;
            code.Add(0x58); // pop rax
            code.AddRange(orig7);
            code.Add(0xE9);
            int jmpBackPos = code.Count; code.AddRange([0, 0, 0, 0]);

            var arr = code.ToArray();
            Buffer.BlockCopy(BitConverter.GetBytes(flagPtrOff - (flagPtrDispPos + 4)), 0, arr, flagPtrDispPos, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(wcmOff - (wcmDispPos + 4)), 0, arr, wcmDispPos, 4);
            Buffer.BlockCopy(BitConverter.GetBytes((int)((long)reviveFn - ((long)cave + callPos + 4))), 0, arr, callPos, 4);
            Buffer.BlockCopy(BitConverter.GetBytes((int)((long)(hookAddr + 7) - ((long)cave + jmpBackPos + 4))), 0, arr, jmpBackPos, 4);
            arr[jzPopOrig] = (byte)(popOrigPos - (jzPopOrig + 1));
            arr[jzSkip] = (byte)(skipPos - (jzSkip + 1));
            arr[jzSkip2] = (byte)(skipPos - (jzSkip2 + 1));

            _memory.WriteBytes(cave, arr, protect: true);
            _memory.WriteBytes(cave + flagPtrOff, BitConverter.GetBytes((long)flagBuf), protect: true);
            _memory.WriteBytes(cave + wcmOff, BitConverter.GetBytes((long)_addresses.WorldChrMan), protect: true);

            byte[] jmp = [0xE9, 0, 0, 0, 0, 0x90, 0x90];
            Buffer.BlockCopy(BitConverter.GetBytes((int)((long)cave - ((long)hookAddr + 5))), 0, jmp, 1, 4);
            _memory.WriteBytes(hookAddr, jmp, protect: true);

            for (int i = 0; i < 25; i++)
            {
                Thread.Sleep(10);
                if (_memory.Read<byte>(flagBuf) == 0) break;
            }
            _memory.WriteBytes(hookAddr, orig7, protect: true);
            Thread.Sleep(20);

            // Expire the Soul Form MaxHP debuff SpEffect (ID 8) so the game cleanly lifts the 50% HP cap
            nint pl = GetPlayerIns();
            if (pl >= 0x10000)
            {
                nint se = _memory.Read<nint>(pl + 0x560);
                if (se >= 0x10000)
                {
                    nint node = _memory.Read<nint>(se + 0x08);
                    int guard = 0;
                    while (node >= 0x10000 && guard++ < 64)
                    {
                        int spId = _memory.Read<int>(node + 0x18);
                        if (spId == 8) // Soul Form (-50% MaxHP)
                        {
                            _memory.Write(node + 0x00, 0.001f); // expire on next tick
                            break;
                        }
                        node = _memory.Read<nint>(node + 0x28);
                    }
                }

                // Wait 2-3 frames for engine to remove SpEffect 8 and recalculate full MaxHP, then heal to 100%
                Thread.Sleep(80);
                int maxHp = _memory.Read<int>(pl + 0x718);
                nint pgd = _memory.Read<nint>(pl + 0x828);
                if (pgd >= 0x10000)
                {
                    int fullMaxHp = _memory.Read<int>(pgd + 0x1C);
                    if (fullMaxHp > maxHp && fullMaxHp < 100000)
                    {
                        maxHp = fullMaxHp;
                        _memory.Write(pgd + 0x14, fullMaxHp);
                        _memory.Write(pgd + 0x18, fullMaxHp);
                        _memory.Write(pl + 0x730, fullMaxHp);
                        _memory.Write(pl + 0x718, fullMaxHp);
                    }
                }
                if (maxHp > 0 && maxHp < 100000)
                    _memory.Write(pl + 0x710, maxHp);
            }
        }
        finally
        {
            _memory.FreeMemory(flagBuf);
        }
    }

    public void WarpToLastBonfire()
    {
        if (!IsGameLoaded || !SupportsBonfireWarp) return;

        if (_profile.IsBbPortEngine && _profile.FixedBbWarpRestartRva != 0)
        {
            if (IsFreezeWorldEnabled) ToggleFreezeWorld(false);
            if (IsFreeCamEnabled) ToggleFreeCam(false);
            if (IsNoclipEnabled) ToggleNoclip(false);

            nint warpMan = _memory.Read<nint>(_memory.BaseAddress + _profile.FixedBbWarpRestartRva);
            if (warpMan >= 0x10000)
            {
                int lastLamp = _memory.Read<int>(warpMan + 0x1528);
                if (lastLamp <= 0) lastLamp = _memory.Read<int>(warpMan + 0x153C);
                int mapId = lastLamp >= 100000
                    ? ((lastLamp / 100000) << 24) | (((lastLamp / 10000) % 10) << 16)
                    : _memory.Read<int>(warpMan + 0x15E0);
                if (mapId != 0)
                {
                    _memory.Write(warpMan + 0x0C, mapId);       // GameMan: target mapId
                    _memory.Write(warpMan + 0x10, -1);          // default spawn -> redirected to LastLamp via +0x1524
                    _memory.Write(warpMan + 0x1524, (byte)1);   // UseLastLamp (+0x1528) flag (same as Bold Hunter's Mark)
                    _memory.Write(warpMan + 0x08, (byte)1);     // RequestWarp (full area reload)
                }
            }
            return;
        }

        if (_addresses.BonfireWarp == 0) return;

        if (_profile.Id == GameProfile.EldenRing.Id)
        {
            if (_addresses.GameMan == 0 || _addresses.WorldChrMan == 0) return;
            nint gm = _memory.Read<nint>(_addresses.GameMan);
            if (gm < 0x10000) return;
            int lastGrace = _memory.Read<int>(gm + 0xB6C);
            if (lastGrace <= 0) return;
            int graceEntityId = (lastGrace % 10000) >= 2000 ? lastGrace - 1000 : lastGrace;

            if (IsFreezeWorldEnabled) ToggleFreezeWorld(false);
            if (IsFreeCamEnabled) ToggleFreeCam(false);
            if (IsNoclipEnabled) ToggleNoclip(false);

            // GraceWarp(rcx=[WorldChrMan]->+0x18, rdx=[WorldChrMan]->+0x08, r8=graceEntityId)
            byte[] erWarpCode =
            [
                0x48, 0xA1, 0, 0, 0, 0, 0, 0, 0, 0, // movabs rax, [WorldChrManAddr]
                0x48, 0x85, 0xC0,                   // test rax, rax
                0x74, 0x26,                         // jz done
                0x48, 0x8B, 0x48, 0x18,             // mov rcx, [rax+0x18]
                0x48, 0x8B, 0x50, 0x08,             // mov rdx, [rax+0x08]
                0x49, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0, // movabs r8, graceEntityId
                0x48, 0x83, 0xEC, 0x28,             // sub rsp, 0x28
                0x48, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0, // movabs rax, GraceWarp
                0xFF, 0xD0,                         // call rax
                0x48, 0x83, 0xC4, 0x28,             // add rsp, 0x28
                0xC3                                // done: ret
            ];
            Buffer.BlockCopy(BitConverter.GetBytes((long)_addresses.WorldChrMan), 0, erWarpCode, 2, 8);
            Buffer.BlockCopy(BitConverter.GetBytes((long)graceEntityId), 0, erWarpCode, 25, 8);
            Buffer.BlockCopy(BitConverter.GetBytes((long)_addresses.BonfireWarp), 0, erWarpCode, 39, 8);
            _memory.AllocateAndExecute(erWarpCode);
            return;
        }

        if (_profile.IsDs2Engine)
        {
            if (IsFreezeWorldEnabled) ToggleFreezeWorld(false);
            if (IsFreeCamEnabled) ToggleFreeCam(false);
            if (IsNoclipEnabled) ToggleNoclip(false);

            byte[] ds2Code =
            [
                0x48, 0x83, 0xEC, 0x28,
                0x48, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0,
                0xFF, 0xD0,
                0x48, 0x83, 0xC4, 0x28,
                0xC3
            ];
            Buffer.BlockCopy(BitConverter.GetBytes((long)_addresses.BonfireWarp), 0, ds2Code, 6, 8);
            _memory.AllocateAndExecute(ds2Code);
            return;
        }

        if (_addresses.ChrClassBase == 0) return;

        nint chrClassBase = _memory.Read<nint>(_addresses.ChrClassBase);
        if (chrClassBase == 0) return;

        if (IsFreezeWorldEnabled) ToggleFreezeWorld(false);
        if (IsFreeCamEnabled) ToggleFreeCam(false);
        if (IsNoclipEnabled) ToggleNoclip(false);

        if (_profile.Id == "ds3" || _profile.Id == "sekiro")
        {
            int lastBonfireId;
            if (_profile.Id == "sekiro")
            {
                lastBonfireId = _memory.Read<int>(chrClassBase + 0xB50);
                if (lastBonfireId < 0) lastBonfireId = _memory.Read<int>(chrClassBase + 0xB4C);
            }
            else
            {
                lastBonfireId = _memory.Read<int>(chrClassBase + 0xACC);
            }
            if (lastBonfireId <= 0) return;
            // GameMan stores bonfire/idol entity ID (e.g. 3002950 / 1122951), whereas BonfireWarp expects warp ID (entityId - 1000)
            int warpId = (lastBonfireId % 10000) >= 2000 ? lastBonfireId - 1000 : lastBonfireId;
            int r8Val = _profile.Id == "sekiro" ? -1 : 0;
            byte[] warpCode =
            [
                0xBA, 0, 0, 0, 0,
                0x41, 0xB8, 0, 0, 0, 0,
                0x48, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0,
                0x48, 0x83, 0xEC, 0x28,
                0xFF, 0xD0,
                0x48, 0x83, 0xC4, 0x28,
                0xC3
            ];
            Buffer.BlockCopy(BitConverter.GetBytes(warpId), 0, warpCode, 1, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(r8Val), 0, warpCode, 7, 4);
            Buffer.BlockCopy(BitConverter.GetBytes((long)_addresses.BonfireWarp), 0, warpCode, 13, 8);
            _memory.AllocateAndExecute(warpCode);
            return;
        }

        byte[] code =
        [
            0x48, 0x83, 0xEC, 0x28,
            0x48, 0xB9, 0, 0, 0, 0, 0, 0, 0, 0,
            0xBA, 0x01, 0x00, 0x00, 0x00,
            0x48, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0,
            0xFF, 0xD0,
            0x48, 0x83, 0xC4, 0x28,
            0xC3
        ];
        Buffer.BlockCopy(BitConverter.GetBytes((long)chrClassBase), 0, code, 6, 8);
        Buffer.BlockCopy(BitConverter.GetBytes((long)_addresses.BonfireWarp), 0, code, 21, 8);
        _memory.AllocateAndExecute(code);
    }

    public void SetWeather(sbyte weatherType)
    {
        if (!_memory.IsAttached || !SupportsWeather) return;
        byte[] paramData = new byte[12];
        paramData[0] = (byte)weatherType;
        Buffer.BlockCopy(BitConverter.GetBytes(-1f), 0, paramData, 4, 4);
        paramData[8] = 1;
        ExecuteEmevdCommand(2003, 68, paramData);
        CurrentWeatherType = weatherType;
        StateChanged?.Invoke();
    }

    private void ExecuteWarpPlayerWithPlayerNo(byte areaId, byte blockId, uint entityId)
    {
        byte[] paramData = new byte[8];
        paramData[0] = areaId;
        paramData[1] = blockId;
        paramData[2] = 0;
        paramData[3] = 0;
        Buffer.BlockCopy(BitConverter.GetBytes(entityId), 0, paramData, 4, 4);
        ExecuteEmevdCommand(2003, 93, paramData);
    }

    private void ExecuteEmevdCommand(int groupId, int commandId, byte[] paramData)
    {
        if (_addresses.EmkEventInsCtor == 0 || _addresses.CSEmkSystem == 0 || _addresses.EmevdSwitch == 0) return;

        nint argsBuf = _memory.Allocate(Math.Max(32, paramData.Length));
        if (argsBuf == 0) return;
        try
        {
            _memory.WriteBytes(argsBuf, paramData);

            byte cmdOff = _profile.Id == GameProfile.Nightreign.Id ? (byte)0xC0 : (byte)0xD0;
            byte argOff = _profile.Id == GameProfile.Nightreign.Id ? (byte)0xC8 : (byte)0xD8;

            byte[] code =
            [
                0x48, 0x89, 0xE5, 0x48, 0x81, 0xEC, 0x08, 0x04, 0x00, 0x00,
                0x48, 0x8D, 0x8D, 0x50, 0xFE, 0xFF, 0xFF,
                0x48, 0x8D, 0x95, 0x40, 0xFE, 0xFF, 0xFF,
                0xC7, 0x02, 0x00, 0x00, 0x00, 0x00,
                0x66, 0xC7, 0x42, 0x04, 0xFF, 0xFF,
                0xC7, 0x42, 0x08, 0x00, 0x00, 0x00, 0x00,
                0x4C, 0x8D, 0x85, 0x30, 0xFE, 0xFF, 0xFF,
                0x49, 0xC7, 0x00, 0x00, 0x00, 0x00, 0x00,
                0x49, 0xC7, 0x40, 0x08, 0x00, 0x00, 0x00, 0x00,
                0x4C, 0x8D, 0x8D, 0x20, 0xFE, 0xFF, 0xFF,
                0x49, 0xC7, 0x01, 0x00, 0x00, 0x00, 0x00,
                0xC7, 0x44, 0x24, 0x28, 0x00, 0x00, 0x00, 0x00,
                0xC7, 0x44, 0x24, 0x30, 0xFF, 0xFF, 0xFF, 0xFF,
                0xC7, 0x44, 0x24, 0x38, 0xFF, 0xFF, 0xFF, 0xFF,
                0x48, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0, // 0x67 + 2 = EmkEventInsCtor
                0xFF, 0xD0,
                0x48, 0x8D, 0x8D, 0xF0, 0xFD, 0xFF, 0xFF,
                0xC7, 0x01, 0xFE, 0xFE, 0xFE, 0xFE, // 0x7A + 2 = GroupId
                0xC7, 0x41, 0x04, 0xFE, 0xFE, 0xFE, 0xFE, // 0x80 + 3 = CommandId
                0x4C, 0x8D, 0x85, 0x50, 0xFE, 0xFF, 0xFF,
                0x49, 0x89, 0x88, cmdOff, 0x00, 0x00, 0x00,
                0x48, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0, // 0x95 + 2 = argsBuf
                0x48, 0x8D, 0x08,
                0x49, 0x89, 0x88, argOff, 0x00, 0x00, 0x00,
                0x48, 0xA1, 0, 0, 0, 0, 0, 0, 0, 0, // 0xA9 + 2 = CSEmkSystem
                0x48, 0x8B, 0x48, 0x28,
                0xB8, 0x0A, 0xD7, 0xA3, 0x3C,
                0x66, 0x0F, 0x6E, 0xC8,
                0x48, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0, // 0xC0 + 2 = EmevdSwitch
                0xFF, 0xD0,
                0x48, 0x8D, 0x8D, 0x50, 0xFE, 0xFF, 0xFF,
                0x48, 0x8B, 0x01,
                0x31, 0xD2,
                0xFF, 0x10,
                0x48, 0x81, 0xC4, 0x08, 0x04, 0x00, 0x00,
                0xC3
            ];
            Buffer.BlockCopy(BitConverter.GetBytes((long)_addresses.EmkEventInsCtor), 0, code, 0x67 + 2, 8);
            Buffer.BlockCopy(BitConverter.GetBytes(groupId), 0, code, 0x7A + 2, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(commandId), 0, code, 0x80 + 3, 4);
            Buffer.BlockCopy(BitConverter.GetBytes((long)argsBuf), 0, code, 0x95 + 2, 8);
            Buffer.BlockCopy(BitConverter.GetBytes((long)_addresses.CSEmkSystem), 0, code, 0xA9 + 2, 8);
            Buffer.BlockCopy(BitConverter.GetBytes((long)_addresses.EmevdSwitch), 0, code, 0xC0 + 2, 8);
            _memory.AllocateAndExecute(code);
        }
        finally
        {
            _memory.FreeMemory(argsBuf);
        }
    }

    private void InstallUpdateCoordsSkipHook()
    {
        if (_addresses.UpdateCoords == 0 || _origUpdateCoords == null || _noclipCave != 0) return;

        var cave = _memory.AllocateNear(_addresses.UpdateCoords, 256);
        if (cave == 0) return;

        if (_profile.IsDs2Engine)
        {
            // Initialize target pos at cave + 0xC0 to current Player pos so first frame doesn't jump
            var startPos = GetPlayerPos() ?? Vector3.Zero;
            nint targetAddr = cave + 0xC0;
            _memory.Write(targetAddr, startPos);
            _memory.Write(targetAddr + 12, 1.0f);

            // DS2 NoClipUpdateCoords: movdqa [rax+0x90], xmm7 (rax = ChrCtrl)
            var ds2 = new List<byte>(192) { 0x51, 0x48, 0xB9 }; // push rcx; movabs rcx, GameManagerImp
            ds2.AddRange(BitConverter.GetBytes((long)_addresses.WorldChrMan));
            ds2.AddRange([0x48, 0x8B, 0x09, 0x48, 0x85, 0xC9]); // mov rcx,[rcx]; test rcx,rcx
            int jzNull = ds2.Count; ds2.AddRange([0x74, 0x00]);
            ds2.AddRange([0x48, 0x3B, 0x81]); ds2.AddRange(BitConverter.GetBytes(_profile.PlayerInsOffset)); // cmp rax,[rcx+0xD0]
            int jePlayer = ds2.Count; ds2.AddRange([0x74, 0x00]);

            int ds2Orig = ds2.Count;
            ds2.Add(0x59); // pop rcx
            ds2.AddRange(_origUpdateCoords);
            int ds2Jmp1 = ds2.Count; ds2.AddRange([0xE9, 0, 0, 0, 0]);

            int ds2Player = ds2.Count;
            // movups xmm7, [rip + rel32 -> targetAddr]
            int movTargetPos = ds2.Count;
            ds2.AddRange([0x0F, 0x10, 0x3D, 0, 0, 0, 0]);
            ds2.AddRange([0x66, 0x0F, 0x7F, 0xB8, 0x90, 0x00, 0x00, 0x00]); // movdqa [rax+0x90], xmm7
            if (_addresses.Ds2HkHardwareInfo != 0)
            {
                ds2.AddRange([0x48, 0xB9]); ds2.AddRange(BitConverter.GetBytes((long)_addresses.Ds2HkHardwareInfo));
                ds2.AddRange([0x48, 0x8B, 0x09, 0x48, 0x85, 0xC9]); int j1 = ds2.Count; ds2.AddRange([0x74, 0x00]);
                ds2.AddRange([0x48, 0x8B, 0x49, 0x58, 0x48, 0x85, 0xC9]); int j2 = ds2.Count; ds2.AddRange([0x74, 0x00]);
                ds2.AddRange([0x48, 0x8B, 0x89, 0xF8, 0x01, 0x00, 0x00, 0x48, 0x85, 0xC9]); int j3 = ds2.Count; ds2.AddRange([0x74, 0x00]);
                ds2.AddRange([0x48, 0x8B, 0x49, 0x18, 0x48, 0x85, 0xC9]); int j4 = ds2.Count; ds2.AddRange([0x74, 0x00]);
                ds2.AddRange([0x48, 0x8B, 0x49, 0x08, 0x48, 0x85, 0xC9]); int j5 = ds2.Count; ds2.AddRange([0x74, 0x00]);
                // Write X, Y, Z to +0x1A0, +0x1B0, +0x1C0
                ds2.AddRange([0x0F, 0x11, 0xB9, 0xA0, 0x01, 0x00, 0x00]); // movups [rcx+0x1A0], xmm7
                ds2.AddRange([0x0F, 0x11, 0xB9, 0xB0, 0x01, 0x00, 0x00]); // movups [rcx+0x1B0], xmm7
                ds2.AddRange([0x0F, 0x11, 0xB9, 0xC0, 0x01, 0x00, 0x00]); // movups [rcx+0x1C0], xmm7
                int hkDone = ds2.Count;
                ds2[j1 + 1] = (byte)(hkDone - (j1 + 2));
                ds2[j2 + 1] = (byte)(hkDone - (j2 + 2));
                ds2[j3 + 1] = (byte)(hkDone - (j3 + 2));
                ds2[j4 + 1] = (byte)(hkDone - (j4 + 2));
                ds2[j5 + 1] = (byte)(hkDone - (j5 + 2));
            }
            ds2.Add(0x59); // pop rcx
            int ds2Jmp2 = ds2.Count; ds2.AddRange([0xE9, 0, 0, 0, 0]);

            ds2[jzNull + 1] = (byte)(ds2Orig - (jzNull + 2));
            ds2[jePlayer + 1] = (byte)(ds2Player - (jePlayer + 2));
            WriteRel32(ds2, movTargetPos + 3, (int)((long)targetAddr - ((long)cave + movTargetPos + 7)));
            nint ds2Ret = _addresses.UpdateCoords + _origUpdateCoords.Length;
            WriteRel32(ds2, ds2Jmp1 + 1, (int)((long)ds2Ret - ((long)cave + ds2Jmp1 + 5)));
            WriteRel32(ds2, ds2Jmp2 + 1, (int)((long)ds2Ret - ((long)cave + ds2Jmp2 + 5)));
            _memory.WriteBytes(cave, ds2.ToArray());

            var ds2Patch = new byte[_origUpdateCoords.Length];
            ds2Patch[0] = 0xE9;
            Buffer.BlockCopy(BitConverter.GetBytes((int)((long)cave - ((long)_addresses.UpdateCoords + 5))), 0, ds2Patch, 1, 4);
            for (int i = 5; i < ds2Patch.Length; i++) ds2Patch[i] = 0x90;
            _memory.WriteBytes(_addresses.UpdateCoords, ds2Patch, protect: true);
            _noclipCave = cave;
            _ds2NoclipTargetAddr = targetAddr;
            _input.SetDs2NoclipTarget(targetAddr, startPos);
            return;
        }

        var code = new List<byte>(128) { 0x50, 0x48, 0xB8 };
        code.AddRange(BitConverter.GetBytes((long)_addresses.WorldChrMan));
        code.AddRange([0x48, 0x8B, 0x00, 0x48, 0x85, 0xC0]);
        int jz1 = code.Count; code.AddRange([0x74, 0x00]);
        code.AddRange([0x48, 0x8B, 0x80]); code.AddRange(BitConverter.GetBytes(_profile.PlayerInsOffset));
        code.AddRange([0x48, 0x85, 0xC0]);
        int jz2 = code.Count; code.AddRange([0x74, 0x00]);
        int jz3 = -1;
        if (_profile.ChrModulesInline)
        {
            // Compare rbx (or rsi) directly against [playerIns + ChrPhysicsModuleOffset] (e.g. Bloodborne +0x628)
            code.AddRange([0x48, 0x3B, _profile.UpdateCoordsUsesRsi ? (byte)0xB0 : (byte)0x98]);
            code.AddRange(BitConverter.GetBytes(_profile.ChrPhysicsModuleOffset));
            code.Add(0x58); // pop rax
        }
        else
        {
            code.AddRange([0x48, 0x8B, 0x80]); code.AddRange(BitConverter.GetBytes(_profile.ChrModulesOffset));
            code.AddRange([0x48, 0x85, 0xC0]);
            jz3 = code.Count; code.AddRange([0x74, 0x00]);
            code.AddRange([0x48, 0x3B, _profile.UpdateCoordsUsesRsi ? (byte)0x70 : (byte)0x58, (byte)_profile.ChrPhysicsModuleOffset, 0x58]);
        }
        int jeSkip = code.Count; code.AddRange([0x74, 0x00]);
        code.AddRange(_origUpdateCoords);
        int jmp1 = code.Count; code.AddRange([0xE9, 0x00, 0x00, 0x00, 0x00]);

        int doOrig = code.Count;
        code.Add(0x58);
        code.AddRange(_origUpdateCoords);
        int jmpOrig = code.Count; code.AddRange([0xE9, 0x00, 0x00, 0x00, 0x00]);

        int skipWrite = code.Count;
        bool useSyncVel = _profile.HavokCoordsOffsets == null || _profile.Id == "ds3" || _profile.IsBbPortEngine;
        nint velAddr = cave + 0xD0;
        nint stepAddr = cave + 0xE0;
        int loadVelPos = -1, loadStepPos = -1;
        if (useSyncVel)
        {
            _memory.Write(velAddr, Vector3.Zero);
            _memory.Write(velAddr + 12, 0f);
            float step = 1f / 60f;
            _memory.Write(stepAddr, step);
            _memory.Write(stepAddr + 4, step);
            _memory.Write(stepAddr + 8, step);
            _memory.Write(stepAddr + 12, 0f);

            byte modRm = _profile.UpdateCoordsUsesRsi ? (byte)0x86 : (byte)0x83;
            code.AddRange([0x48, 0x83, 0xEC, 0x20]);                     // sub rsp, 0x20
            code.AddRange([0x0F, 0x11, 0x04, 0x24]);                     // movups [rsp], xmm0
            code.AddRange([0x0F, 0x11, 0x4C, 0x24, 0x10]);               // movups [rsp+0x10], xmm1
            code.AddRange([0x0F, 0x10, modRm]);                          // movups xmm0, [reg+coordsOff]
            code.AddRange(BitConverter.GetBytes(_profile.ChrPhysicsCoordsOffset));
            loadVelPos = code.Count;
            code.AddRange([0x0F, 0x10, 0x0D, 0, 0, 0, 0]);               // movups xmm1, [rip+velAddr]
            loadStepPos = code.Count;
            code.AddRange([0x0F, 0x59, 0x0D, 0, 0, 0, 0]);               // mulps xmm1, [rip+stepAddr]
            code.AddRange([0x0F, 0x58, 0xC1]);                           // addps xmm0, xmm1
            code.AddRange([0x0F, 0x11, modRm]);                          // movups [reg+coordsOff], xmm0
            code.AddRange(BitConverter.GetBytes(_profile.ChrPhysicsCoordsOffset));
            if (_profile.Id == "ds3")
            {
                // Keep DS3 Havok coords ([rbx+0x170]) synced and disable map collision ([rbx+0x1DC]=1) on the game thread
                code.AddRange([0x0F, 0x11, 0x83, 0x70, 0x01, 0x00, 0x00]); // movups [rbx+0x170], xmm0
                code.AddRange([0xC6, 0x83, 0xDC, 0x01, 0x00, 0x00, 0x01]); // mov byte ptr [rbx+0x1DC], 1 (NoMapHit)
            }
            else if (_profile.IsBbPortEngine)
            {
                // Keep Bloodborne Havok/prev coords (+0x1E0, +0x1F0) synced on the game thread
                code.AddRange([0x0F, 0x11, 0x83, 0xE0, 0x01, 0x00, 0x00]); // movups [rbx+0x1E0], xmm0
                code.AddRange([0x0F, 0x11, 0x83, 0xF0, 0x01, 0x00, 0x00]); // movups [rbx+0x1F0], xmm0
            }
            code.AddRange([0x0F, 0x10, 0x4C, 0x24, 0x10]);               // movups xmm1, [rsp+0x10]
            code.AddRange([0x0F, 0x10, 0x04, 0x24]);                     // movups xmm0, [rsp]
            code.AddRange([0x48, 0x83, 0xC4, 0x20]);                     // add rsp, 0x20
        }
        if (!_profile.NoGravityOnPlayerIns && _profile.NoGravityOffset >= 0)
        {
            code.AddRange([0xC6, _profile.UpdateCoordsUsesRsi ? (byte)0x86 : (byte)0x83]);
            code.AddRange(BitConverter.GetBytes(_profile.NoGravityOffset));
            code.Add(0x01);
        }
        int jmp2 = code.Count; code.AddRange([0xE9, 0x00, 0x00, 0x00, 0x00]);

        code[jz1 + 1] = (byte)(doOrig - (jz1 + 2));
        code[jz2 + 1] = (byte)(doOrig - (jz2 + 2));
        if (jz3 >= 0) code[jz3 + 1] = (byte)(doOrig - (jz3 + 2));
        code[jeSkip + 1] = (byte)(skipWrite - (jeSkip + 2));

        if (loadVelPos >= 0)
            WriteRel32(code, loadVelPos + 3, (int)((long)velAddr - ((long)cave + loadVelPos + 7)));
        if (loadStepPos >= 0)
            WriteRel32(code, loadStepPos + 3, (int)((long)stepAddr - ((long)cave + loadStepPos + 7)));

        nint returnAddr = _addresses.UpdateCoords + _origUpdateCoords.Length;
        nint playerReturnAddr = _profile.IsBbPortEngine ? _addresses.UpdateCoords + 0x20 : returnAddr;
        WriteRel32(code, jmp1 + 1, (int)((long)returnAddr - ((long)cave + jmp1 + 5)));
        WriteRel32(code, jmpOrig + 1, (int)((long)returnAddr - ((long)cave + jmpOrig + 5)));
        WriteRel32(code, jmp2 + 1, (int)((long)playerReturnAddr - ((long)cave + jmp2 + 5)));

        _memory.WriteBytes(cave, code.ToArray());

        var patch = new byte[_origUpdateCoords.Length];
        patch[0] = 0xE9;
        Buffer.BlockCopy(BitConverter.GetBytes((int)((long)cave - ((long)_addresses.UpdateCoords + 5))), 0, patch, 1, 4);
        for (int i = 5; i < patch.Length; i++) patch[i] = 0x90;

        _memory.WriteBytes(_addresses.UpdateCoords, patch, protect: true);
        _noclipCave = cave;
        if (useSyncVel)
            _input.SetSyncNoclipVelocityAddr(velAddr);
    }

    private static void WriteRel32(List<byte> code, int pos, int rel)
    {
        var b = BitConverter.GetBytes(rel);
        for (int i = 0; i < 4; i++) code[pos + i] = b[i];
    }

    private void UninstallUpdateCoordsSkipHook()
    {
        if (_noclipCave == 0) return;
        _ds2NoclipTargetAddr = 0;
        _input.SetDs2NoclipTarget(0, Vector3.Zero);
        _input.SetSyncNoclipVelocityAddr(0);
        if (_addresses.UpdateCoords != 0 && _origUpdateCoords != null)
            _memory.WriteBytes(_addresses.UpdateCoords, _origUpdateCoords, protect: true);
        Thread.Sleep(25);
        _memory.FreeMemory(_noclipCave);
        _noclipCave = 0;
    }

    public void CleanupActiveFeatures()
    {
        _input.StopAll();
        if (_memory.IsAttached && _addresses.IsReady)
        {
            if (IsWarpAnywhereEnabled) ApplyWarpAnywhereMemory(false);
            if (IsUnlockBonfiresEnabled || _savedDsrBonfireFlags != null) ApplyUnlockBonfiresMemory(false);
            if (IsUnlockEverdarksEnabled) ApplyUnlockEverdarksMemory(false);
            if (IsUnlimitedAbilitiesEnabled) ApplyUnlimitedAbilitiesMemory(false);
            if (IsDrawHitboxesEnabled || IsDrawRagdollEnabled || IsDrawCollisionEnabled || IsDrawGeometryEnabled)
            {
                IsDrawHitboxesEnabled = false;
                IsDrawRagdollEnabled = false;
                IsDrawCollisionEnabled = false;
                IsDrawGeometryEnabled = false;
                ApplyDrawHitboxesMemory(false);
                ApplyDrawRagdollMemory(false);
                ApplyDrawCollisionMemory();
            }
            if (_addresses.DebugFont != 0 && _origDebugFont != null)
            {
                Thread.Sleep(25);
                _memory.WriteBytes(_addresses.DebugFont, _origDebugFont, protect: true);
            }
            if (IsHideMapEnabled) ApplyHideMapMemory(false);
            if (IsHideCharactersEnabled) ApplyHideCharactersMemory(false);
            if (IsHideSfxEnabled) ApplyHideSfxMemory(false);
            if (IsHideObjectsEnabled) ApplyHideObjectsMemory(false);
            if (IsHideGrassEnabled) ApplyHideGrassMemory(false);
            if (IsHideExtraObjectsEnabled) ApplyHideExtraObjectsMemory(false);
            if (IsHideHudEnabled) ApplyHideHudMemory(false);
            if (IsNoVignetteEnabled) ApplyCodePatch(_addresses.VignettePatchAddr, _profile.VignettePatch, false);
            if (IsNoBlurEnabled)
            {
                IsNoBlurEnabled = false;
                ApplyFreezeWorldPostProcess(false);
            }
            if (IsNoChromaticAberrationEnabled) ApplyChromaticAberrationMemory(false);
            if (IsNoBlackBarsEnabled) ApplyCodePatch(_addresses.NoBlackBarsPatchAddr, _profile.NoBlackBarsPatch, false);
            if (IsHigherLodsEnabled || _savedLodParamRows.Count > 0) ApplyHigherLodsMemory(false);
            if (_ds2LeKeyWriteAddr != 0) ApplyBlockModHotkeysMemory(false);
            if (IsUnlockFpsEnabled) ApplyUnlockFpsMemory(false);
            if (IsDisableCamAutoRotateEnabled) ApplyDisableCamAutoRotateMemory(false);
            if (_ds2FreeCamLockPatched) ApplyDs2FreeCamLockMemory(false);
            if (_ds3FreeCamLockPatched) ApplyDs3FreeCamLockMemory(false);
            if (_sekiroFreeCamLockPatched) ApplySekiroFreeCamLockMemory(false);
            if (_nrFreeCamLockPatched) ApplyNrFreeCamLockMemory(false);
            if (_erFreeCamLockPatched) ApplyErFreeCamLockMemory(false);
            if (_dsrFreeCamLockPatched) ApplyDsrFreeCamLockMemory(false);
            if (_bbFreeCamLockPatched) ApplyBbFreeCamLockMemory(false);
            if (_savedDs3OmissionDists != null) ApplyDs3FreeCamOmissionFix(false);
            _expeditionWarpCts?.Cancel();
            _bossWarpStage = BossWarpStage.Idle;
            if (IsGodModeEnabled) ApplyGodModeMemory(false);
            if (IsNoHitEnabled || _dsrNoHitCave != 0) ApplyNoHitMemory(false);
            if (IsOneHitKillEnabled)
            {
                IsOneHitKillEnabled = false;
                ApplyOneHitKillMemory(false);
            }
            if (_damageMultCave != 0 || _ds3AtkOrigValues != null)
            {
                ApplyPlayerDamageMultMemory(1.0f);
                if (_damageMultCave != 0 && _profile.DamageMultKind != DamageMultHookKind.DesApplyDamage)
                {
                    Thread.Sleep(25);
                    _memory.FreeMemory(_damageMultCave);
                }
                _damageMultCave = 0;
            }
            _ds3AtkParamTbl = 0;
            _ds3AtkRowOffsets = null;
            _ds3AtkOrigValues = null;
            if (IsInvisibleEnabled) ApplyInvisibleMemory(false);
            if (IsGameSpeedEnabled)
            {
                IsGameSpeedEnabled = false;
                ApplyGameSpeedMemory(false);
            }
            if (IsFreezeWorldEnabled) ToggleFreezeWorld(false);
            if (_dsrStepCave != 0) UpdateDsrWorldStep(forceCleanup: true);
            if (_ds2SpeedCave != 0) UpdateDs2SpeedHook();
            if (_bbSpeedCave != 0) UpdateBbSpeedHook(forceCleanup: true);
            if (_addresses.Ds3ChrSpeedMul != 0)
                _memory.WriteBytes(_addresses.Ds3ChrSpeedMul, [0xF3, 0x0F, 0x59, 0x83, 0x60, 0x09, 0x00, 0x00], protect: true);
            if (_addresses.Ds3BulletUpdate != 0)
                _memory.WriteBytes(_addresses.Ds3BulletUpdate, [0x0F, 0x28, 0xF9], protect: true);
            if (_addresses.Ds3BulletSpawn != 0)
                _memory.WriteBytes(_addresses.Ds3BulletSpawn, [0x40, 0x53, 0x48, 0x83, 0xEC, 0x30], protect: true);
            if (_addresses.Ds3SfxImp != 0)
            {
                nint gxf = _memory.FollowPointer(_addresses.Ds3SfxImp, 0x58, true);
                if (gxf >= 0x10000) _memory.Write(gxf + 0x5D0, 1.0f);
            }
            if (_profile.Id == GameProfile.DarkSouls3.Id && _addresses.ChrDbgFlags != 0)
                _memory.WriteBytes(_addresses.ChrDbgFlags + 0x0B, [0, 0, 0]);
            if (_ds2NoDamageCave != 0) ApplyDs2PlayerNoDamageHook(false);
            if (_ds2FasterMenuCave != 0) ApplyFasterMenuMemory(false);
            if (IsDisableDoubleClickEnabled && SupportsDisableDoubleClick) ApplyDisableDoubleClickMemory(false);
            Target.Cleanup();
            UninstallDsrDebugDrawHooks();
            if (IsFreeCamEnabled) ToggleFreeCam(false);
            if (IsNoclipEnabled) ToggleNoclip(false);
            if (_fovCave != 0 || AppConfig.Current.GetGame(_profile.Id).FovValue > 0f) ApplyFovMemory(0f, restoreDefault: true);
            UpdateDs2MotionBlurBypass();
            StopDs2Overlay();
            StopBbOverlay();
        }
        ResetActiveRuntimeFlags();
    }

    private void ResetActiveRuntimeFlags()
    {
        _input.StopAll();
        IsFreeCamEnabled = false;
        IsCamFollowPlayerEnabled = false;
        IsCamLookAtTargetEnabled = false;
        IsTargetCamEnabled = false;
        _pinnedTargetCamPtr = 0;
        IsNoclipEnabled = false;
        IsFreezeWorldEnabled = false;
        _savedMotionBlur = null;
        _savedDsrBlur = null;
        StateChanged?.Invoke();
    }

    private void SetPlayerInputBlock(bool block)
    {
        if (_addresses.SetActionRequested != 0)
            _memory.WriteBytes(_addresses.SetActionRequested,
                block ? [0x90, 0x90, 0x90, 0x90] : (_origSetActionRequested ?? _profile.SetActionRequestedOriginal),
                protect: true);

        if (_addresses.Ds2PlayerInputBlock != 0)
            _memory.WriteBytes(_addresses.Ds2PlayerInputBlock, block ? [0xEB] : [0x75], protect: true);

        if (_profile.IsDesPortEngine && _profile.DesPadSendDataRva != 0)
        {
            _memory.WriteBytes(_memory.BaseAddress + _profile.DesPadSendDataRva,
                block ? [0xE9, 0x19, 0x12, 0x00, 0x00, 0x90] : [0x0F, 0x84, 0x18, 0x12, 0x00, 0x00],
                protect: true);
            return;
        }

        if (_profile.IsBbPortEngine && _addresses.WorldChrMan != 0)
        {
            var dataFlags = _memory.FollowPointers(_addresses.WorldChrMan, [_profile.PlayerInsOffset, _profile.ChrModulesOffset, _profile.ChrDataModuleOffset, _profile.ChrDataFlagsOffset], false);
            if (dataFlags != 0) _memory.SetBit(dataFlags, 0x20 | 0x40, block); // NoAttack | NoMove
            SetBbGameplayPadMute(block && !IsCamLookAtTargetEnabled);
            return;
        }

        if (_addresses.WorldChrMan != 0 && _profile.ChrNoMoveBit != 0)
        {
            var flagsPtr = _memory.FollowPointers(_addresses.WorldChrMan, [_profile.PlayerInsOffset, _profile.ChrFlagsOffset], false);
            if (flagsPtr != 0) _memory.SetBit(flagsPtr, _profile.ChrNoMoveBit, block);
        }
    }

    private void SetBbGameplayPadMute(bool mute)
    {
        if (!_memory.IsAttached || _profile.FixedPadManRva == 0 || _profile.FixedBbPadKeyRva == 0) return;
        nint pm = _memory.Read<nint>(_memory.BaseAddress + _profile.FixedPadManRva);
        if (pm < 0x10000) return;
        nint tree = _memory.Read<nint>(pm + 0x38);
        if (tree < 0x10000) return;
        nint head = _memory.Read<nint>(tree + 0x08);
        if (head < 0x10000) return;
        nint node = _memory.Read<nint>(head + 0x08); // std::map _Myhead->_Parent
        long targetKey = (long)_memory.BaseAddress + _profile.FixedBbPadKeyRva;
        for (int i = 0; i < 16 && node >= 0x10000 && node != head; i++)
        {
            if (_memory.Read<byte>(node + 0x19) != 0) break; // isNil
            long key = _memory.Read<long>(node + 0x20);
            if (key == targetKey)
            {
                _memory.Write(node + 0x30, mute ? (byte)1 : (byte)0);
                return;
            }
            node = _memory.Read<nint>(node + (targetKey < key ? 0x00 : 0x10));
        }
    }

    private nint GetPlayerIns() =>
        _memory.FollowPointer(_addresses.WorldChrMan, _profile.PlayerInsOffset, true);

    private nint GetChrPhysicsPtr() =>
        _profile.IsDs2Engine
            ? GetPlayerIns()
            : _profile.ChrModulesInline
                ? _memory.FollowPointers(_addresses.WorldChrMan, _profile.PlayerInsOffset, _profile.ChrPhysicsModuleOffset, true)
                : _memory.FollowPointers(_addresses.WorldChrMan, _profile.PlayerInsOffset, _profile.ChrModulesOffset, _profile.ChrPhysicsModuleOffset, true);

    private nint GetDebugCamCoordsPtr() =>
        _profile.IsDirectFollowCamFreeCam || _profile.IsDesPortEngine
            ? _memory.FollowPointers(_addresses.FieldArea, _profile.GameRendOffset, _profile.CamCoordsOffset, false)
            : _memory.FollowPointers(_addresses.FieldArea, _profile.GameRendOffset, _profile.DebugCamOffset, _profile.CamCoordsOffset, false);

    private nint GetDebugCamMatrixPtr() =>
        _profile.IsDirectFollowCamFreeCam || _profile.IsDesPortEngine
            ? _memory.FollowPointers(_addresses.FieldArea, [_profile.GameRendOffset, _profile.DebugCamMatrixOffset], false)
            : _memory.FollowPointers(_addresses.FieldArea, [_profile.GameRendOffset, _profile.DebugCamOffset, _profile.DebugCamMatrixOffset], false);

    private byte[]? ReadActivePlayerCamMatrix()
    {
        if (_addresses.FieldArea == 0 || _profile.ActiveCamMatrixOffsets.Length == 0) return null;
        nint camBase = _memory.FollowPointers(_addresses.FieldArea, _profile.ActiveCamMatrixOffsets, true);
        if (camBase < 0x10000) return null;
        var mat = _memory.ReadBytes(camBase + _profile.ActiveCamMatrixBaseOffset, 64);
        return LooksLikeValidCamMatrix(mat) ? mat : null;
    }

    private static bool LooksLikeValidCamMatrix(byte[] mat)
    {
        if (mat.Length < 64) return false;
        float m00 = BitConverter.ToSingle(mat, 0),  m01 = BitConverter.ToSingle(mat, 4),  m02 = BitConverter.ToSingle(mat, 8);
        float m10 = BitConverter.ToSingle(mat, 16), m11 = BitConverter.ToSingle(mat, 20), m12 = BitConverter.ToSingle(mat, 24);
        float m20 = BitConverter.ToSingle(mat, 32), m21 = BitConverter.ToSingle(mat, 36), m22 = BitConverter.ToSingle(mat, 40);
        float px  = BitConverter.ToSingle(mat, 48), py  = BitConverter.ToSingle(mat, 52), pz  = BitConverter.ToSingle(mat, 56);
        float l0 = m00 * m00 + m01 * m01 + m02 * m02;
        float l1 = m10 * m10 + m11 * m11 + m12 * m12;
        float l2 = m20 * m20 + m21 * m21 + m22 * m22;
        if (float.IsNaN(l0) || float.IsNaN(l1) || float.IsNaN(l2) ||
            float.IsNaN(px) || float.IsNaN(py) || float.IsNaN(pz)) return false;
        if (l0 < 0.85f || l0 > 1.15f || l1 < 0.85f || l1 > 1.15f || l2 < 0.85f || l2 > 1.15f) return false;
        return MathF.Abs(px) < 100000f && MathF.Abs(py) < 100000f && MathF.Abs(pz) < 100000f
               && (MathF.Abs(px) > 0.001f || MathF.Abs(py) > 0.001f || MathF.Abs(pz) > 0.001f);
    }

    private bool CopyPlayerCamToDebugCam(byte[]? mat64)
    {
        if (mat64 == null || mat64.Length < 64) return false;
        nint debugMat = GetDebugCamMatrixPtr();
        if (debugMat < 0x10000) return false;
        _memory.WriteBytes(debugMat, mat64);
        if (_profile.IsDs2Engine && _addresses.FieldArea != 0)
        {
            nint worldCam = _memory.FollowPointers(_addresses.FieldArea, [0x1158], true);
            if (worldCam >= 0x10000) _memory.WriteBytes(worldCam, mat64);
        }
        _input.RequestFreeCamResync();
        _input.ClearPressedKeys();
        return true;
    }

    private Vector3? GetPlayerPos()
    {
        var phys = GetChrPhysicsPtr();
        return phys == 0 ? null : _memory.Read<Vector3>(phys + _profile.ChrPhysicsCoordsOffset);
    }

    public void ToggleIncludeStats(bool enable)
    {
        IsIncludeStatsEnabled = enable;
        AppConfig.Current.GetGame(_profile.Id).SavedIncludeStats = enable;
        AppConfig.Current.Save();
        StateChanged?.Invoke();
    }

    public SavedPositionSlot? GetSavedPosition(int slot) =>
        (uint)slot < 2 ? _savedPositions[slot] : null;

    private int? GetPlayerHp()
    {
        if (!SupportsPlayerStats) return null;
        nint playerIns = GetPlayerIns();
        if (playerIns < 0x10000) return null;
        nint hpAddr = _memory.FollowFromPointer(playerIns, _profile.Target!.HpOffsets, false);
        return hpAddr >= 0x10000 ? _memory.Read<int>(hpAddr) : null;
    }

    public (int Hp, int MaxHp)? GetPlayerHpInfo()
    {
        if (!IsGameLoaded || !SupportsPlayerStats || _profile.Target!.MaxHpOffsets.Length == 0) return null;
        nint playerIns = GetPlayerIns();
        if (playerIns < 0x10000) return null;
        nint hpAddr = _memory.FollowFromPointer(playerIns, _profile.Target.HpOffsets, false);
        nint maxAddr = _memory.FollowFromPointer(playerIns, _profile.Target.MaxHpOffsets, false);
        if (hpAddr < 0x10000 || maxAddr < 0x10000) return null;
        int maxHp = _memory.Read<int>(maxAddr);
        if (maxHp <= 0 || maxHp > 1000000) return null;
        int hp = _memory.Read<int>(hpAddr);
        return (hp, maxHp);
    }

    public void SetPlayerHpPercent(float percent)
    {
        var info = GetPlayerHpInfo();
        if (info == null) return;
        float clampedPct = Math.Max(1f, Math.Min(100f, percent));
        int targetHp = clampedPct >= 99.9f
            ? info.Value.MaxHp
            : Math.Max(1, (int)Math.Round(info.Value.MaxHp * clampedPct / 100.0));
        SetPlayerHp(targetHp);
    }

    private void SetPlayerHp(int hp)
    {
        if (!SupportsPlayerStats) return;
        nint playerIns = GetPlayerIns();
        if (playerIns < 0x10000) return;
        nint hpAddr = _memory.FollowFromPointer(playerIns, _profile.Target!.HpOffsets, false);
        if (hpAddr < 0x10000) return;
        int clamped = Math.Max(1, hp);
        if (_profile.Target.MaxHpOffsets.Length > 0)
        {
            nint maxAddr = _memory.FollowFromPointer(playerIns, _profile.Target.MaxHpOffsets, false);
            if (maxAddr >= 0x10000)
            {
                int maxHp = _memory.Read<int>(maxAddr);
                if (maxHp > 0 && clamped > maxHp) clamped = maxHp;
            }
        }
        _memory.Write(hpAddr, clamped);
    }

    public bool SavePlayerPosition(int slot)
    {
        if ((uint)slot >= 2 || !IsGameLoaded) return false;
        var pos = GetPlayerPos();
        if (pos == null) return false;
        int? hp = IsIncludeStatsEnabled ? GetPlayerHp() : null;
        _savedPositions[slot] = new SavedPositionSlot(pos.Value, hp);
        StateChanged?.Invoke();
        return true;
    }

    public bool RestorePlayerPosition(int slot)
    {
        if ((uint)slot >= 2 || !IsGameLoaded) return false;
        var saved = _savedPositions[slot];
        if (saved == null) return false;
        SetPlayerPos(saved.Position);
        if (saved.Hp.HasValue)
            SetPlayerHp(saved.Hp.Value);
        return true;
    }

    private void SetPlayerPos(Vector3 pos)
    {
        var phys = GetChrPhysicsPtr();
        if (phys == 0) return;
        if (_profile.IsBbPortEngine)
        {
            _input.SyncBbNoclipPos(pos);
            _memory.Write(phys + 0x1E0, pos);
            _memory.Write(phys + 0x1F0, pos);
            _memory.Write(phys + 0x210, (ushort)0x0101);
            _memory.Write(phys + 0x32A, (byte)1);
            return;
        }
        if (_profile.IsDesPortEngine)
        {
            _input.SyncDesNoclipPos(pos);
            _memory.Write(phys + 0x20, pos);
            _memory.Write(phys + 0x30, pos);
            var hk = _memory.Read<nint>(phys + 0x110);
            if (hk >= 0x10000)
            {
                _memory.Write(hk + 0xB8, pos);
                _memory.Write(hk + 0xC8, pos);
                _memory.Write(hk + 0x128, pos);
            }
            return;
        }
        _memory.Write(phys + _profile.ChrPhysicsCoordsOffset, pos);
        if (_profile.IsDs2Engine)
        {
            _input.SyncDs2NoclipPos(pos);
            if (_addresses.Ds2HkHardwareInfo != 0)
            {
                var hkBase = _memory.FollowPointers(_addresses.Ds2HkHardwareInfo, [0x58, 0x1F8, 0x18, 0x08], true);
                if (hkBase != 0)
                {
                    _memory.Write(hkBase + 0x1A0, pos);
                    _memory.Write(hkBase + 0x1B0, pos);
                    _memory.Write(hkBase + 0x1C0, pos);
                }
            }
            return;
        }
        if (_profile.HavokCoordsOffsets != null)
        {
            var havokPtr = _memory.FollowFromPointer(phys, _profile.HavokCoordsOffsets, false);
            if (havokPtr != 0) _memory.Write(havokPtr, pos);
        }
    }

    private void MaintainGodModeHp()
    {
        if (_addresses.WorldChrMan == 0) return;
        int hpOff = _profile.Id == GameProfile.EldenRing.Id ? 0x138 : 0x140;
        int maxHpOff = _profile.Id == GameProfile.EldenRing.Id ? 0x13C : 0x144;
        nint chrData = _memory.FollowPointers(_addresses.WorldChrMan, [_profile.PlayerInsOffset, _profile.ChrModulesOffset, 0x0], true);
        if (chrData >= 0x10000)
        {
            int hp = _memory.Read<int>(chrData + hpOff);
            int maxHp = _memory.Read<int>(chrData + maxHpOff);
            if (hp > 0 && maxHp > 0 && hp < maxHp)
                _memory.Write(chrData + hpOff, maxHp);
        }
    }

    private void OnFastTick()
    {
        if (!_memory.IsAttached) return;
        UpdateDs3CursorClip();
        Target.TickFrozenTargets();

        if (IsGodModeEnabled && (_profile.Id == GameProfile.Nightreign.Id || _profile.Id == GameProfile.EldenRing.Id))
            MaintainGodModeHp();

        var frozenCam = _ds2FrozenCamMat;
        if (frozenCam != null && _profile.IsDs2Engine && IsFreezeWorldEnabled && !IsFreeCamEnabled && _addresses.FieldArea != 0)
        {
            nint worldCam = _memory.FollowPointers(_addresses.FieldArea, [0x1158], true);
            if (worldCam >= 0x10000)
                _memory.WriteBytes(worldCam, frozenCam);
            var m64 = _ds2FrozenCamMat64;
            if (m64 != null)
            {
                nint camMan = _memory.FollowPointers(_addresses.FieldArea, [_profile.GameRendOffset], true);
                if (camMan >= 0x10000)
                {
                    nint op0 = _memory.Read<nint>(camMan + 0x18);
                    nint op2 = _memory.Read<nint>(camMan + 0x28);
                    if (op0 >= 0x10000) _memory.WriteBytes(op0 + _profile.DebugCamMatrixOffset, m64);
                    if (op2 >= 0x10000) _memory.WriteBytes(op2 + _profile.DebugCamMatrixOffset, m64);
                }
            }
        }
    }

    public void Dispose()
    {
        if (ReferenceEquals(App.ActiveEngine, this)) App.ActiveEngine = null;
        CleanupActiveFeatures();
        var ds2Ov = _ds2Overlay;
        var bbOv = _bbOverlay;
        _ds2Overlay = null;
        _bbOverlay = null;
        if (ds2Ov != null || bbOv != null)
        {
            var disp = System.Windows.Application.Current?.Dispatcher;
            if (disp != null && !disp.HasShutdownStarted)
            {
                disp.BeginInvoke(() =>
                {
                    try { ds2Ov?.Stop(); ds2Ov?.Close(); } catch { }
                    try { bbOv?.Stop(); bbOv?.Close(); } catch { }
                });
            }
        }
        _ds2DrawView?.Dispose();
        _ds2DrawMmf?.Dispose();
        _input.Dispose();
        _memory.Dispose();
    }
}
