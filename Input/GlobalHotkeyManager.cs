using System.Runtime.InteropServices;

namespace FromCam.Input;

public sealed class GlobalHotkeyManager : IDisposable
{
    private const int WhKeyboardLl = 13;
    private const int WmKeydown = 0x0100;
    private const int WmKeyup = 0x0101;
    private const int WmSyskeydown = 0x0104;
    private const int WmSyskeyup = 0x0105;

    private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct KbdLlHookStruct
    {
        public uint VkCode;
        public uint ScanCode;
        public uint Flags;
        public uint Time;
        public IntPtr DwExtraInfo;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    private const uint LlkhfAltdown = 0x20;
    private const int VkControl = 0x11;
    private const int VkMenu = 0x12;
    private const int VkLMenu = 0xA4;
    private const int VkRMenu = 0xA5;
    private const int VkLWin = 0x5B;
    private const int VkRWin = 0x5C;

    private readonly LowLevelKeyboardProc _proc;
    private readonly Dictionary<string, (Func<int> GetVk, Action Callback)> _bindings = new();
    private readonly Dictionary<int, Action> _ctrlChords = new();
    private Dictionary<int, Action> _vkLookup = new();
    private readonly HashSet<int> _heldKeys = new();
    private readonly HashSet<int> _swallowedKeys = new();
    private IntPtr _hook = IntPtr.Zero;

    public Func<int, bool>? ShouldSwallowKey { get; set; }
    public Func<bool>? CanTriggerHotkey { get; set; }

    private bool _isSuspended;
    public bool IsSuspended
    {
        get => _isSuspended;
        set
        {
            _isSuspended = value;
            if (value)
            {
                _heldKeys.Clear();
                _swallowedKeys.Clear();
            }
        }
    }

    public GlobalHotkeyManager()
    {
        _proc = HookCallback;
    }

    public void Register(string id, Func<int> getVk, Action callback)
    {
        _bindings[id] = (getVk, callback);
    }

    public void RegisterCtrlChord(int vk, Action callback)
    {
        _ctrlChords[vk] = callback;
    }

    public void RebuildCache()
    {
        var map = new Dictionary<int, Action>(_bindings.Count);
        foreach (var (_, (getVk, callback)) in _bindings)
        {
            int vk = Core.KeyFormatter.NormalizeVk(getVk());
            if (vk != 0 && !map.ContainsKey(vk))
                map[vk] = callback;
        }
        _vkLookup = map;
    }

    public void Start()
    {
        RebuildCache();
        if (_hook != IntPtr.Zero) return;
        _hook = SetWindowsHookEx(WhKeyboardLl, _proc, IntPtr.Zero, 0);
    }

    public void Stop()
    {
        if (_hook == IntPtr.Zero) return;
        UnhookWindowsHookEx(_hook);
        _hook = IntPtr.Zero;
        _heldKeys.Clear();
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            int msg = wParam.ToInt32();
            bool isDown = msg == WmKeydown || msg == WmSyskeydown;
            bool isUp = msg == WmKeyup || msg == WmSyskeyup;

            if (isDown || isUp)
            {
                var kb = Marshal.PtrToStructure<KbdLlHookStruct>(lParam);
                int rawVk = (int)kb.VkCode;
                int vk = Core.KeyFormatter.NormalizeVk(rawVk);

                if (isUp)
                {
                    _heldKeys.Remove(vk);
                    if (_swallowedKeys.Remove(vk))
                        return (IntPtr)1;
                }
                else if (_heldKeys.Add(vk))
                {
                    bool isAltKey = vk == VkMenu;
                    bool altHeld = (kb.Flags & LlkhfAltdown) != 0 || (GetAsyncKeyState(VkMenu) & 0x8000) != 0;
                    bool winHeld = (GetAsyncKeyState(VkLWin) & 0x8000) != 0 || (GetAsyncKeyState(VkRWin) & 0x8000) != 0;
                    if ((altHeld && !isAltKey) || winHeld)
                        return CallNextHookEx(_hook, nCode, wParam, lParam);

                    bool ctrlHeld = (GetAsyncKeyState(VkControl) & 0x8000) != 0;
                    if (ctrlHeld && _ctrlChords.TryGetValue(vk, out var chordCb))
                    {
                        System.Windows.Application.Current?.Dispatcher.BeginInvoke(chordCb);
                        return CallNextHookEx(_hook, nCode, wParam, lParam);
                    }

                    if (!_isSuspended && (CanTriggerHotkey == null || CanTriggerHotkey()) && _vkLookup.TryGetValue(vk, out var callback))
                    {
                        System.Windows.Application.Current?.Dispatcher.BeginInvoke(callback);
                        if (ShouldSwallowKey?.Invoke(vk) == true)
                        {
                            _swallowedKeys.Add(vk);
                            return (IntPtr)1;
                        }
                    }
                }
                else if (_swallowedKeys.Contains(vk))
                {
                    return (IntPtr)1;
                }
            }
        }

        return CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    public void Dispose() => Stop();
}
