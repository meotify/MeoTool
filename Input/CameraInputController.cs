using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using FromCam.Core;
using FromCam.Memory;
using FromCam.Services;
using Application = System.Windows.Application;

namespace FromCam.Input;

public sealed class CameraInputController : NativeWindow, IDisposable
{
    private const int WmInput = 0x00FF;
    private const int RidInput = 0x10000003;
    private const int RimTypeMouse = 0;
    private const int RidevInputsink = 0x00000100;

    private const int WhKeyboardLl = 13;
    private const int WhMouseLl = 14;
    private const int WmLButtonDown = 0x0201;
    private const int WmRButtonDown = 0x0204;
    private const int WmMButtonDown = 0x0207;
    private const int WmMouseWheel = 0x020A;
    private const int WmXButtonDown = 0x020B;
    private const int WmKeydown = 0x0100;
    private const int WmKeyup = 0x0101;
    private const int WmSyskeydown = 0x0104;
    private const int WmSyskeyup = 0x0105;
    private const uint InputKeyboard = 1;
    private const uint KeyeventfKeyup = 0x0002;
    private static readonly IntPtr SyntheticKeyUpTag = new(0x4D454F55);

    private const float BaseMouseSensitivity = 0.0025f;
    private const float BaseStickLookSpeed = 2.4f;
    private const float TiltSpeed = 1.5f;
    private const float PitchLimit = 1.55f;

    private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct RawInputDevice { public ushort UsUsagePage, UsUsage; public int DwFlags; public IntPtr HwndTarget; }

    [StructLayout(LayoutKind.Sequential)]
    private struct RawInputHeader { public int DwType, DwSize; public IntPtr HDevice, WParam; }

    [StructLayout(LayoutKind.Sequential)]
    private struct RawMouse { public ushort UsFlags, UsButtonFlags, UsButtonData; public uint UlRawButtons; public int LLastX, LLastY; public uint UlExtraInformation; }

    [StructLayout(LayoutKind.Sequential)]
    private struct RawInput { public RawInputHeader Header; public RawMouse Mouse; }

    [StructLayout(LayoutKind.Sequential)]
    private struct KbdLlHookStruct { public uint VkCode, ScanCode, Flags, Time; public IntPtr DwExtraInfo; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MsLlHookStruct { public int X, Y; public uint MouseData, Flags, Time; public IntPtr DwExtraInfo; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput { public int Dx, Dy; public uint MouseData, DwFlags, Time; public IntPtr DwExtraInfo; }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput { public ushort WVk, WScan; public uint DwFlags, Time; public IntPtr DwExtraInfo; }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion { [FieldOffset(0)] public MouseInput Mi; [FieldOffset(0)] public KeyboardInput Ki; }

    [StructLayout(LayoutKind.Sequential)]
    private struct WinInput { public uint Type; public InputUnion U; }

    [DllImport("user32.dll")] private static extern uint SendInput(uint nInputs, WinInput[] pInputs, int cbSize);
    [DllImport("user32.dll")] private static extern uint MapVirtualKey(uint uCode, uint uMapType);

