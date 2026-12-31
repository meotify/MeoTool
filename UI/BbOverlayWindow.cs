using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using FromCam.Memory;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;

namespace FromCam.UI;

/// <summary>
/// Hardware-accelerated, transparent, click-through 3D overlay for Bloodborne (Supermedo).
/// Retail PS4 eboot.bin strips native debug primitive rendering, so this overlay simulates
/// Hitboxes and Ragdolls by reading live camera matrices, WorldChrMan character capsules,
/// and active CastCapsule ring-buffer entries directly from bb-probe.exe memory.
/// </summary>
public sealed class BbOverlayWindow : Window
{
    private const int GwlExstyle = -20;
    private static readonly uint CurrentPid = (uint)Process.GetCurrentProcess().Id;
    private const int WsExTransparent = 0x00000020;
    private const int WsExToolwindow = 0x00000080;
    private const int WsExNoactivate = 0x08000000;

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct PointApi { public int X, Y; }

    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hWnd, int nIndex);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr hWnd, out Rect lpRect);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr hWnd, ref PointApi lpPoint);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);

    private sealed class VisualHost : FrameworkElement
    {
        public readonly DrawingVisual Visual = new();
        public VisualHost() { AddVisualChild(Visual); }
        protected override int VisualChildrenCount => 1;
        protected override Visual GetVisualChild(int index) => Visual;
    }

    private readonly VisualHost _host = new();
    private readonly MemoryClient _memory;
    private readonly Func<nint> _getFieldAreaAddr;
    private readonly Func<nint> _getWorldChrManAddr;
    private readonly Func<bool> _getDrawCapsules;

    private readonly Pen _capsulePen;
    private readonly Brush _capsuleFill;

    private readonly byte[] _camBuf = new byte[0x60];
    private readonly HashSet<nint> _seenChrs = [];

    private const int RingSegs = 20;
    private const int ArcSegs = 10;
    private static readonly float[] CosRing = new float[RingSegs + 1];
    private static readonly float[] SinRing = new float[RingSegs + 1];
    private static readonly float[] CosArc = new float[ArcSegs + 1];
    private static readonly float[] SinArc = new float[ArcSegs + 1];

    private bool _renderingHooked;

    static BbOverlayWindow()
    {
        for (int i = 0; i <= RingSegs; i++)
        {
            double a = i * (2.0 * Math.PI / RingSegs);
            CosRing[i] = (float)Math.Cos(a);
            SinRing[i] = (float)Math.Sin(a);
        }
        for (int i = 0; i <= ArcSegs; i++)
        {
            double a = i * (Math.PI / ArcSegs);
            CosArc[i] = (float)Math.Cos(a);
            SinArc[i] = (float)Math.Sin(a);
        }
    }

    public BbOverlayWindow(
        MemoryClient memory,
        Func<nint> getFieldAreaAddr,
        Func<nint> getWorldChrManAddr,
        Func<bool> getDrawCapsules)
    {
        _memory = memory;
        _getFieldAreaAddr = getFieldAreaAddr;
        _getWorldChrManAddr = getWorldChrManAddr;
        _getDrawCapsules = getDrawCapsules;

        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        IsHitTestVisible = false;
        ResizeMode = ResizeMode.NoResize;
        Content = _host;

        _capsulePen = new Pen(new SolidColorBrush(Color.FromArgb(205, 70, 235, 185)), 1.15);
        _capsulePen.Freeze();
        _capsuleFill = new SolidColorBrush(Color.FromArgb(36, 45, 215, 165));
        _capsuleFill.Freeze();

        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            int ex = GetWindowLong(hwnd, GwlExstyle);
            SetWindowLong(hwnd, GwlExstyle, ex | WsExTransparent | WsExToolwindow | WsExNoactivate);
        };
    }

    public void Start()
    {
        if (!_renderingHooked)
        {
            CompositionTarget.Rendering += OnRender;
            _renderingHooked = true;
        }
        if (!IsVisible) Show();
    }

    public void Stop()
    {
        if (_renderingHooked)
        {
            CompositionTarget.Rendering -= OnRender;
            _renderingHooked = false;
        }
        using (var dc = _host.Visual.RenderOpen()) { }
        if (IsVisible) Hide();
    }

    private void OnRender(object? sender, EventArgs e)
    {
        using var dc = _host.Visual.RenderOpen();

        if (!_getDrawCapsules() || !_memory.IsAttached) return;

        IntPtr gameHwnd = _memory.MainWindowHandle;
        if (gameHwnd == IntPtr.Zero || IsIconic(gameHwnd)) return;

        IntPtr fg = GetForegroundWindow();
        if (fg != IntPtr.Zero)
        {
            GetWindowThreadProcessId(fg, out uint fgPid);
            if (fgPid != (uint)_memory.ProcessId && fgPid != CurrentPid) return;
        }

        if (!GetClientRect(gameHwnd, out var rc) || rc.Right <= 0 || rc.Bottom <= 0) return;
        var pt = new PointApi { X = 0, Y = 0 };
        ClientToScreen(gameHwnd, ref pt);

        var src = PresentationSource.FromVisual(this);
        double dpiX = src?.CompositionTarget?.TransformFromDevice.M11 ?? 1.0;
        double dpiY = src?.CompositionTarget?.TransformFromDevice.M22 ?? 1.0;

        double w = rc.Right * dpiX;
        double h = rc.Bottom * dpiY;
        double x = pt.X * dpiX;
        double y = pt.Y * dpiY;

        if (Math.Abs(Left - x) > 0.5) Left = x;
        if (Math.Abs(Top - y) > 0.5) Top = y;
        if (Math.Abs(Width - w) > 0.5) Width = w;
        if (Math.Abs(Height - h) > 0.5) Height = h;

        nint fieldAreaAddr = _getFieldAreaAddr();
        if (fieldAreaAddr == 0) return;
        nint fieldArea = _memory.Read<nint>(fieldAreaAddr);
        if (fieldArea < 0x10000) return;
        nint gameRend = _memory.Read<nint>(fieldArea + 0x18);
        if (gameRend < 0x10000) return;

        nint camPtr = _memory.Read<nint>(gameRend + 0x20); // RenderCam (exact rendered camera in both Gameplay & Free Cam)
        if (camPtr < 0x10000)
        {
            int camMode = _memory.Read<int>(gameRend + 0xC4);
            camPtr = _memory.Read<nint>(gameRend + (camMode != 0 ? 0xD0 : 0x10));
        }
        if (camPtr < 0x10000) return;
        if (!_memory.ReadBytesInto(camPtr, _camBuf, _camBuf.Length)) return;

        var camRight = new Vector3(
            BitConverter.ToSingle(_camBuf, 0x10),
            BitConverter.ToSingle(_camBuf, 0x14),
            BitConverter.ToSingle(_camBuf, 0x18));
        var camUp = new Vector3(
            BitConverter.ToSingle(_camBuf, 0x20),
            BitConverter.ToSingle(_camBuf, 0x24),
            BitConverter.ToSingle(_camBuf, 0x28));
        // FromSoftware camera basis looks along +Z
        var camFwd = new Vector3(
            BitConverter.ToSingle(_camBuf, 0x30),
            BitConverter.ToSingle(_camBuf, 0x34),
            BitConverter.ToSingle(_camBuf, 0x38));
        var camPos = new Vector3(
            BitConverter.ToSingle(_camBuf, 0x40),
            BitConverter.ToSingle(_camBuf, 0x44),
            BitConverter.ToSingle(_camBuf, 0x48));

        if (camFwd.LengthSquared() < 0.01f) return;

        float fovRad = BitConverter.ToSingle(_camBuf, 0x50);
        if (float.IsNaN(fovRad) || fovRad < 0.15f || fovRad > 2.8f) fovRad = 0.7505f;

        float aspect = (float)(w / Math.Max(1.0, h));
        float fy = 1f / (float)Math.Tan(fovRad * 0.5f);
        float fx = fy / aspect;
        float fw = (float)w;
        float fh = (float)h;

        DrawCharacters(dc, camRight, camUp, camFwd, camPos, fx, fy, fw, fh);
    }

    private void DrawCharacters(DrawingContext dc, Vector3 camRight, Vector3 camUp, Vector3 camFwd, Vector3 camPos,
        float fx, float fy, float w, float h)
    {
        nint wcmAddr = _getWorldChrManAddr();
        if (wcmAddr == 0) return;
        nint wcm = _memory.Read<nint>(wcmAddr);
        if (wcm < 0x10000) return;

        nint playerIns = _memory.Read<nint>(wcm + 0x60);
        _seenChrs.Clear();

        var wire = new StreamGeometry();
        var fill = new StreamGeometry();

        using (var wc = wire.Open())
        using (var fc = fill.Open())
        {
            const float maxDistSq = 75f * 75f;

            void EmitChr(nint chr)
            {
                if (chr < 0x10000 || !_seenChrs.Add(chr)) return;
                nint bag = _memory.Read<nint>(chr + 0x3B0);
                if (bag < 0x10000) return;
                nint cdata = _memory.Read<nint>(bag + 0x20);
                if (cdata < 0x10000) return;
                int hp = _memory.Read<int>(cdata + 0xF8);
                int mhp = _memory.Read<int>(cdata + 0xFC);
                if (hp <= 0 || mhp <= 1 || mhp > 1_000_000) return;

                nint phys = _memory.Read<nint>(bag + 0x68);
                if (phys < 0x10000) return;
                var pos = _memory.Read<Vector3>(phys + 0x1C0);
                if (pos.LengthSquared() < 0.01f) return;
                if (Vector3.DistanceSquared(pos, camPos) > maxDistSq) return;

                float halfH = _memory.Read<float>(phys + 0x290);
                float radius = _memory.Read<float>(phys + 0x294);
                if (float.IsNaN(radius) || radius < 0.15f || radius > 3.5f) radius = 0.30f;
                if (float.IsNaN(halfH) || halfH < 0.25f || halfH > 6.0f) halfH = 0.80f;

                float totalH = MathF.Max(halfH * 2f, radius * 2f + 0.1f);
                var pA = new Vector3(pos.X, pos.Y + radius, pos.Z);
                var pB = new Vector3(pos.X, pos.Y + totalH - radius, pos.Z);

                EmitCapsule(wc, fc, pA, pB, radius, camRight, camUp, camFwd, camPos, fx, fy, w, h);
            }

            if (playerIns >= 0x10000)
                EmitChr(playerIns);

            int drawn = 0;
            for (int b = 0; b < 64 && drawn < 192; b++)
            {
                nint chrSet = _memory.Read<nint>(wcm + 0x850 + b * 8);
                if (chrSet < 0x10000) continue;
                int cnt = _memory.Read<int>(chrSet);
                if (cnt <= 0 || cnt > 1024) continue;
                nint entries = _memory.Read<nint>(chrSet + 0x08);
                if (entries < 0x10000) continue;

                for (int j = 0; j < cnt && drawn < 192; j++)
                {
                    nint chr = _memory.Read<nint>(entries + j * 0x38);
                    if (chr >= 0x10000)
                    {
                        EmitChr(chr);
                        drawn++;
                    }
                }
            }
        }

        fill.Freeze();
        wire.Freeze();
        dc.DrawGeometry(_capsuleFill, null, fill);
        dc.DrawGeometry(null, _capsulePen, wire);
    }

    private static bool Project(Vector3 pt, Vector3 camRight, Vector3 camUp, Vector3 camFwd, Vector3 camPos,
        float fx, float fy, float w, float h, out Point screen)
    {
        var rel = pt - camPos;
        float z = Vector3.Dot(rel, camFwd);
        if (z <= 0.08f)
        {
            screen = default;
            return false;
        }
        float x = Vector3.Dot(rel, camRight);
        float y = Vector3.Dot(rel, camUp);
        double sx = (0.5 + 0.5 * (x * fx / z)) * w;
        double sy = (0.5 - 0.5 * (y * fy / z)) * h;
        screen = new Point(sx, sy);
        return sx > -w && sx < w * 2 && sy > -h && sy < h * 2;
    }

    private static void EmitRing(StreamGeometryContext ctx, bool filled, Vector3 center, Vector3 axisU, Vector3 axisV, float radius,
        Vector3 camRight, Vector3 camUp, Vector3 camFwd, Vector3 camPos, float fx, float fy, float w, float h)
    {
        bool started = false;
        for (int i = 0; i <= RingSegs; i++)
        {
            var pt = center + (axisU * CosRing[i] + axisV * SinRing[i]) * radius;
            if (Project(pt, camRight, camUp, camFwd, camPos, fx, fy, w, h, out var cur))
            {
                if (!started)
                {
                    ctx.BeginFigure(cur, filled, filled);
                    started = true;
                }
                else
                {
                    ctx.LineTo(cur, !filled, false);
                }
            }
            else if (!filled)
            {
                started = false;
            }
        }
    }

    private static void EmitArc(StreamGeometryContext ctx, Vector3 center, Vector3 axisFrom, Vector3 axisApex, float radius,
        Vector3 camRight, Vector3 camUp, Vector3 camFwd, Vector3 camPos, float fx, float fy, float w, float h)
    {
        bool started = false;
        for (int i = 0; i <= ArcSegs; i++)
        {
            var pt = center + (axisFrom * CosArc[i] + axisApex * SinArc[i]) * radius;
            if (Project(pt, camRight, camUp, camFwd, camPos, fx, fy, w, h, out var cur))
            {
                if (!started)
                {
                    ctx.BeginFigure(cur, false, false);
                    started = true;
                }
                else
                {
                    ctx.LineTo(cur, true, false);
                }
            }
            else
            {
                started = false;
            }
        }
    }

    private static void EmitSphere(StreamGeometryContext wire, StreamGeometryContext fill, Vector3 center, float radius,
        Vector3 camRight, Vector3 camUp, Vector3 camFwd, Vector3 camPos, float fx, float fy, float w, float h)
    {
        if (Vector3.Dot(center - camPos, camFwd) < -radius) return;
        EmitRing(fill, true, center, camRight, camUp, radius, camRight, camUp, camFwd, camPos, fx, fy, w, h);
        EmitRing(wire, false, center, camRight, camUp, radius, camRight, camUp, camFwd, camPos, fx, fy, w, h);
        EmitRing(wire, false, center, Vector3.UnitX, Vector3.UnitZ, radius, camRight, camUp, camFwd, camPos, fx, fy, w, h);
        EmitRing(wire, false, center, Vector3.UnitX, Vector3.UnitY, radius, camRight, camUp, camFwd, camPos, fx, fy, w, h);
        EmitRing(wire, false, center, Vector3.UnitZ, Vector3.UnitY, radius, camRight, camUp, camFwd, camPos, fx, fy, w, h);
    }

    private static void EmitCapsule(StreamGeometryContext wire, StreamGeometryContext fill, Vector3 a, Vector3 b, float radius,
        Vector3 camRight, Vector3 camUp, Vector3 camFwd, Vector3 camPos, float fx, float fy, float w, float h)
    {
        var mid = (a + b) * 0.5f;
        var axis = b - a;
        float len = axis.Length();
        if (Vector3.Dot(mid - camPos, camFwd) < -(radius + len * 0.5f)) return;
        if (len < 0.002f)
        {
            EmitSphere(wire, fill, a, radius, camRight, camUp, camFwd, camPos, fx, fy, w, h);
            return;
        }

        var up = axis / len;
        var refAxis = MathF.Abs(up.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX;
        var u = Vector3.Normalize(Vector3.Cross(up, refAxis));
        var v = Vector3.Cross(up, u);

        EmitRing(fill, true, a, camRight, camUp, radius, camRight, camUp, camFwd, camPos, fx, fy, w, h);
        EmitRing(fill, true, b, camRight, camUp, radius, camRight, camUp, camFwd, camPos, fx, fy, w, h);

        var viewDir = Vector3.Normalize(mid - camPos);
        var sideVec = Vector3.Cross(up, viewDir);
        float sideLen = sideVec.Length();
        if (sideLen > 0.001f)
        {
            var side = (sideVec / sideLen) * radius;
            if (Project(a + side, camRight, camUp, camFwd, camPos, fx, fy, w, h, out var q0) &&
                Project(b + side, camRight, camUp, camFwd, camPos, fx, fy, w, h, out var q1) &&
                Project(b - side, camRight, camUp, camFwd, camPos, fx, fy, w, h, out var q2) &&
                Project(a - side, camRight, camUp, camFwd, camPos, fx, fy, w, h, out var q3))
            {
                fill.BeginFigure(q0, true, true);
                fill.LineTo(q1, false, false);
                fill.LineTo(q2, false, false);
                fill.LineTo(q3, false, false);
            }
        }

        EmitRing(wire, false, a, u, v, radius, camRight, camUp, camFwd, camPos, fx, fy, w, h);
        EmitRing(wire, false, mid, u, v, radius, camRight, camUp, camFwd, camPos, fx, fy, w, h);
        EmitRing(wire, false, b, u, v, radius, camRight, camUp, camFwd, camPos, fx, fy, w, h);

        EmitArc(wire, a, u, -up, radius, camRight, camUp, camFwd, camPos, fx, fy, w, h);
        EmitArc(wire, a, v, -up, radius, camRight, camUp, camFwd, camPos, fx, fy, w, h);
        EmitArc(wire, b, u, up, radius, camRight, camUp, camFwd, camPos, fx, fy, w, h);
        EmitArc(wire, b, v, up, radius, camRight, camUp, camFwd, camPos, fx, fy, w, h);

        Vector3 d0 = u * radius, d1 = -u * radius, d2 = v * radius, d3 = -v * radius;
        EmitSegment(wire, a + d0, b + d0, camRight, camUp, camFwd, camPos, fx, fy, w, h);
        EmitSegment(wire, a + d1, b + d1, camRight, camUp, camFwd, camPos, fx, fy, w, h);
        EmitSegment(wire, a + d2, b + d2, camRight, camUp, camFwd, camPos, fx, fy, w, h);
        EmitSegment(wire, a + d3, b + d3, camRight, camUp, camFwd, camPos, fx, fy, w, h);
    }

    private static void EmitSegment(StreamGeometryContext ctx, Vector3 a, Vector3 b,
        Vector3 camRight, Vector3 camUp, Vector3 camFwd, Vector3 camPos, float fx, float fy, float w, float h)
    {
        if (Project(a, camRight, camUp, camFwd, camPos, fx, fy, w, h, out var p1) &&
            Project(b, camRight, camUp, camFwd, camPos, fx, fy, w, h, out var p2))
        {
            ctx.BeginFigure(p1, false, false);
            ctx.LineTo(p2, true, false);
        }
    }
}
