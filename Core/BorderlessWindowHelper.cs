using System.Diagnostics;
using System.Runtime.InteropServices;

namespace FromCam.Core;

internal static class BorderlessWindowHelper
{
    private const int GwlStyle = -16;
    private const int GwlExStyle = -20;

    private const long WsBorder = 0x00800000L;
    private const long WsDlgFrame = 0x00400000L;
    private const long WsCaption = WsBorder | WsDlgFrame;
    private const long WsThickFrame = 0x00040000L;
    private const long WsMinimizeBox = 0x00020000L;
    private const long WsMaximizeBox = 0x00010000L;
    private const long WsSysMenu = 0x00080000L;
    private const long WsPopup = 0x80000000L;
    private const long WsVisible = 0x10000000L;

    private const long WsExDlgModalFrame = 0x00000001L;
    private const long WsExWindowEdge = 0x00000100L;
    private const long WsExClientEdge = 0x00000200L;
    private const long WsExStaticEdge = 0x00020000L;

    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpFrameChanged = 0x0020;
    private const uint SwpShowWindow = 0x0040;
    private const uint SwpNoOwnerZOrder = 0x0200;
    private const uint MonitorDefaultToNearest = 0x00000002;

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int CbSize;
        public Rect RcMonitor;
        public Rect RcWork;
        public uint DwFlags;
    }

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);
    [DllImport("user32.dll")] private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out Rect lpRect);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MonitorInfo lpmi);

    private static int _cachedPid;
    private static IntPtr _cachedHwnd;
    private static IntPtr _savedHwnd;
    private static long _savedStyle;
    private static long _savedExStyle;
    private static Rect _savedRect;
    private static bool _hasSaved;

    public static void Reset()
    {
        _cachedPid = 0;
        _cachedHwnd = IntPtr.Zero;
        _savedHwnd = IntPtr.Zero;
        _hasSaved = false;
    }

    public static bool Apply(int pid, bool enable)
    {
        if (pid <= 0) return false;
        IntPtr hwnd = FindMainWindow(pid);
        if (hwnd == IntPtr.Zero) return false;

        if (_hasSaved && _savedHwnd != hwnd)
            _hasSaved = false;

        if (enable)
        {
            long style = GetWindowLongPtr(hwnd, GwlStyle).ToInt64();
            long exStyle = GetWindowLongPtr(hwnd, GwlExStyle).ToInt64();

            if (!_hasSaved)
            {
                if (GetWindowRect(hwnd, out var rect) && (rect.Right - rect.Left) >= 320 && (rect.Bottom - rect.Top) >= 200)
                {
                    _savedHwnd = hwnd;
                    _savedStyle = style;
                    _savedExStyle = exStyle;
                    _savedRect = rect;
                    _hasSaved = true;
                }
            }

            IntPtr mon = MonitorFromWindow(hwnd, MonitorDefaultToNearest);
            var mi = new MonitorInfo { CbSize = Marshal.SizeOf<MonitorInfo>() };
            if (!GetMonitorInfo(mon, ref mi)) return false;

            int x = mi.RcMonitor.Left;
            int y = mi.RcMonitor.Top;
            int w = mi.RcMonitor.Right - mi.RcMonitor.Left;
            int h = mi.RcMonitor.Bottom - mi.RcMonitor.Top;

            long newStyle = (style & ~(WsCaption | WsThickFrame | WsMinimizeBox | WsMaximizeBox | WsSysMenu)) | WsPopup | WsVisible;
            long newExStyle = exStyle & ~(WsExDlgModalFrame | WsExWindowEdge | WsExClientEdge | WsExStaticEdge);

            GetWindowRect(hwnd, out var curRect);
            bool alreadyBorderless = style == newStyle && exStyle == newExStyle
                && curRect.Left == x && curRect.Top == y
                && (curRect.Right - curRect.Left) == w && (curRect.Bottom - curRect.Top) == h;
            if (alreadyBorderless) return true;

            SetWindowLongPtr(hwnd, GwlStyle, (IntPtr)newStyle);
            SetWindowLongPtr(hwnd, GwlExStyle, (IntPtr)newExStyle);
            SetWindowPos(hwnd, IntPtr.Zero, x, y, w, h, SwpFrameChanged | SwpNoZOrder | SwpNoOwnerZOrder | SwpShowWindow);
            return true;
        }
        else
        {
            if (!_hasSaved || _savedHwnd != hwnd) return false;
            int w = _savedRect.Right - _savedRect.Left;
            int h = _savedRect.Bottom - _savedRect.Top;
            SetWindowLongPtr(hwnd, GwlStyle, (IntPtr)_savedStyle);
            SetWindowLongPtr(hwnd, GwlExStyle, (IntPtr)_savedExStyle);
            SetWindowPos(hwnd, IntPtr.Zero, _savedRect.Left, _savedRect.Top, w, h,
                SwpFrameChanged | SwpNoZOrder | SwpNoOwnerZOrder | SwpShowWindow);
            _hasSaved = false;
            return true;
        }
    }

    private static IntPtr FindMainWindow(int pid)
    {
        if (_cachedPid == pid && _cachedHwnd != IntPtr.Zero && IsWindow(_cachedHwnd) && IsWindowVisible(_cachedHwnd))
            return _cachedHwnd;

        IntPtr found = IntPtr.Zero;
        try
        {
            using var p = Process.GetProcessById(pid);
            if (p.MainWindowHandle != IntPtr.Zero && IsWindowVisible(p.MainWindowHandle))
                found = p.MainWindowHandle;
        }
        catch { }

        if (found == IntPtr.Zero)
        {
            EnumWindows((hWnd, _) =>
            {
                GetWindowThreadProcessId(hWnd, out uint winPid);
                if (winPid == (uint)pid && IsWindowVisible(hWnd))
                {
                    found = hWnd;
                    return false;
                }
                return true;
            }, IntPtr.Zero);
        }

        if (found != IntPtr.Zero)
        {
            _cachedPid = pid;
            _cachedHwnd = found;
        }
        return found;
    }
}