    [DllImport("user32.dll")] private static extern bool RegisterRawInputDevices(RawInputDevice[] pRawInputDevices, uint uiNumDevices, uint cbSize);
    [DllImport("user32.dll")] private static extern uint GetRawInputData(IntPtr hRawInput, uint uiCommand, IntPtr pData, ref uint pcbSize, uint cbSizeHeader);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vKey);
    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool UnhookWindowsHookEx(IntPtr hhk);
    [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
    [DllImport("winmm.dll")] private static extern uint timeBeginPeriod(uint uPeriod);
    [DllImport("winmm.dll")] private static extern uint timeEndPeriod(uint uPeriod);

    private readonly MemoryClient _memory;
    private readonly LowLevelKeyboardProc _kbProc;
    private readonly LowLevelKeyboardProc _mouseProc;
    private readonly bool[] _pressedKeys = new bool[256];
    private readonly byte[] _matBuf = new byte[64];
    private readonly byte[] _outMat = new byte[64];
    private IntPtr _kbHook = IntPtr.Zero;
    private IntPtr _mouseHook = IntPtr.Zero;

    private GameProfile? _profile;
    private ResolvedAddresses? _addresses;

    private int _accumDx;
    private int _accumDy;
    private int _accumWheel;
    private bool _rawInputRegistered;
    private volatile bool _freeCamActive;
    private volatile bool _freeCamCanControl = true;
    private volatile bool _allowPlayerMove;
    private volatile bool _gameFocused;
    private volatile bool _resyncFreeCam = true;
    private volatile bool _camFollowPlayer;
    private volatile bool _camFollowNeedsInit;
    private volatile bool _camLockAngle;
    private volatile bool _camLookAtTarget;
    private volatile bool _targetCamActive;
    private volatile bool _targetCamNeedsInit;
    private Func<Vector3?>? _getLookAtPos;
    private Func<Vector3?>? _getTargetCamPos;
    private Action<bool>? _onTargetCamDetachedChanged;
    private bool _lastTargetCamDetached;
    private bool _wasDollyPauseKeyDown;
    private bool _wasDollyRestartKeyDown;
    private volatile bool _noclipActive;
    private volatile bool _keysSyncedForActivation;
    private nint _ds2NoclipTargetAddr;
    private nint _syncNoclipVelAddr;
    private Vector3 _ds2NoclipPos;
    private volatile bool _hasDs2NoclipPos;
    private Vector3 _desNoclipPos;
    private volatile bool _hasDesNoclipPos;
    private Vector3 _bbNoclipPos;
    private volatile bool _hasBbNoclipPos;
    private nint _bbNoclipPhysPtr;
    private volatile bool _running;
    private volatile bool _swallowKeys;
    private volatile bool _swallowVerticalOnly;
    private Thread? _thread;

    private readonly object _poseLock = new();
    private Vector3 _livePos;
    private Quaternion _liveRot = Quaternion.Identity;
    private float _liveFov = 48f;
    private bool _hasLivePose;
    private CameraKeyframe? _pendingRestore;
    private Action<float>? _onPathFovChanged;
    private Action<float>? _onWheelFovDelta;
    private Action? _onResetFov;
    private Action? _onFastTick;

    public CameraPathEngine PathEngine { get; } = new();
    public bool IsGamepadConnected { get; private set; }

    public void SetPathFovCallback(Action<float>? cb) => _onPathFovChanged = cb;
    public void SetWheelFovCallback(Action<float>? cb) => _onWheelFovDelta = cb;
    public void SetResetFovCallback(Action? cb) => _onResetFov = cb;
    public void SetFastTickCallback(Action? cb) => _onFastTick = cb;

    public CameraKeyframe? CaptureCurrentKeyframe()
    {
        lock (_poseLock)
        {
            if (!_hasLivePose) return null;
            return new CameraKeyframe(_livePos, _liveRot, _liveFov);
        }
    }

    public void RestoreKeyframe(CameraKeyframe kf)
    {
        lock (_poseLock)
        {
            _pendingRestore = kf;
        }
    }

    public CameraInputController(MemoryClient memory)
    {
        _memory = memory;
        _kbProc = KeyboardHookCallback;
        _mouseProc = MouseHookCallback;
    }

    public void Configure(GameProfile profile, ResolvedAddresses addresses)
    {
        _profile = profile;
        _addresses = addresses;
    }

    public void SetFreeCamActive(bool active)
    {
        _freeCamActive = active;
        _hasLivePose = false;
        if (active) _resyncFreeCam = true;
        else PathEngine.Stop();
        UpdateLoopState();
    }

    public void RequestFreeCamResync() => _resyncFreeCam = true;

    public void SetFreeCamCanControl(bool canControl) => _freeCamCanControl = canControl;

    public void SetAllowPlayerMove(bool allow) => _allowPlayerMove = allow;

    public void SetCamFollowPlayer(bool enable)
    {
        _camFollowPlayer = enable;
        if (enable)
        {
            _targetCamActive = false;
            _camFollowNeedsInit = true;
        }
    }

    public void SetCamLockAngle(bool lockAngle) => _camLockAngle = lockAngle;

    public void SetCamLookAtTarget(bool enable, Func<Vector3?>? getTargetPos)
    {
        _getLookAtPos = enable ? getTargetPos : null;
        _camLookAtTarget = enable;
    }

    public void SetTargetCam(bool enable, Func<Vector3?>? getTargetPos, Action<bool>? onDetachedChanged = null)
    {
        _getTargetCamPos = enable ? getTargetPos : null;
        _onTargetCamDetachedChanged = enable ? onDetachedChanged : null;
        _targetCamActive = enable;
        _lastTargetCamDetached = false;
        if (enable)
        {
            _camFollowPlayer = false;
            _targetCamNeedsInit = true;
        }
    }

    public void SetNoclipActive(bool active)
    {
        _noclipActive = active;
        if (!active)
        {
            _hasDesNoclipPos = false;
            _hasBbNoclipPos = false;
            _bbNoclipPhysPtr = 0;
        }
        UpdateLoopState();
    }

    public void SyncBbNoclipPos(Vector3 pos)
    {
        _bbNoclipPos = pos;
        _hasBbNoclipPos = true;
    }

    public void SyncDesNoclipPos(Vector3 pos)
    {
        _desNoclipPos = pos;
        _hasDesNoclipPos = true;
    }

    public void SyncDs2NoclipPos(Vector3 pos)
    {
        if (!_hasDs2NoclipPos) return;
        _ds2NoclipPos = pos;
        if (_ds2NoclipTargetAddr != 0)
            _memory.Write(_ds2NoclipTargetAddr, pos);
    }

    public void SetDs2NoclipTarget(nint targetAddr, Vector3 startPos)
    {
        _ds2NoclipTargetAddr = targetAddr;
        _ds2NoclipPos = startPos;
        _hasDs2NoclipPos = targetAddr != 0;
    }

    public void SetSyncNoclipVelocityAddr(nint velAddr)
    {
        _syncNoclipVelAddr = velAddr;
    }

    public void ResetNoclipState()
    {
        _hasDesNoclipPos = false;
        _hasBbNoclipPos = false;
        _hasDs2NoclipPos = false;
        _ds2NoclipTargetAddr = 0;
        _syncNoclipVelAddr = 0;
    }

    public void StopAll()
    {
        PathEngine.Stop();
        _freeCamActive = false;
        _camFollowPlayer = false;
        _camLookAtTarget = false;
        _targetCamActive = false;
        _noclipActive = false;
        _hasLivePose = false;
        ResetNoclipState();
        UpdateLoopState();
    }

    public void ClearPressedKeys() => Array.Clear(_pressedKeys, 0, _pressedKeys.Length);

    public void SyncHeldMovementKeys(bool releaseInGame = false)
    {
        ClearPressedKeys();
        var cfg = AppConfig.Current.ActiveGame;
        int[] keys =
        [
            cfg.KeyForward, cfg.KeyBackward, cfg.KeyLeft, cfg.KeyRight,
            cfg.KeyUp, cfg.KeyDown, cfg.KeyFast, cfg.KeySlow,
            cfg.KeyTiltLeft, cfg.KeyTiltRight, cfg.KeyResetTilt
        ];
        var releases = releaseInGame ? new List<WinInput>(keys.Length) : null;
        foreach (int vk in keys)
        {
            if (vk > 0 && vk < 256 && (GetAsyncKeyState(vk) & 0x8000) != 0)
            {
                _pressedKeys[vk] = true;
                if (releases != null)
                {
                    releases.Add(new WinInput
                    {
                        Type = InputKeyboard,
                        U = new InputUnion
                        {
                            Ki = new KeyboardInput
                            {
                                WVk = (ushort)vk,
                                WScan = (ushort)MapVirtualKey((uint)vk, 0),
                                DwFlags = KeyeventfKeyup,
                                DwExtraInfo = SyntheticKeyUpTag
                            }
                        }
                    });
                }
            }
        }
        if (releases != null && releases.Count > 0)
        {
            uint sent = SendInput((uint)releases.Count, releases.ToArray(), Marshal.SizeOf<WinInput>());
            if (sent > 0)
                _keysSyncedForActivation = true;
        }
        else if (releaseInGame)
        {
            _keysSyncedForActivation = true;
        }
    }

    private void UpdateLoopState()
    {
        bool shouldRun = _freeCamActive || _noclipActive;
        if (shouldRun && !_running)
        {
            EnsureRawInputRegistered();
            if (_keysSyncedForActivation)
                _keysSyncedForActivation = false;
            else
                SyncHeldMovementKeys();
            Interlocked.Exchange(ref _accumDx, 0);
            Interlocked.Exchange(ref _accumDy, 0);
            Interlocked.Exchange(ref _accumWheel, 0);
            _running = true;
            InstallKeyboardHook();
            _thread = new Thread(UpdateLoop) { IsBackground = true, Priority = ThreadPriority.AboveNormal };
            _thread.Start();
        }
        else if (!shouldRun && _running)
        {
            _running = false;
            _swallowKeys = false;
            _swallowVerticalOnly = false;
            var t = _thread;
            _thread = null;
            t?.Join(100);
            UninstallKeyboardHook();
            ClearPressedKeys();
        }
    }

    private void InstallKeyboardHook()
    {
        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            if (!_running) return;
            if (_kbHook == IntPtr.Zero)
                _kbHook = SetWindowsHookEx(WhKeyboardLl, _kbProc, IntPtr.Zero, 0);
            if (_mouseHook == IntPtr.Zero)
                _mouseHook = SetWindowsHookEx(WhMouseLl, _mouseProc, IntPtr.Zero, 0);
        });
    }

