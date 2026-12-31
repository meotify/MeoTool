using System.Diagnostics;
using System.Runtime.InteropServices;

namespace FromCam.Input;

public readonly struct GamepadState
{
    public bool Connected { get; init; }
    public float LeftX { get; init; }
    public float LeftY { get; init; }
    public float RightX { get; init; }
    public float RightY { get; init; }
    public float LeftTrigger { get; init; }
    public float RightTrigger { get; init; }
    public bool LeftShoulder { get; init; }
    public bool RightShoulder { get; init; }
    public bool LeftThumb { get; init; }
    public bool RightThumb { get; init; }
    public bool ButtonA { get; init; }
}

public static class XInputReader
{
    private const ushort XInputGamepadLeftThumb = 0x0040;
    private const ushort XInputGamepadRightThumb = 0x0080;
    private const ushort XInputGamepadLeftShoulder = 0x0100;
    private const ushort XInputGamepadRightShoulder = 0x0200;
    private const ushort XInputGamepadA = 0x1000;

    [StructLayout(LayoutKind.Sequential)]
    private struct XInputGamepad
    {
        public ushort wButtons;
        public byte bLeftTrigger;
        public byte bRightTrigger;
        public short sThumbLX;
        public short sThumbLY;
        public short sThumbRX;
        public short sThumbRY;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XInputState
    {
        public uint dwPacketNumber;
        public XInputGamepad Gamepad;
    }

    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")]
    private static extern uint XInputGetState14(uint dwUserIndex, out XInputState pState);

    [DllImport("xinput9_1_0.dll", EntryPoint = "XInputGetState")]
    private static extern uint XInputGetState910(uint dwUserIndex, out XInputState pState);

    private static bool _useFallback;
    private static int _connectedIndex = -1;
    private static long _lastScanTicks;

    public static GamepadState Poll()
    {
        if (_connectedIndex >= 0)
        {
            if (TryReadSlot((uint)_connectedIndex, out var activeState))
                return ToGamepadState(activeState.Gamepad);
            _connectedIndex = -1;
            _lastScanTicks = Stopwatch.GetTimestamp();
            return default;
        }

        long now = Stopwatch.GetTimestamp();
        if (now - _lastScanTicks < Stopwatch.Frequency / 2) // Scan disconnected slots at most every 500ms
            return default;
        _lastScanTicks = now;

        for (uint i = 0; i < 4; i++)
        {
            if (!TryReadSlot(i, out var state)) continue;
            _connectedIndex = (int)i;
            return ToGamepadState(state.Gamepad);
        }

        return default;
    }

    private static bool TryReadSlot(uint index, out XInputState state)
    {
        state = default;
        try
        {
            uint res = _useFallback ? XInputGetState910(index, out state) : XInputGetState14(index, out state);
            return res == 0;
        }
        catch (DllNotFoundException)
        {
            if (_useFallback) return false;
            _useFallback = true;
            try { return XInputGetState910(index, out state) == 0; }
            catch { return false; }
        }
    }

    private static GamepadState ToGamepadState(XInputGamepad g) => new()
    {
        Connected = true,
        LeftX = ApplyDeadzone(g.sThumbLX / 32767f, 0.22f),
        LeftY = ApplyDeadzone(g.sThumbLY / 32767f, 0.22f),
        RightX = ApplyDeadzone(g.sThumbRX / 32767f, 0.22f),
        RightY = ApplyDeadzone(g.sThumbRY / 32767f, 0.22f),
        LeftTrigger = ApplyDeadzone(g.bLeftTrigger / 255f, 0.08f),
        RightTrigger = ApplyDeadzone(g.bRightTrigger / 255f, 0.08f),
        LeftShoulder = (g.wButtons & XInputGamepadLeftShoulder) != 0,
        RightShoulder = (g.wButtons & XInputGamepadRightShoulder) != 0,
        LeftThumb = (g.wButtons & XInputGamepadLeftThumb) != 0,
        RightThumb = (g.wButtons & XInputGamepadRightThumb) != 0,
        ButtonA = (g.wButtons & XInputGamepadA) != 0
    };

    private static float ApplyDeadzone(float value, float deadzone)
    {
        float abs = MathF.Abs(value);
        if (abs < deadzone) return 0f;
        float scaled = (abs - deadzone) / (1f - deadzone);
        return MathF.CopySign(FromCam.Core.Compat.Clamp(scaled, 0f, 1f), value);
    }
}
