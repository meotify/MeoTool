using System.Windows.Input;

namespace FromCam.Core;

public static class KeyFormatter
{
    public static string VkToString(int vk) => vk switch
    {
        0 => "None",
        0x10 => "Shift",
        0x11 => "Ctrl",
        0x12 => "Alt",
        0x20 => "Space",
        0x09 => "Tab",
        0x1B => "Esc",
        >= 0x70 and <= 0x7B => $"F{vk - 0x6F}",
        >= 0x30 and <= 0x39 => ((char)vk).ToString(),
        >= 0x41 and <= 0x5A => ((char)vk).ToString(),
        _ => KeyInterop.KeyFromVirtualKey(vk).ToString()
    };

    public static int NormalizeVk(int vk) => vk switch
    {
        0xA0 or 0xA1 => 0x10, // LShift / RShift -> Shift
        0xA2 or 0xA3 => 0x11, // LCtrl / RCtrl -> Ctrl
        0xA4 or 0xA5 => 0x12, // LAlt / RAlt -> Alt
        _ => vk
    };

    public static int KeyToVk(Key key)
    {
        if (key == Key.System) return 0x12;
        return NormalizeVk(KeyInterop.VirtualKeyFromKey(key));
    }
}