    private void UninstallKeyboardHook()
    {
        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            if (_kbHook != IntPtr.Zero)
            {
                UnhookWindowsHookEx(_kbHook);
                _kbHook = IntPtr.Zero;
            }
            if (_mouseHook != IntPtr.Zero)
            {
                UnhookWindowsHookEx(_mouseHook);
                _mouseHook = IntPtr.Zero;
            }
        });
    }

    private IntPtr MouseHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && _running && _freeCamActive)
        {
            int msg = wParam.ToInt32();
            if (msg == WmMouseWheel && _gameFocused && !PathEngine.IsPlaying)
            {
                var ms = Marshal.PtrToStructure<MsLlHookStruct>(lParam);
                short delta = unchecked((short)((ms.MouseData >> 16) & 0xFFFF));
                if (delta != 0) Interlocked.Add(ref _accumWheel, delta);
                return (IntPtr)1;
            }
            if (_swallowKeys && _gameFocused)
            {
                if (_profile?.Id == "sekiro" && msg == WmRButtonDown)
                    return (IntPtr)1;
                if ((_profile?.IsDs2Engine == true || _profile?.IsBbPortEngine == true) &&
                    (msg == WmLButtonDown || msg == WmRButtonDown || (msg == WmMButtonDown && !_camLookAtTarget && !_targetCamActive) || msg == WmXButtonDown))
                    return (IntPtr)1;
            }
        }
        return CallNextHookEx(_mouseHook, nCode, wParam, lParam);
    }

    private static int NormalizeVk(int vk) => Core.KeyFormatter.NormalizeVk(vk);

    private static bool IsMovementKey(int vk, GameSettings cfg) =>
        vk == cfg.KeyForward || vk == cfg.KeyBackward ||
        vk == cfg.KeyLeft || vk == cfg.KeyRight ||
        vk == cfg.KeyUp || vk == cfg.KeyDown ||
        vk == cfg.KeyFast || vk == cfg.KeySlow ||
        vk == cfg.KeyTiltLeft || vk == cfg.KeyTiltRight ||
        vk == cfg.KeyResetTilt;

    private IntPtr KeyboardHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && _running)
        {
            int msg = wParam.ToInt32();
            bool isDown = msg == WmKeydown || msg == WmSyskeydown;
            bool isUp = msg == WmKeyup || msg == WmSyskeyup;

            if (isDown || isUp)
            {
                var kb = Marshal.PtrToStructure<KbdLlHookStruct>(lParam);
                if (kb.DwExtraInfo == SyntheticKeyUpTag)
                    return CallNextHookEx(_kbHook, nCode, wParam, lParam);
                int vk = NormalizeVk((int)kb.VkCode);
                var cfg = AppConfig.Current.ActiveGame;
                if (vk > 0 && vk < 256 && IsMovementKey(vk, cfg))
                {
                    if (isUp)
                    {
                        // Always pass KEYUP through so neither Windows nor the game gets stuck keys
                        _pressedKeys[vk] = false;
                        return CallNextHookEx(_kbHook, nCode, wParam, lParam);
                    }

                    if (!_gameFocused)
                        return CallNextHookEx(_kbHook, nCode, wParam, lParam);

                    // Never swallow system modifiers (Shift/Ctrl/Alt) or Alt/Win chords so Steam (Shift+Tab),
                    // NVIDIA App (Alt+Z/Alt+R), and Afterburner/RTSS overlay hotkeys always work.
                    bool isModifier = vk is 0x10 or 0x11 or 0x12;
                    bool altOrWinHeld = (kb.Flags & 0x20) != 0 ||
                        (GetAsyncKeyState(0x12) & 0x8000) != 0 ||
                        (GetAsyncKeyState(0x5B) & 0x8000) != 0 ||
                        (GetAsyncKeyState(0x5C) & 0x8000) != 0;

                    if (_swallowKeys || (_swallowVerticalOnly && (vk == cfg.KeyUp || vk == cfg.KeyDown)))
                    {
                        if (isModifier)
                        {
                            _pressedKeys[vk] = true;
                            return CallNextHookEx(_kbHook, nCode, wParam, lParam);
                        }
                        if (altOrWinHeld)
                            return CallNextHookEx(_kbHook, nCode, wParam, lParam);

                        _pressedKeys[vk] = true;
                        return (IntPtr)1;
                    }
                }
            }
        }
        return CallNextHookEx(_kbHook, nCode, wParam, lParam);
    }

    private void EnsureRawInputRegistered()
    {
        if (_rawInputRegistered) return;
        Application.Current?.Dispatcher.Invoke(() =>
        {
            if (_rawInputRegistered) return;
            if (Handle == IntPtr.Zero) CreateHandle(new CreateParams());

            var rid = new[]
            {
                new RawInputDevice { UsUsagePage = 0x01, UsUsage = 0x02, DwFlags = RidevInputsink, HwndTarget = Handle }
            };
            _rawInputRegistered = RegisterRawInputDevices(rid, 1, (uint)Marshal.SizeOf<RawInputDevice>());
        });
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmInput && _running && _freeCamActive)
        {
            uint size = 0;
            uint headerSize = (uint)Marshal.SizeOf<RawInputHeader>();
            GetRawInputData(m.LParam, RidInput, IntPtr.Zero, ref size, headerSize);
            if (size > 0 && size <= 128)
            {
                unsafe
                {
                    byte* buf = stackalloc byte[(int)size];
                    if (GetRawInputData(m.LParam, RidInput, (IntPtr)buf, ref size, headerSize) == size)
                    {
                        var raw = *(RawInput*)buf;
                        if (raw.Header.DwType == RimTypeMouse)
                        {
                            Interlocked.Add(ref _accumDx, raw.Mouse.LLastX);
                            Interlocked.Add(ref _accumDy, raw.Mouse.LLastY);
                        }
                    }
                }
            }
        }
        base.WndProc(ref m);
    }

    private bool IsGameFocused()
    {
        if (!_memory.IsAttached) return false;
        IntPtr fg = GetForegroundWindow();
        if (fg == IntPtr.Zero) return false;
        GetWindowThreadProcessId(fg, out uint pid);
        return pid == (uint)_memory.ProcessId;
    }

    private bool IsKeyDown(int vk, GameSettings cfg)
    {
        if (vk <= 0 || vk >= 256) return false;
        if (_kbHook != IntPtr.Zero && (_swallowKeys || (_swallowVerticalOnly && (vk == cfg.KeyUp || vk == cfg.KeyDown))))
            return _pressedKeys[vk];
        return _pressedKeys[vk] || (GetAsyncKeyState(vk) & 0x8000) != 0;
    }

    private (float Fwd, float Strafe, float Vert, bool Fast, bool Slow) ReadMoveAxes(GameSettings cfg, GamepadState pad)
    {
        float fwd = pad.LeftY;
        if (IsKeyDown(cfg.KeyForward, cfg)) fwd += 1f;
        if (IsKeyDown(cfg.KeyBackward, cfg)) fwd -= 1f;

        float strafe = pad.LeftX;
        if (IsKeyDown(cfg.KeyRight, cfg)) strafe += 1f;
        if (IsKeyDown(cfg.KeyLeft, cfg)) strafe -= 1f;

        float vert = pad.RightTrigger - pad.LeftTrigger;
        if (IsKeyDown(cfg.KeyUp, cfg)) vert += 1f;
        if (IsKeyDown(cfg.KeyDown, cfg)) vert -= 1f;

        bool fast = IsKeyDown(cfg.KeyFast, cfg) || pad.LeftThumb || pad.ButtonA;
        bool slow = IsKeyDown(cfg.KeySlow, cfg);
        return (fwd, strafe, vert, fast, slow);
    }

    private void UpdateLoop()
    {
        timeBeginPeriod(1);
        try
        {
            var sw = Stopwatch.StartNew();
            double lastTime = sw.Elapsed.TotalSeconds;
            float yaw = 0f, pitch = 0f, roll = 0f;
            Quaternion camRot = Quaternion.Identity;
            Vector3 camPos = default;
            Vector3 followOffset = Vector3.Zero;
            Vector3 smoothFollowAnchor = Vector3.Zero;
            bool hasFollowOffset = false;
            Vector3 targetCamFocus = Vector3.Zero;
            float targetCamDist = 4.5f;
            Vector3 smoothMoveVel = Vector3.Zero;
            float pendingMouseYaw = 0f, pendingMousePitch = 0f;
            float smoothStickYaw = 0f, smoothStickPitch = 0f, smoothRollVel = 0f;
            float currentFov = 0f;
            float lastAppliedFov = -1f;
            float shakeTime = 0f;
            bool hasFreeCamPose = false;
            bool wasControllingFreeCam = false;
            bool wasResetKeyDown = false;

            while (_running)
            {
                double now = sw.Elapsed.TotalSeconds;
                float dt = Compat.Clamp((float)(now - lastTime), 0.0001f, 0.1f);
                lastTime = now;
                shakeTime += dt;

                int dx = Interlocked.Exchange(ref _accumDx, 0);
                int dy = Interlocked.Exchange(ref _accumDy, 0);
                int wheel = Interlocked.Exchange(ref _accumWheel, 0);

                var pad = XInputReader.Poll();
                IsGamepadConnected = pad.Connected;

                var profile = _profile;
                var addr = _addresses;

                if (profile == null || addr == null || !_memory.IsAttached)
                {
                    if (_swallowKeys || _swallowVerticalOnly) ClearPressedKeys();
                    _swallowKeys = false;
                    _swallowVerticalOnly = false;
                    wasControllingFreeCam = false;
                    hasFreeCamPose = false;
                    smoothMoveVel = Vector3.Zero;
                    pendingMouseYaw = pendingMousePitch = 0f;
                    smoothStickYaw = smoothStickPitch = smoothRollVel = 0f;
                    currentFov = 0f;
                    lastAppliedFov = -1f;
                    Thread.Sleep(16);
                    continue;
                }

                _onFastTick?.Invoke();

                bool focused = IsGameFocused();
                _gameFocused = focused;
                if (!focused)
                {
                    if (_swallowKeys || _swallowVerticalOnly) ClearPressedKeys();
                    if (_noclipActive && _syncNoclipVelAddr != 0) _memory.Write(_syncNoclipVelAddr, Vector3.Zero);
                    _swallowKeys = false;
                    _swallowVerticalOnly = false;
                    wasControllingFreeCam = false;

                    var cfgUnfocused = AppConfig.Current.GetGame(profile.Id);
                    if (_freeCamActive && hasFreeCamPose && !_resyncFreeCam)
                    {
                        if (PathEngine.IsPlaying && PathEngine.Sample(dt, cfgUnfocused.CamPathDuration, cfgUnfocused.CamPathLoop, cfgUnfocused.CamPathEasing,
                            out var pPos, out var pRot, out var pFov))
                        {
                            camPos = pPos;
                            camRot = pRot;
                            currentFov = pFov;
                            lastAppliedFov = pFov;
                            SyncEulerFromQuat(camRot, out yaw, out pitch, out roll);
                            _onPathFovChanged?.Invoke(pFov);
                        }
                        else
                        {
                            if (ApplyPendingRestore(ref camPos, ref camRot, ref yaw, ref pitch, ref roll, ref currentFov))
                                lastAppliedFov = currentFov;
                            SyncSmoothedFov(profile, cfgUnfocused, dt, ref currentFov, ref lastAppliedFov);
                        }

                        UpdateLivePoseSnapshot(camPos, camRot, currentFov);
                        WriteFreeCamPoseWithShake(profile, addr, cfgUnfocused, camPos, camRot, currentFov, shakeTime);
                    }
                    else
                    {
                        SyncSmoothedFov(profile, cfgUnfocused, dt, ref currentFov, ref lastAppliedFov);
                    }

                    Thread.Sleep(4);
                    continue;
                }

                if (_freeCamActive)
                {
                    _swallowVerticalOnly = false;
                    if (wheel != 0 && !PathEngine.IsPlaying)
                        _onWheelFovDelta?.Invoke(-(wheel / 120f) * 2.5f);
                    var cfgLoop = AppConfig.Current.ActiveGame;
                    bool resetKeyDown = _swallowKeys && !PathEngine.IsPlaying && IsKeyDown(cfgLoop.KeyResetTilt, cfgLoop);
                    if (resetKeyDown && !wasResetKeyDown)
                        _onResetFov?.Invoke();
                    wasResetKeyDown = resetKeyDown;
                    TickFreeCam(profile, addr, dt, shakeTime, dx, dy, pad,
                        ref camPos, ref camRot, ref yaw, ref pitch, ref roll,
                        ref followOffset, ref smoothFollowAnchor, ref hasFollowOffset, ref targetCamFocus, ref targetCamDist,
                        ref smoothMoveVel, ref pendingMouseYaw, ref pendingMousePitch,
                        ref smoothStickYaw, ref smoothStickPitch, ref smoothRollVel, ref currentFov, ref lastAppliedFov,
                        ref hasFreeCamPose, ref wasControllingFreeCam);
                }
                else if (_noclipActive)
                {
                    _swallowKeys = false;
                    _swallowVerticalOnly = true;
                    wasControllingFreeCam = false;
                    hasFreeCamPose = false;
                    SyncSmoothedFov(profile, AppConfig.Current.GetGame(profile.Id), dt, ref currentFov, ref lastAppliedFov);
                    TickNoclip(profile, addr, dt, pad);
                }
                else
                {
                    hasFreeCamPose = false;
                    SyncSmoothedFov(profile, AppConfig.Current.GetGame(profile.Id), dt, ref currentFov, ref lastAppliedFov);
                }

                Thread.Sleep(PathEngine.IsPlaying ? 1 : 2);
            }
        }
        finally
        {
            timeEndPeriod(1);
            _swallowKeys = false;
            _swallowVerticalOnly = false;
        }
    }

    private nint GetDebugCamPtr(GameProfile p, ResolvedAddresses a) =>
        p.IsDirectFollowCamFreeCam || p.IsDesPortEngine
            ? _memory.FollowPointer(a.FieldArea, p.GameRendOffset, true)
            : _memory.FollowPointers(a.FieldArea, p.GameRendOffset, p.DebugCamOffset, true);

    private void UpdateLivePoseSnapshot(Vector3 pos, Quaternion rot, float fov)
    {
        lock (_poseLock)
        {
            _livePos = pos;
            _liveRot = rot;
            _liveFov = fov;
            _hasLivePose = true;
        }
    }

    private bool ApplyPendingRestore(ref Vector3 camPos, ref Quaternion camRot, ref float yaw, ref float pitch, ref float roll, ref float currentFov)
    {
        CameraKeyframe? pending;
        lock (_poseLock)
        {
            pending = _pendingRestore;
            _pendingRestore = null;
        }
        if (!pending.HasValue) return false;
        camPos = pending.Value.Position;
        camRot = Quaternion.Normalize(pending.Value.Rotation);
        SyncEulerFromQuat(camRot, out yaw, out pitch, out roll);
        if (pending.Value.Fov > 10f)
        {
            currentFov = pending.Value.Fov;
            _onPathFovChanged?.Invoke(currentFov);
        }
        return true;
    }

    private static float SmoothAlpha(float smoothing, float dt)
    {
        float s = Compat.Clamp(smoothing, 0f, 0.96f);
        if (s <= 0.001f) return 1f;
        float rate = (1f - s) * 28f + 0.5f;
        return 1f - MathF.Exp(-rate * dt);
    }

    private void SyncSmoothedFov(GameProfile p, GameSettings cfg, float dt, ref float currentFov, ref float lastAppliedFov)
    {
        // FOV smoothing & memory writing is handled centrally by CameraEngine.SetTargetFovAnimated;
        // keep currentFov synced for camera snapshots and keyframes.
        float targetFov = cfg.FovValue > 0f ? cfg.FovValue : p.DefaultFov;
        if (currentFov <= 1f) currentFov = targetFov;
        float alpha = SmoothAlpha(cfg.CamFovSmoothing, dt);
        currentFov += (targetFov - currentFov) * alpha;
        lastAppliedFov = currentFov;
    }

    private static Quaternion QuatFromEuler(float yaw, float pitch, float roll)
    {
        Quaternion qY = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw);
        Quaternion qP = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -pitch);
        Quaternion qR = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, roll);
        return Quaternion.Normalize(qY * qP * qR);
    }

    private static void SyncEulerFromQuat(Quaternion q, out float yaw, out float pitch, out float roll)
    {
        var right = Vector3.Transform(Vector3.UnitX, q);
        var up = Vector3.Transform(Vector3.UnitY, q);
        var fwd = Vector3.Transform(Vector3.UnitZ, q);
        yaw = MathF.Atan2(fwd.X, fwd.Z);
        pitch = MathF.Asin(Compat.Clamp(fwd.Y, -0.9999f, 0.9999f));
        float r0x = MathF.Cos(yaw), r0z = -MathF.Sin(yaw);
        roll = MathF.Atan2(-(up.X * r0x + up.Z * r0z), right.X * r0x + right.Z * r0z);
    }

    private void WriteFreeCamPoseWithShake(GameProfile p, ResolvedAddresses a, GameSettings cfg,
        Vector3 pos, Quaternion rot, float fovDeg, float shakeTime)
    {
        Vector3 finalPos = pos;
        Quaternion finalRot = rot;

        if (cfg.CamShakeEnabled && cfg.CamShakeAmplitude > 0.001f)
        {
            float amp = cfg.CamShakeAmplitude;
            float f = MathF.Max(0.1f, cfg.CamShakeFrequency);
            float t = shakeTime * f;

            // Smooth handheld multi-octave sinusoidal noise
            float sYaw = (MathF.Sin(t * 1.7f) * 0.6f + MathF.Sin(t * 3.9f + 1.3f) * 0.4f) * 0.018f * amp;
            float sPitch = (MathF.Sin(t * 2.1f + 0.7f) * 0.6f + MathF.Sin(t * 4.7f + 2.1f) * 0.4f) * 0.016f * amp;
            float sRoll = (MathF.Sin(t * 1.3f + 2.4f) * 0.7f + MathF.Sin(t * 3.1f + 0.4f) * 0.3f) * 0.022f * amp;
            Quaternion qShake = QuatFromEuler(sYaw, sPitch, sRoll);
            finalRot = Quaternion.Normalize(finalRot * qShake);

            float pOffX = (MathF.Sin(t * 1.9f + 0.2f) * 0.65f + MathF.Sin(t * 4.3f) * 0.35f) * 0.045f * amp;
            float pOffY = (MathF.Sin(t * 2.3f + 1.5f) * 0.65f + MathF.Sin(t * 5.1f + 1.1f) * 0.35f) * 0.045f * amp;
            float pOffZ = (MathF.Sin(t * 1.5f + 2.8f) * 0.65f + MathF.Sin(t * 3.7f + 0.9f) * 0.35f) * 0.03f * amp;
            finalPos += Vector3.Transform(new Vector3(pOffX, pOffY, pOffZ), rot);
        }

        WriteFreeCamPose(p, a, finalPos, finalRot, fovDeg);
    }

    private void WriteFreeCamPose(GameProfile p, ResolvedAddresses a, Vector3 pos, Quaternion rot, float fovDeg)
    {
        var dbgCam = GetDebugCamPtr(p, a);
        if (dbgCam == 0) return;

        var right = Vector3.Transform(Vector3.UnitX, rot);
        var up = Vector3.Transform(Vector3.UnitY, rot);
        var fwd = Vector3.Transform(Vector3.UnitZ, rot);

        unsafe
        {
            fixed (byte* m = _outMat)
            {
                float* f = (float*)m;
                f[0] = right.X; f[1] = right.Y; f[2] = right.Z; f[3] = 0f;
                f[4] = up.X;    f[5] = up.Y;    f[6] = up.Z;    f[7] = 0f;
                f[8] = fwd.X;   f[9] = fwd.Y;   f[10] = fwd.Z;  f[11] = 0f;
                f[12] = pos.X;  f[13] = pos.Y;  f[14] = pos.Z;  f[15] = 1f;
            }
        }
        _memory.WriteBytes(dbgCam + p.DebugCamMatrixOffset, _outMat);

        if (p.IsDesPortEngine)
        {
            float cfgFov = AppConfig.Current.ActiveGame.FovValue;
            float effFov = fovDeg > 0f ? fovDeg : (cfgFov > 0f ? cfgFov : p.DefaultFov);
            float fovRad = Compat.Clamp(effFov, 15f, 130f) * 0.0174532925f;
            _memory.Write(dbgCam + 0x17C, fovRad);
            _memory.Write(dbgCam + p.CamModeOffset, p.FreeCamEnableMode);
            return;
        }

        if (fovDeg > 0f && MathF.Abs(fovDeg - p.DefaultFov) >= 0.05f)
        {
            float fovRad = Compat.Clamp(fovDeg, 15f, 130f) * 0.0174532925f;
            if (!p.IsDs2Engine)
                _memory.Write(dbgCam + 0x50, fovRad);
        }
        if (p.IsDs2Engine)
        {
            var worldCam = _memory.FollowPointer(a.FieldArea, 0x1158, true);
            if (worldCam != 0)
            {
                _memory.WriteBytes(worldCam, _outMat);
                // Keep DS2 look-at / focal point aligned with camera forward to avoid uneven DoF/focus blur
                var lookAt = new Vector3(pos.X + fwd.X * 5f, pos.Y + fwd.Y * 5f, pos.Z + fwd.Z * 5f);
                _memory.Write(worldCam + 0x40, lookAt);
            }
        }
    }

    private Vector3? ReadPlayerPos(GameProfile p, ResolvedAddresses a)
    {
        var playerIns = _memory.FollowPointer(a.WorldChrMan, p.PlayerInsOffset, true);
        if (playerIns == 0) return null;
        var phys = p.IsDs2Engine
            ? playerIns
            : p.ChrModulesInline
                ? _memory.FollowFromPointer(playerIns, p.ChrPhysicsModuleOffset, true)
                : _memory.FollowFromPointer(playerIns, p.ChrModulesOffset, p.ChrPhysicsModuleOffset, true);
        if (phys == 0) return null;
        return _memory.Read<Vector3>(phys + p.ChrPhysicsCoordsOffset);
    }

    private void TickFreeCam(GameProfile p, ResolvedAddresses a, float dt, float shakeTime, int dx, int dy, GamepadState pad,
        ref Vector3 camPos, ref Quaternion camRot, ref float yaw, ref float pitch, ref float roll,
        ref Vector3 followOffset, ref Vector3 smoothFollowAnchor, ref bool hasFollowOffset, ref Vector3 targetCamFocus, ref float targetCamDist,
        ref Vector3 smoothMoveVel, ref float pendingMouseYaw, ref float pendingMousePitch,
        ref float smoothStickYaw, ref float smoothStickPitch, ref float smoothRollVel, ref float currentFov, ref float lastAppliedFov,
        ref bool hasPose, ref bool wasControlling)
    {
        var dbgCam = GetDebugCamPtr(p, a);
        if (dbgCam == 0) return;

        var cfg = AppConfig.Current.ActiveGame;

        if (!hasPose || _resyncFreeCam)
        {
            if (!_memory.ReadBytesInto(dbgCam + p.DebugCamMatrixOffset, _matBuf, 64)) return;
            var rx = BitConverter.ToSingle(_matBuf, 0);
            var ry = BitConverter.ToSingle(_matBuf, 4);
            var rz = BitConverter.ToSingle(_matBuf, 8);
            var ux = BitConverter.ToSingle(_matBuf, 16);
            var uy = BitConverter.ToSingle(_matBuf, 20);
            var uz = BitConverter.ToSingle(_matBuf, 24);
            var fx = BitConverter.ToSingle(_matBuf, 32);
            var fy = BitConverter.ToSingle(_matBuf, 36);
            var fz = BitConverter.ToSingle(_matBuf, 40);
            camPos = new Vector3(
                BitConverter.ToSingle(_matBuf, 48),
                BitConverter.ToSingle(_matBuf, 52),
                BitConverter.ToSingle(_matBuf, 56));
            yaw = MathF.Atan2(fx, fz);
            pitch = MathF.Asin(Compat.Clamp(fy, -0.999f, 0.999f));
            float r0xInit = MathF.Cos(yaw);
            float r0zInit = -MathF.Sin(yaw);
            roll = MathF.Atan2(-(ux * r0xInit + uz * r0zInit), rx * r0xInit + rz * r0zInit);
            camRot = QuatFromEuler(yaw, pitch, roll);
            currentFov = cfg.FovValue > 0f ? cfg.FovValue : p.DefaultFov;
            smoothMoveVel = Vector3.Zero;
            pendingMouseYaw = pendingMousePitch = 0f;
            smoothStickYaw = smoothStickPitch = smoothRollVel = 0f;
            hasPose = true;
            _resyncFreeCam = false;
        }

        // Dolly camera path playback overrides manual controls
        if (PathEngine.IsPlaying)
        {
            bool spaceDown = _gameFocused && (GetAsyncKeyState(0x20) & 0x8000) != 0;
            if (spaceDown && !_wasDollyPauseKeyDown)
                PathEngine.TogglePause();
            _wasDollyPauseKeyDown = spaceDown;

            bool rDown = _gameFocused && (GetAsyncKeyState(0x52) & 0x8000) != 0;
            if (rDown && !_wasDollyRestartKeyDown)
                PathEngine.Restart();
            _wasDollyRestartKeyDown = rDown;
        }
        else
        {
            _wasDollyPauseKeyDown = false;
            _wasDollyRestartKeyDown = false;
        }

        if (PathEngine.IsPlaying && PathEngine.Sample(dt, cfg.CamPathDuration, cfg.CamPathLoop, cfg.CamPathEasing,
            out var pPos, out var pRot, out var pFov))
        {
            _swallowKeys = false;
            wasControlling = false;
            camPos = pPos;
            camRot = pRot;
            currentFov = pFov;
            SyncEulerFromQuat(camRot, out yaw, out pitch, out roll);
            if (MathF.Abs(pFov - lastAppliedFov) > 0.002f)
            {
                lastAppliedFov = pFov;
                _onPathFovChanged?.Invoke(pFov);
            }
            UpdateLivePoseSnapshot(camPos, camRot, currentFov);
            WriteFreeCamPoseWithShake(p, a, cfg, camPos, camRot, currentFov, shakeTime);
            return;
        }

        if (ApplyPendingRestore(ref camPos, ref camRot, ref yaw, ref pitch, ref roll, ref currentFov))
        {
            lastAppliedFov = currentFov;
            smoothMoveVel = Vector3.Zero;
            pendingMouseYaw = pendingMousePitch = 0f;
            smoothStickYaw = smoothStickPitch = smoothRollVel = 0f;
        }

        SyncSmoothedFov(p, cfg, dt, ref currentFov, ref lastAppliedFov);

        // ─── Target 3rd-Person Camera (follows locked enemy) ─────────────────
        bool targetCamDetached = false;
        if (_targetCamActive)
        {
            var tgtPos = _getTargetCamPos?.Invoke();
            if (tgtPos.HasValue)
            {
                if (_lastTargetCamDetached)
                {
                    _lastTargetCamDetached = false;
                    _onTargetCamDetachedChanged?.Invoke(false);
                }
                bool shouldSwallow = !_allowPlayerMove;
                if (_swallowKeys && !shouldSwallow) ClearPressedKeys();
                _swallowKeys = shouldSwallow;
                wasControlling = false;

                var focus = tgtPos.Value + new Vector3(0f, 1.65f, 0f);
                if (_targetCamNeedsInit || Vector3.DistanceSquared(targetCamFocus, focus) > 1600f)
                {
                    targetCamFocus = focus;
                    if (_targetCamNeedsInit)
                    {
                        targetCamDist = 4.5f;
                        pitch = -0.22f;
                        roll = 0f;
                        camRot = QuatFromEuler(yaw, pitch, roll);
                        pendingMouseYaw = pendingMousePitch = 0f;
                        smoothStickYaw = smoothStickPitch = 0f;
                        _targetCamNeedsInit = false;
                    }
                }
                else
                {
                    // Smoothly glide on dynamic target switch & eliminate 60Hz-vs-500Hz judder
                    float distSq = Vector3.DistanceSquared(targetCamFocus, focus);
                    float rate = distSq > 4f ? 10f : 32f;
                    float tgtAlpha = 1f - MathF.Exp(-rate * dt);
                    targetCamFocus = Vector3.Lerp(targetCamFocus, focus, tgtAlpha);
                }

                if (!_camLockAngle)
                {
                    float lookAlphaT = SmoothAlpha(cfg.CamLookSmoothing, dt);
                    if (dx != 0 || dy != 0)
                    {
                        float mouseSens = BaseMouseSensitivity * cfg.MouseSensitivity;
                        pendingMouseYaw += dx * mouseSens;
                        pendingMousePitch += -dy * mouseSens;
                    }
                    float dYawT = pendingMouseYaw * lookAlphaT;
                    float dPitchT = pendingMousePitch * lookAlphaT;
                    pendingMouseYaw -= dYawT;
                    pendingMousePitch -= dPitchT;

                    float stickSensT = BaseStickLookSpeed * cfg.GamepadStickSensitivity;
                    float targetStickYawT = MathF.Abs(pad.RightX) > 0.001f ? pad.RightX * stickSensT : 0f;
                    float targetStickPitchT = MathF.Abs(pad.RightY) > 0.001f ? pad.RightY * stickSensT : 0f;
                    smoothStickYaw += (targetStickYawT - smoothStickYaw) * lookAlphaT;
                    smoothStickPitch += (targetStickPitchT - smoothStickPitch) * lookAlphaT;
                    dYawT += smoothStickYaw * dt;
                    dPitchT += smoothStickPitch * dt;

                    yaw += dYawT;
                    pitch = Compat.Clamp(pitch + dPitchT, -1.35f, 1.25f);
                    camRot = QuatFromEuler(yaw, pitch, 0f);
                }

                var fwdT = Vector3.Transform(Vector3.UnitZ, camRot);
                camPos = targetCamFocus - fwdT * targetCamDist;
                UpdateLivePoseSnapshot(camPos, camRot, currentFov);
                WriteFreeCamPoseWithShake(p, a, cfg, camPos, camRot, currentFov, shakeTime);
                return;
            }

            // Dynamic Target unlocked: detach to Free Cam while keeping Target Cam armed for next lock-on
            _targetCamNeedsInit = true;
            targetCamDetached = true;
            if (!_lastTargetCamDetached)
            {
                _lastTargetCamDetached = true;
                _onTargetCamDetachedChanged?.Invoke(true);
            }
        }

        // ─── Camera Attached to Player (custom offset 3rd-person / fixed angle) ───
        if (_camFollowPlayer)
        {
            bool shouldSwallow = !_allowPlayerMove;
            if (_swallowKeys && !shouldSwallow) ClearPressedKeys();
            _swallowKeys = shouldSwallow;
            wasControlling = false;

            var playerPos = ReadPlayerPos(p, a);
            if (playerPos.HasValue)
            {
                if (_camFollowNeedsInit || !hasFollowOffset)
                {
                    smoothFollowAnchor = playerPos.Value;
                    followOffset = camPos - smoothFollowAnchor;
                    hasFollowOffset = true;
                    _camFollowNeedsInit = false;
                    pendingMouseYaw = pendingMousePitch = 0f;
                    smoothStickYaw = smoothStickPitch = 0f;
                }
                else if (Vector3.DistanceSquared(smoothFollowAnchor, playerPos.Value) > 25f)
                {
                    smoothFollowAnchor = playerPos.Value;
                }
                else
                {
                    // Tight exponential smoothing (36 Hz) removes 60Hz stepping without lagging behind character model
                    float anchorAlpha = 1f - MathF.Exp(-36f * dt);
                    smoothFollowAnchor = Vector3.Lerp(smoothFollowAnchor, playerPos.Value, anchorAlpha);
                }

                if (_camLookAtTarget)
                {
                    var lookTgt = _getLookAtPos?.Invoke();
                    if (lookTgt.HasValue)
                    {
                        Vector3 aimDir = (lookTgt.Value + new Vector3(0f, 1.35f, 0f)) - (smoothFollowAnchor + followOffset);
                        float dLen = aimDir.Length();
                        if (dLen > 0.05f)
                        {
                            aimDir /= dLen;
                            float desiredYaw = MathF.Atan2(aimDir.X, aimDir.Z);
                            float desiredPitch = MathF.Asin(Compat.Clamp(aimDir.Y, -0.99f, 0.99f));
                            float alpha = 1f - MathF.Exp(-20f * dt);
                            float dyaw = desiredYaw - yaw;
                            while (dyaw > (float)Math.PI) dyaw -= 2f * (float)Math.PI;
                            while (dyaw < -(float)Math.PI) dyaw += 2f * (float)Math.PI;
                            yaw += dyaw * alpha;
                            pitch += (desiredPitch - pitch) * alpha;
                            camRot = QuatFromEuler(yaw, pitch, roll);
                        }
                    }
                }
                else if (!_camLockAngle)
                {
                    float lookAlphaF = SmoothAlpha(cfg.CamLookSmoothing, dt);
                    if (dx != 0 || dy != 0)
                    {
                        float mouseSens = BaseMouseSensitivity * cfg.MouseSensitivity;
                        pendingMouseYaw += dx * mouseSens;
                        pendingMousePitch += -dy * mouseSens;
                    }
                    float dYawF = pendingMouseYaw * lookAlphaF;
                    float dPitchF = pendingMousePitch * lookAlphaF;
                    pendingMouseYaw -= dYawF;
                    pendingMousePitch -= dPitchF;

                    float stickSensF = BaseStickLookSpeed * cfg.GamepadStickSensitivity;
                    float targetStickYawF = MathF.Abs(pad.RightX) > 0.001f ? pad.RightX * stickSensF : 0f;
                    float targetStickPitchF = MathF.Abs(pad.RightY) > 0.001f ? pad.RightY * stickSensF : 0f;
                    smoothStickYaw += (targetStickYawF - smoothStickYaw) * lookAlphaF;
                    smoothStickPitch += (targetStickPitchF - smoothStickPitch) * lookAlphaF;
                    dYawF += smoothStickYaw * dt;
                    dPitchF += smoothStickPitch * dt;

                    if (MathF.Abs(dYawF) > 1e-6f || MathF.Abs(dPitchF) > 1e-6f)
                    {
                        float newPitch = Compat.Clamp(pitch + dPitchF, -PitchLimit, PitchLimit);
                        float appliedPitch = newPitch - pitch;
                        yaw += dYawF;
                        pitch = newPitch;

                        // Orbit followOffset around playerPos (yaw around world Up, pitch around camera Right)
                        var qYaw = Quaternion.CreateFromAxisAngle(Vector3.UnitY, dYawF);
                        followOffset = Vector3.Transform(followOffset, qYaw);
                        var rightAxis = Vector3.Transform(Vector3.UnitX, QuatFromEuler(yaw, 0f, 0f));
                        var qPitch = Quaternion.CreateFromAxisAngle(rightAxis, -appliedPitch);
                        followOffset = Vector3.Transform(followOffset, qPitch);

                        camRot = QuatFromEuler(yaw, pitch, roll);
                    }
                }

                camPos = smoothFollowAnchor + followOffset;
            }

            UpdateLivePoseSnapshot(camPos, camRot, currentFov);
            WriteFreeCamPoseWithShake(p, a, cfg, camPos, camRot, currentFov, shakeTime);
            return;
        }
        hasFollowOffset = false;

        bool canControl;
        if (targetCamDetached)
        {
            canControl = true;
        }
        else if (p.IsDirectFollowCamFreeCam || p.FreeCamAllowMoveMode == p.FreeCamEnableMode)
        {
            canControl = _freeCamCanControl;
        }
        else
        {
            var camModePtr = _memory.FollowPointers(a.FieldArea, p.GameRendOffset, p.CamModeOffset, false);
            canControl = camModePtr != 0 && _memory.Read<byte>(camModePtr) == p.FreeCamEnableMode;
        }

        if (!canControl)
        {
            if (_swallowKeys) ClearPressedKeys();
            _swallowKeys = false;
            wasControlling = false;
            UpdateLivePoseSnapshot(camPos, camRot, currentFov);
            WriteFreeCamPoseWithShake(p, a, cfg, camPos, camRot, currentFov, shakeTime);
            return;
        }

        _swallowKeys = true;

        if (!wasControlling)
        {
            dx = 0;
            dy = 0;
            pendingMouseYaw = pendingMousePitch = 0f;
            wasControlling = true;
        }

        float lookAlpha = SmoothAlpha(cfg.CamLookSmoothing, dt);

        if (_camLockAngle)
        {
            pendingMouseYaw = pendingMousePitch = 0f;
            smoothStickYaw = smoothStickPitch = smoothRollVel = 0f;
        }
        else
        {
            // Mouse deltas: accumulate and smoothly drain (avoids dx/dt spikes)
            if (dx != 0 || dy != 0)
            {
                float mouseSens = BaseMouseSensitivity * cfg.MouseSensitivity;
                pendingMouseYaw += dx * mouseSens;
                pendingMousePitch += -dy * mouseSens;
            }
            float dYaw = pendingMouseYaw * lookAlpha;
            float dPitch = pendingMousePitch * lookAlpha;
            pendingMouseYaw -= dYaw;
            pendingMousePitch -= dPitch;

            // Controller stick + roll velocities
            float stickSens = BaseStickLookSpeed * cfg.GamepadStickSensitivity;
            float targetStickYaw = MathF.Abs(pad.RightX) > 0.001f ? pad.RightX * stickSens : 0f;
            float targetStickPitch = MathF.Abs(pad.RightY) > 0.001f ? pad.RightY * stickSens : 0f;
            smoothStickYaw += (targetStickYaw - smoothStickYaw) * lookAlpha;
            smoothStickPitch += (targetStickPitch - smoothStickPitch) * lookAlpha;
            dYaw += smoothStickYaw * dt;
            dPitch += smoothStickPitch * dt;

            bool resetTilt = IsKeyDown(cfg.KeyResetTilt, cfg) || (!_camLookAtTarget && !_targetCamActive && pad.RightThumb);
            float targetRollVel = 0f;
            if (!resetTilt)
            {
                if (IsKeyDown(cfg.KeyTiltLeft, cfg) || pad.LeftShoulder) targetRollVel += TiltSpeed;
                if (IsKeyDown(cfg.KeyTiltRight, cfg) || pad.RightShoulder) targetRollVel -= TiltSpeed;
            }
            smoothRollVel += (targetRollVel - smoothRollVel) * lookAlpha;
            float dRoll = smoothRollVel * dt;

            if (resetTilt)
            {
                SyncEulerFromQuat(camRot, out yaw, out pitch, out _);
                roll = 0f;
                smoothRollVel = 0f;
                camRot = QuatFromEuler(yaw, pitch, 0f);
            }
            else if (cfg.CamUnlimitedRotation)
            {
                if (MathF.Abs(dYaw) > 1e-6f || MathF.Abs(dPitch) > 1e-6f || MathF.Abs(dRoll) > 1e-6f)
                {
                    Quaternion dq = QuatFromEuler(dYaw, dPitch, dRoll);
                    camRot = Quaternion.Normalize(camRot * dq);
                    SyncEulerFromQuat(camRot, out yaw, out pitch, out roll);
                }
            }
            else
            {
                yaw += dYaw;
                pitch = Compat.Clamp(pitch + dPitch, -PitchLimit, PitchLimit);
                roll += dRoll;
                camRot = QuatFromEuler(yaw, pitch, roll);
            }
        }

        var right = Vector3.Transform(Vector3.UnitX, camRot);
        var fwd = Vector3.Transform(Vector3.UnitZ, camRot);
        var upAxis = cfg.CamUnlimitedRotation ? Vector3.Transform(Vector3.UnitY, camRot) : Vector3.UnitY;

        var (fwdIn, strafeIn, vertIn, fast, slow) = ReadMoveAxes(cfg, pad);
        Vector3 targetVel = Vector3.Zero;
        if (MathF.Abs(fwdIn) > 0.001f || MathF.Abs(strafeIn) > 0.001f || MathF.Abs(vertIn) > 0.001f)
        {
            float speedMul = fast ? cfg.FreeCamFastMultiplier : (slow ? 0.25f : 1f);
            float speed = cfg.FreeCamSpeed * speedMul;
            Vector3 dir = fwd * fwdIn + right * strafeIn + upAxis * vertIn;
            float len = dir.Length();
            if (len > 1f) dir /= len;
            targetVel = dir * speed;
        }

        float moveAlpha = SmoothAlpha(cfg.CamMoveSmoothing, dt);
        smoothMoveVel += (targetVel - smoothMoveVel) * moveAlpha;
        camPos += smoothMoveVel * dt;

        // Free Cam Look-At Target: continuously aims Free Cam toward the locked target while flying freely
        if (_camLookAtTarget)
        {
            var lookTgt = _getLookAtPos?.Invoke();
            if (lookTgt.HasValue)
            {
                Vector3 aimDir = (lookTgt.Value + new Vector3(0f, 1.35f, 0f)) - camPos;
                float dLen = aimDir.Length();
                if (dLen > 0.05f)
                {
                    aimDir /= dLen;
                    float desiredYaw = MathF.Atan2(aimDir.X, aimDir.Z);
                    float desiredPitch = MathF.Asin(Compat.Clamp(aimDir.Y, -0.99f, 0.99f));
                    float alpha = 1f - MathF.Exp(-20f * dt);
                    float dyaw = desiredYaw - yaw;
                    while (dyaw > (float)Math.PI) dyaw -= 2f * (float)Math.PI;
                    while (dyaw < -(float)Math.PI) dyaw += 2f * (float)Math.PI;
                    yaw += dyaw * alpha;
                    pitch += (desiredPitch - pitch) * alpha;
                    camRot = QuatFromEuler(yaw, pitch, roll);
                }
            }
        }

        UpdateLivePoseSnapshot(camPos, camRot, currentFov);
        WriteFreeCamPoseWithShake(p, a, cfg, camPos, camRot, currentFov, shakeTime);
    }

    private void TickNoclip(GameProfile p, ResolvedAddresses a, float dt, GamepadState pad)
    {
        float safeDt = Math.Min(dt, 0.02f);

        var playerIns = _memory.FollowPointer(a.WorldChrMan, p.PlayerInsOffset, true);
        if (playerIns == 0) return;

        var physicsPtr = p.IsDs2Engine
            ? playerIns
            : _memory.FollowFromPointer(playerIns, p.ChrModulesOffset, p.ChrPhysicsModuleOffset, true);
        if (physicsPtr == 0) return;

        if (p.IsDs2Engine)
        {
            var gravBase = _memory.FollowFromPointer(playerIns, 0x100, true);
            if (gravBase != 0) _memory.Write(gravBase + p.NoGravityOffset, (byte)1);
        }
        else if (p.NoGravityOnPlayerIns)
            _memory.SetBit(playerIns + p.NoGravityOffset, p.NoGravityBit, true);
        else if (p.NoGravityOffset >= 0)
            _memory.Write(physicsPtr + p.NoGravityOffset, (byte)1);

        if (p.Id == "ds3")
            _memory.Write(physicsPtr + 0x1B0, 0f);
        else if (p.IsBbPortEngine)
        {
            // Keep DisableMapHit ([[Player+0x58]+0x114] bit 0x80) set during noclip
            var ctrl = _memory.Read<nint>(playerIns + 0x58);
            if (ctrl >= 0x10000) _memory.SetBit(ctrl + 0x114, 0x80, true);
        }

        var camBase = _memory.FollowPointers(a.FieldArea, p.ActiveCamMatrixOffsets, true);
        if (camBase == 0 || !_memory.ReadBytesInto(camBase + p.ActiveCamMatrixBaseOffset, _matBuf, 48)) return;

        float rx = BitConverter.ToSingle(_matBuf, 0);
        float ry = BitConverter.ToSingle(_matBuf, 4);
        float rz = BitConverter.ToSingle(_matBuf, 8);
        float fx = BitConverter.ToSingle(_matBuf, 32);
        float fy = BitConverter.ToSingle(_matBuf, 36);
        float fz = BitConverter.ToSingle(_matBuf, 40);

        if (MathF.Abs(fx) + MathF.Abs(fy) + MathF.Abs(fz) < 0.01f)
        {
            fx = 0f; fy = 0f; fz = 1f; rx = 1f; ry = 0f; rz = 0f;
        }

        var cfg = AppConfig.Current.ActiveGame;
        var (fwd, strafe, vert, fast, slow) = ReadMoveAxes(cfg, pad);
        float noclipMul = fast ? cfg.FreeCamFastMultiplier : (slow ? 0.25f : 1f);

        // Synchronous game-thread noclip (Elden Ring / Nightreign / Sekiro):
        // Write desired velocity into the UpdateCoords hook cave so all position updates
        // happen on the game thread after map origin shifts (zero race conditions / teleports).
        if (_syncNoclipVelAddr != 0)
        {
            if (MathF.Abs(fwd) < 0.001f && MathF.Abs(strafe) < 0.001f && MathF.Abs(vert) < 0.001f)
            {
                _memory.Write(_syncNoclipVelAddr, Vector3.Zero);
                return;
            }
            float spd = cfg.NoclipSpeed * noclipMul;
            float vx = fx * fwd + rx * strafe;
            float vy = fy * fwd + ry * strafe + vert;
            float vz = fz * fwd + rz * strafe;
            float vlen = MathF.Sqrt(vx * vx + vy * vy + vz * vz);
            if (vlen > 1f) { vx /= vlen; vy /= vlen; vz /= vlen; }
            _memory.Write(_syncNoclipVelAddr, new Vector3(vx * spd, vy * spd, vz * spd));
            return;
        }

        if (p.IsDesPortEngine)
        {
            if (!_hasDesNoclipPos)
            {
                _desNoclipPos = _memory.Read<Vector3>(physicsPtr + 0x20);
                _hasDesNoclipPos = true;
            }
            if (MathF.Abs(fwd) >= 0.001f || MathF.Abs(strafe) >= 0.001f || MathF.Abs(vert) >= 0.001f)
            {
                float desSpeed = cfg.NoclipSpeed * noclipMul;
                float dmx = fx * fwd + rx * strafe;
                float dmy = fy * fwd + ry * strafe + vert;
                float dmz = fz * fwd + rz * strafe;
                float dlen = MathF.Sqrt(dmx * dmx + dmy * dmy + dmz * dmz);
                if (dlen > 1f) { dmx /= dlen; dmy /= dlen; dmz /= dlen; }
                _desNoclipPos.X += dmx * desSpeed * safeDt;
                _desNoclipPos.Y += dmy * desSpeed * safeDt;
                _desNoclipPos.Z += dmz * desSpeed * safeDt;
            }
            _memory.Write(physicsPtr + 0x20, _desNoclipPos);
            _memory.Write(physicsPtr + 0x30, _desNoclipPos);
            var hk = _memory.Read<nint>(physicsPtr + 0x110);
            if (hk >= 0x10000)
            {
                _memory.Write(hk + 0xB8, _desNoclipPos);
                _memory.Write(hk + 0xC8, _desNoclipPos);
                _memory.Write(hk + 0x128, _desNoclipPos);
            }
            return;
        }

        if (p.IsBbPortEngine)
        {
            if (!_hasBbNoclipPos || _bbNoclipPhysPtr != physicsPtr)
            {
                _bbNoclipPos = _memory.Read<Vector3>(physicsPtr + p.ChrPhysicsCoordsOffset);
                _bbNoclipPhysPtr = physicsPtr;
                _hasBbNoclipPos = true;
            }
            if (MathF.Abs(fwd) >= 0.001f || MathF.Abs(strafe) >= 0.001f || MathF.Abs(vert) >= 0.001f)
            {
                float bbSpeed = cfg.NoclipSpeed * noclipMul;
                float bmx = fx * fwd + rx * strafe;
                float bmy = fy * fwd + ry * strafe + vert;
                float bmz = fz * fwd + rz * strafe;
                float blen = MathF.Sqrt(bmx * bmx + bmy * bmy + bmz * bmz);
                if (blen > 1f) { bmx /= blen; bmy /= blen; bmz /= blen; }
                _bbNoclipPos.X += bmx * bbSpeed * safeDt;
                _bbNoclipPos.Y += bmy * bbSpeed * safeDt;
                _bbNoclipPos.Z += bmz * bbSpeed * safeDt;
            }
            // Bloodborne native SprjChrPhysicsModule::Warp (+0x1E0/+0x1F0 + warp flags +0x210/+0x32A)
            _memory.Write(physicsPtr + 0x1E0, _bbNoclipPos);
            _memory.Write(physicsPtr + 0x1F0, _bbNoclipPos);
            _memory.Write(physicsPtr + 0x210, (ushort)0x0101);
            _memory.Write(physicsPtr + 0x32A, (byte)1);
            return;
        }

        if (MathF.Abs(fwd) < 0.001f && MathF.Abs(strafe) < 0.001f && MathF.Abs(vert) < 0.001f) return;

        float speed = cfg.NoclipSpeed * noclipMul;
        float mx = fx * fwd + rx * strafe;
        float my = fy * fwd + ry * strafe + vert;
        float mz = fz * fwd + rz * strafe;
        float len = MathF.Sqrt(mx * mx + my * my + mz * mz);
        if (len > 1f) { mx /= len; my /= len; mz /= len; }

        if (p.IsDs2Engine && _ds2NoclipTargetAddr != 0 && _hasDs2NoclipPos)
        {
            _ds2NoclipPos.X += mx * speed * safeDt;
            _ds2NoclipPos.Y += my * speed * safeDt;
            _ds2NoclipPos.Z += mz * speed * safeDt;
            _memory.Write(_ds2NoclipTargetAddr, _ds2NoclipPos);
            return;
        }

        var pos = _memory.Read<Vector3>(physicsPtr + p.ChrPhysicsCoordsOffset);
        pos.X += mx * speed * safeDt;
        pos.Y += my * speed * safeDt;
        pos.Z += mz * speed * safeDt;
        _memory.Write(physicsPtr + p.ChrPhysicsCoordsOffset, pos);
        if (p.IsDs2Engine)
        {
            if (a.Ds2HkHardwareInfo != 0)
            {
                var hkBase = _memory.FollowPointers(a.Ds2HkHardwareInfo, [0x58, 0x1F8, 0x18, 0x08], true);
                if (hkBase != 0)
                {
                    _memory.Write(hkBase + 0x1A0, pos);
                    _memory.Write(hkBase + 0x1B0, pos);
                    _memory.Write(hkBase + 0x1C0, pos);
                }
            }
        }
        else if (p.HavokCoordsOffsets != null)
        {
            var havokPtr = _memory.FollowFromPointer(physicsPtr, p.HavokCoordsOffsets, false);
            if (havokPtr != 0) _memory.Write(havokPtr, pos);
        }
    }

    public void Dispose()
    {
        StopAll();
        if (Handle != IntPtr.Zero)
        {
            Application.Current?.Dispatcher.Invoke(() =>
            {
                if (Handle != IntPtr.Zero) DestroyHandle();
            });
        }
    }
}
