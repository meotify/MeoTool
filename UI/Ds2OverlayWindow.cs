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
/// Hardware-accelerated, transparent, click-through overlay for Dark Souls II: SotFS
/// when DS2 Lighting Engine (Classic or Path Tracing / DX12) is active.
/// Reads live Hitbox and Havok Ragdoll vectors collected by DrawScholar on the game thread
/// without issuing any D3D11 draw calls into DS2LE's swapchain.
/// </summary>
public sealed class Ds2OverlayWindow : Window
{
    private const int GwlExstyle = -20;
    private static readonly uint CurrentPid = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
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
    private readonly Func<nint> _getWorldCamPtr;
    private readonly Func<nint> _getDrawScholarBase;
    private readonly Func<bool> _getDrawHitboxes;
    private readonly Func<bool> _getDrawRagdolls;

    private readonly Pen _enemyHitboxPen;
    private readonly Brush _enemyHitboxFill;
    private readonly Pen _playerHitboxPen;
    private readonly Brush _playerHitboxFill;
    private readonly Pen _ragdollPen;
    private readonly Brush _ragdollFill;

    private byte[] _camBuf = new byte[96];
    private byte[] _attackBuf = new byte[0x74 * 512];
    private byte[] _meleeBuf = new byte[0x70 * 256];
    private byte[] _hitboxBuf = new byte[0x58 * 256];
    private byte[] _ragdollBuf = new byte[0x88 * 512];

    private const int RingSegs = 20;
    private const int ArcSegs = 10;
    private static readonly float[] CosRing = new float[RingSegs + 1];
    private static readonly float[] SinRing = new float[RingSegs + 1];
    private static readonly float[] CosArc = new float[ArcSegs + 1];
    private static readonly float[] SinArc = new float[ArcSegs + 1];

    private bool _renderingHooked;

    static Ds2OverlayWindow()
    {
        for (int i = 0; i <= RingSegs; i++)
        {
            double a = i * (2.0 * Math.PI / RingSegs);
            CosRing[i] = (float)Math.Cos(a);
            SinRing[i] = (float)Math.Sin(a);
        }
        for (int i = 0; i <= ArcSegs; i++)
        {
            double a = i * (Math.PI / ArcSegs); // 0 .. pi
            CosArc[i] = (float)Math.Cos(a);
            SinArc[i] = (float)Math.Sin(a);
        }
    }

    public Ds2OverlayWindow(
        MemoryClient memory,
        Func<nint> getWorldCamPtr,
        Func<nint> getDrawScholarBase,
        Func<bool> getDrawHitboxes,
        Func<bool> getDrawRagdolls)
    {
        _memory = memory;
        _getWorldCamPtr = getWorldCamPtr;
        _getDrawScholarBase = getDrawScholarBase;
        _getDrawHitboxes = getDrawHitboxes;
        _getDrawRagdolls = getDrawRagdolls;

        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        IsHitTestVisible = false;
        ResizeMode = ResizeMode.NoResize;
        Content = _host;

        _enemyHitboxPen = new Pen(new SolidColorBrush(Color.FromArgb(230, 255, 70, 70)), 1.35);
        _enemyHitboxPen.Freeze();
        _enemyHitboxFill = new SolidColorBrush(Color.FromArgb(55, 255, 50, 50));
        _enemyHitboxFill.Freeze();

        _playerHitboxPen = new Pen(new SolidColorBrush(Color.FromArgb(230, 255, 195, 60)), 1.35);
        _playerHitboxPen.Freeze();
        _playerHitboxFill = new SolidColorBrush(Color.FromArgb(50, 255, 180, 40));
        _playerHitboxFill.Freeze();

        _ragdollPen = new Pen(new SolidColorBrush(Color.FromArgb(200, 70, 235, 185)), 1.1);
        _ragdollPen.Freeze();
        _ragdollFill = new SolidColorBrush(Color.FromArgb(34, 45, 215, 165));
        _ragdollFill.Freeze();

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

        bool drawHit = _getDrawHitboxes();
        bool drawRag = _getDrawRagdolls();
        if ((!drawHit && !drawRag) || !_memory.IsAttached) return;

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

        nint worldCam = _getWorldCamPtr();
        nint dsBase = _getDrawScholarBase();
        if (worldCam < 0x10000 || dsBase < 0x10000) return;

        if (!_memory.ReadBytesInto(worldCam, _camBuf, 96)) return;

        var camRight = new Vector3(
            BitConverter.ToSingle(_camBuf, 0),
            BitConverter.ToSingle(_camBuf, 4),
            BitConverter.ToSingle(_camBuf, 8));
        var camUp = new Vector3(
            BitConverter.ToSingle(_camBuf, 16),
            BitConverter.ToSingle(_camBuf, 20),
            BitConverter.ToSingle(_camBuf, 24));
        var camFwd = new Vector3(
            BitConverter.ToSingle(_camBuf, 32),
            BitConverter.ToSingle(_camBuf, 36),
            BitConverter.ToSingle(_camBuf, 40));
        var camPos = new Vector3(
            BitConverter.ToSingle(_camBuf, 48),
            BitConverter.ToSingle(_camBuf, 52),
            BitConverter.ToSingle(_camBuf, 56));
        float fovY = BitConverter.ToSingle(_camBuf, 0x50);
        if (fovY < 0.1f || fovY > 2.8f || float.IsNaN(fovY)) fovY = 0.7679449f;

        float fy = (float)(1.0 / Math.Tan(fovY * 0.5));
        float aspect = (float)(w / Math.Max(1.0, h));
        float fx = fy / aspect;
        float wf = (float)w;
        float hf = (float)h;

        if (drawRag)
            RenderRagdolls(dc, dsBase, camRight, camUp, camFwd, camPos, fx, fy, wf, hf);
        if (drawHit)
        {
            RenderAttackHitboxes(dc, dsBase, camRight, camUp, camFwd, camPos, fx, fy, wf, hf);
            RenderMeleeHitboxes(dc, dsBase, camRight, camUp, camFwd, camPos, fx, fy, wf, hf);
            RenderGrabHitboxes(dc, dsBase, camRight, camUp, camFwd, camPos, fx, fy, wf, hf);
        }
    }

    private void RenderAttackHitboxes(DrawingContext dc, nint dsBase,
        Vector3 camRight, Vector3 camUp, Vector3 camFwd, Vector3 camPos,
        float fx, float fy, float w, float h)
    {
        // HitboxManager (dsBase + 0x44160): double-buffered vector at [mgr + idx * 0x60], idx at [mgr + 0xC0]
        // Item stride = 0x74: 4x4 matrix (+0x00..+0x3F), locA (+0x44), locB (+0x50), shapeType (+0x5C: 0x400=Sphere), radius (+0x60), RGBA (+0x64)
        nint mgr = _memory.Read<nint>(dsBase + 0x44160);
        if (mgr < 0x10000) return;

        int idx = _memory.Read<int>(mgr + 0xC0);
        if (idx < 0 || idx > 1) idx = 0;

        nint vecPtr = _memory.Read<nint>(mgr + idx * 0x60);
        if (vecPtr < 0x10000) return;
        nint begin = _memory.Read<nint>(vecPtr);
        nint end = _memory.Read<nint>(vecPtr + 8);
        if (begin < 0x10000 || end <= begin) return;

        int count = (int)Math.Min(512, (end - begin) / 0x74);
        if (count <= 0) return;

        int byteLen = count * 0x74;
        if (_attackBuf.Length < byteLen) _attackBuf = new byte[byteLen];
        if (!_memory.ReadBytesInto(begin, _attackBuf, byteLen)) return;

        var enemyWire = new StreamGeometry();
        var enemyFill = new StreamGeometry();
        var playerWire = new StreamGeometry();
        var playerFill = new StreamGeometry();
        var auxWire = new StreamGeometry();
        var auxFill = new StreamGeometry();

        using (var ew = enemyWire.Open())
        using (var ef = enemyFill.Open())
        using (var pw = playerWire.Open())
        using (var pf = playerFill.Open())
        using (var aw = auxWire.Open())
        using (var af = auxFill.Open())
        {
            for (int i = 0; i < count; i++)
            {
                int o = i * 0x74;
                var pos = new Vector3(
                    BitConverter.ToSingle(_attackBuf, o + 0x30),
                    BitConverter.ToSingle(_attackBuf, o + 0x34),
                    BitConverter.ToSingle(_attackBuf, o + 0x38));
                if (Vector3.DistanceSquared(pos, camPos) > 100f * 100f) continue;

                float radius = BitConverter.ToSingle(_attackBuf, o + 0x60);
                if (radius <= 0.005f || radius > 50f || float.IsNaN(radius)) continue;

                float rCol = BitConverter.ToSingle(_attackBuf, o + 0x64);
                float gCol = BitConverter.ToSingle(_attackBuf, o + 0x68);
                float bCol = BitConverter.ToSingle(_attackBuf, o + 0x6C);

                StreamGeometryContext wireCtx, fillCtx;
                if (gCol > 0.45f && rCol > 0.45f) { wireCtx = pw; fillCtx = pf; }
                else if (bCol > 0.5f && rCol < 0.45f) { wireCtx = aw; fillCtx = af; }
                else { wireCtx = ew; fillCtx = ef; }

                uint shapeType = BitConverter.ToUInt32(_attackBuf, o + 0x5C);
                if (shapeType == 0x400) // Sphere
                {
                    EmitSphere(wireCtx, fillCtx, pos, radius, camRight, camUp, camFwd, camPos, fx, fy, w, h);
                }
                else // Capsule
                {
                    var right = new Vector3(
                        BitConverter.ToSingle(_attackBuf, o + 0x00),
                        BitConverter.ToSingle(_attackBuf, o + 0x04),
                        BitConverter.ToSingle(_attackBuf, o + 0x08));
                    var up = new Vector3(
                        BitConverter.ToSingle(_attackBuf, o + 0x10),
                        BitConverter.ToSingle(_attackBuf, o + 0x14),
                        BitConverter.ToSingle(_attackBuf, o + 0x18));
                    var fwd = new Vector3(
                        BitConverter.ToSingle(_attackBuf, o + 0x20),
                        BitConverter.ToSingle(_attackBuf, o + 0x24),
                        BitConverter.ToSingle(_attackBuf, o + 0x28));
                    var locA = new Vector3(
                        BitConverter.ToSingle(_attackBuf, o + 0x44),
                        BitConverter.ToSingle(_attackBuf, o + 0x48),
                        BitConverter.ToSingle(_attackBuf, o + 0x4C));
                    var locB = new Vector3(
                        BitConverter.ToSingle(_attackBuf, o + 0x50),
                        BitConverter.ToSingle(_attackBuf, o + 0x54),
                        BitConverter.ToSingle(_attackBuf, o + 0x58));

                    var worldA = right * locA.X + up * locA.Y + fwd * locA.Z + pos;
                    var worldB = right * locB.X + up * locB.Y + fwd * locB.Z + pos;
                    if (Vector3.DistanceSquared(worldA, worldB) < 0.0004f)
                        EmitSphere(wireCtx, fillCtx, worldA, radius, camRight, camUp, camFwd, camPos, fx, fy, w, h);
                    else
                        EmitCapsule(wireCtx, fillCtx, worldA, worldB, radius, camRight, camUp, camFwd, camPos, fx, fy, w, h);
                }
            }
        }

        enemyFill.Freeze(); enemyWire.Freeze();
        playerFill.Freeze(); playerWire.Freeze();
        auxFill.Freeze(); auxWire.Freeze();
        dc.DrawGeometry(_enemyHitboxFill, null, enemyFill);
        dc.DrawGeometry(null, _enemyHitboxPen, enemyWire);
        dc.DrawGeometry(_playerHitboxFill, null, playerFill);
        dc.DrawGeometry(null, _playerHitboxPen, playerWire);
        dc.DrawGeometry(_ragdollFill, null, auxFill);
        dc.DrawGeometry(null, _ragdollPen, auxWire);
    }

    private void RenderMeleeHitboxes(DrawingContext dc, nint dsBase,
        Vector3 camRight, Vector3 camUp, Vector3 camFwd, Vector3 camPos,
        float fx, float fy, float w, float h)
    {
        nint vecPtr = _memory.Read<nint>(dsBase + 0x44170);
        if (vecPtr < 0x10000) return;
        nint begin = _memory.Read<nint>(vecPtr);
        nint end = _memory.Read<nint>(vecPtr + 8);
        if (begin < 0x10000 || end <= begin) return;

        int count = (int)Math.Min(256, (end - begin) / 0x70);
        if (count <= 0) return;

        int byteLen = count * 0x70;
        if (_meleeBuf.Length < byteLen) _meleeBuf = new byte[byteLen];
        if (!_memory.ReadBytesInto(begin, _meleeBuf, byteLen)) return;

        var enemyWire = new StreamGeometry();
        var enemyFill = new StreamGeometry();
        var playerWire = new StreamGeometry();
        var playerFill = new StreamGeometry();

        using (var ew = enemyWire.Open())
        using (var ef = enemyFill.Open())
        using (var pw = playerWire.Open())
        using (var pf = playerFill.Open())
        {
            for (int i = 0; i < count; i++)
            {
                int o = i * 0x70;
                byte shapeType = _meleeBuf[o];
                var pos = new Vector3(
                    BitConverter.ToSingle(_meleeBuf, o + 0x34),
                    BitConverter.ToSingle(_meleeBuf, o + 0x38),
                    BitConverter.ToSingle(_meleeBuf, o + 0x3C));
                if (Vector3.DistanceSquared(pos, camPos) > 100f * 100f) continue;

                float radius = BitConverter.ToSingle(_meleeBuf, o + 0x50);
                if (radius <= 0.005f || radius > 50f || float.IsNaN(radius)) continue;

                float rCol = BitConverter.ToSingle(_meleeBuf, o + 0x60);
                float gCol = BitConverter.ToSingle(_meleeBuf, o + 0x64);
                bool isWarmPlayer = gCol > 0.45f && rCol > 0.45f;
                var wireCtx = isWarmPlayer ? pw : ew;
                var fillCtx = isWarmPlayer ? pf : ef;

                if (shapeType == 1) // Sphere
                {
                    EmitSphere(wireCtx, fillCtx, pos, radius, camRight, camUp, camFwd, camPos, fx, fy, w, h);
                }
                else // Capsule (2) or Cylinder (0)
                {
                    float length = BitConverter.ToSingle(_meleeBuf, o + 0x54);
                    if (float.IsNaN(length) || length < 0.01f || length > 50f)
                    {
                        EmitSphere(wireCtx, fillCtx, pos, radius, camRight, camUp, camFwd, camPos, fx, fy, w, h);
                        continue;
                    }
                    var axis = new Vector3(
                        BitConverter.ToSingle(_meleeBuf, o + 0x14),
                        BitConverter.ToSingle(_meleeBuf, o + 0x18),
                        BitConverter.ToSingle(_meleeBuf, o + 0x1C));
                    float al = axis.Length();
                    axis = al > 0.001f ? axis / al : Vector3.UnitY;
                    var half = axis * (length * 0.5f);
                    EmitCapsule(wireCtx, fillCtx, pos - half, pos + half, radius, camRight, camUp, camFwd, camPos, fx, fy, w, h);
                }
            }
        }

        enemyFill.Freeze(); enemyWire.Freeze();
        playerFill.Freeze(); playerWire.Freeze();
        dc.DrawGeometry(_enemyHitboxFill, null, enemyFill);
        dc.DrawGeometry(null, _enemyHitboxPen, enemyWire);
        dc.DrawGeometry(_playerHitboxFill, null, playerFill);
        dc.DrawGeometry(null, _playerHitboxPen, playerWire);
    }

    private void RenderGrabHitboxes(DrawingContext dc, nint dsBase,
        Vector3 camRight, Vector3 camUp, Vector3 camFwd, Vector3 camPos,
        float fx, float fy, float w, float h)
    {
        nint vecPtr = _memory.Read<nint>(dsBase + 0x44158);
        if (vecPtr < 0x10000) return;
        nint begin = _memory.Read<nint>(vecPtr);
        nint end = _memory.Read<nint>(vecPtr + 8);
        if (begin < 0x10000 || end <= begin) return;

        int count = (int)Math.Min(256, (end - begin) / 0x58);
        if (count <= 0) return;

        int byteLen = count * 0x58;
        if (_hitboxBuf.Length < byteLen) _hitboxBuf = new byte[byteLen];
        if (!_memory.ReadBytesInto(begin, _hitboxBuf, byteLen)) return;

        var enemyWire = new StreamGeometry();
        var enemyFill = new StreamGeometry();
        var playerWire = new StreamGeometry();
        var playerFill = new StreamGeometry();

        using (var ew = enemyWire.Open())
        using (var ef = enemyFill.Open())
        using (var pw = playerWire.Open())
        using (var pf = playerFill.Open())
        {
            for (int i = 0; i < count; i++)
            {
                int o = i * 0x58;
                var pA = new Vector3(
                    BitConverter.ToSingle(_hitboxBuf, o + 0x00),
                    BitConverter.ToSingle(_hitboxBuf, o + 0x04),
                    BitConverter.ToSingle(_hitboxBuf, o + 0x08));
                var delta = new Vector3(
                    BitConverter.ToSingle(_hitboxBuf, o + 0x10),
                    BitConverter.ToSingle(_hitboxBuf, o + 0x14),
                    BitConverter.ToSingle(_hitboxBuf, o + 0x18));
                float radius = BitConverter.ToSingle(_hitboxBuf, o + 0x30);
                bool isPlayer = _hitboxBuf[o + 0x50] != 0;

                if (radius <= 0.005f || radius > 50f || float.IsNaN(radius)) continue;
                if (Vector3.DistanceSquared(pA, camPos) > 100f * 100f) continue;

                var wireCtx = isPlayer ? pw : ew;
                var fillCtx = isPlayer ? pf : ef;
                if (delta.LengthSquared() < 0.0004f)
                    EmitSphere(wireCtx, fillCtx, pA, radius, camRight, camUp, camFwd, camPos, fx, fy, w, h);
                else
                    EmitCapsule(wireCtx, fillCtx, pA, pA + delta, radius, camRight, camUp, camFwd, camPos, fx, fy, w, h);
            }
        }

        enemyFill.Freeze(); enemyWire.Freeze();
        playerFill.Freeze(); playerWire.Freeze();
        dc.DrawGeometry(_enemyHitboxFill, null, enemyFill);
        dc.DrawGeometry(null, _enemyHitboxPen, enemyWire);
        dc.DrawGeometry(_playerHitboxFill, null, playerFill);
        dc.DrawGeometry(null, _playerHitboxPen, playerWire);
    }

    private void RenderRagdolls(DrawingContext dc, nint dsBase,
        Vector3 camRight, Vector3 camUp, Vector3 camFwd, Vector3 camPos,
        float fx, float fy, float w, float h)
    {
        nint vecPtr = _memory.Read<nint>(dsBase + 0x44168);
        if (vecPtr < 0x10000) return;
        nint begin = _memory.Read<nint>(vecPtr + 8);
        nint end = _memory.Read<nint>(vecPtr + 16);
        if (begin < 0x10000 || end <= begin) return;

        int count = (int)Math.Min(512, (end - begin) / 0x88);
        if (count <= 0) return;

        int byteLen = count * 0x88;
        if (_ragdollBuf.Length < byteLen) _ragdollBuf = new byte[byteLen];
        if (!_memory.ReadBytesInto(begin, _ragdollBuf, byteLen)) return;

        var wire = new StreamGeometry();
        var fill = new StreamGeometry();

        const float maxDistSq = 75f * 75f;
        using (var wc = wire.Open())
        using (var fc = fill.Open())
        {
            for (int i = 0; i < count; i++)
            {
                int o = i * 0x88;
                int shapeType = BitConverter.ToInt32(_ragdollBuf, o);
                if (shapeType != 0x403 && shapeType != 0x404) continue;

                var pos = new Vector3(
                    BitConverter.ToSingle(_ragdollBuf, o + 0x34),
                    BitConverter.ToSingle(_ragdollBuf, o + 0x38),
                    BitConverter.ToSingle(_ragdollBuf, o + 0x3C));
                if (Vector3.DistanceSquared(pos, camPos) > maxDistSq) continue;

                float radius = BitConverter.ToSingle(_ragdollBuf, o + 0x44);
                if (radius <= 0.005f || radius > 30f || float.IsNaN(radius)) continue;

                if (shapeType == 0x403)
                {
                    EmitSphere(wc, fc, pos, radius, camRight, camUp, camFwd, camPos, fx, fy, w, h);
                }
                else
                {
                    var r0 = new Vector3(
                        BitConverter.ToSingle(_ragdollBuf, o + 0x04),
                        BitConverter.ToSingle(_ragdollBuf, o + 0x08),
                        BitConverter.ToSingle(_ragdollBuf, o + 0x0C));
                    var r1 = new Vector3(
                        BitConverter.ToSingle(_ragdollBuf, o + 0x14),
                        BitConverter.ToSingle(_ragdollBuf, o + 0x18),
                        BitConverter.ToSingle(_ragdollBuf, o + 0x1C));
                    var r2 = new Vector3(
                        BitConverter.ToSingle(_ragdollBuf, o + 0x24),
                        BitConverter.ToSingle(_ragdollBuf, o + 0x28),
                        BitConverter.ToSingle(_ragdollBuf, o + 0x2C));

                    var locA = new Vector3(
                        BitConverter.ToSingle(_ragdollBuf, o + 0x48),
                        BitConverter.ToSingle(_ragdollBuf, o + 0x4C),
                        BitConverter.ToSingle(_ragdollBuf, o + 0x50));
                    var locB = new Vector3(
                        BitConverter.ToSingle(_ragdollBuf, o + 0x54),
                        BitConverter.ToSingle(_ragdollBuf, o + 0x58),
                        BitConverter.ToSingle(_ragdollBuf, o + 0x5C));

                    var wA = pos + r0 * locA.X + r1 * locA.Y + r2 * locA.Z;
                    var wB = pos + r0 * locB.X + r1 * locB.Y + r2 * locB.Z;
                    EmitCapsule(wc, fc, wA, wB, radius, camRight, camUp, camFwd, camPos, fx, fy, w, h);
                }
            }
        }

        fill.Freeze();
        wire.Freeze();
        dc.DrawGeometry(_ragdollFill, null, fill);
        dc.DrawGeometry(null, _ragdollPen, wire);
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
        // Screen-facing silhouette disc for smooth 3D shaded volume
        EmitRing(fill, true, center, camRight, camUp, radius, camRight, camUp, camFwd, camPos, fx, fy, w, h);
        // Silhouette rim + 3 orthogonal great circles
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

        // Smooth shaded capsule silhouette (two end-cap circles + projected body quad)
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

        // Smooth 3D wireframe: 3 cross-section rings (bottom, middle, top) + 2 full meridian loops with rounded hemisphere domes
        EmitRing(wire, false, a, u, v, radius, camRight, camUp, camFwd, camPos, fx, fy, w, h);
        EmitRing(wire, false, mid, u, v, radius, camRight, camUp, camFwd, camPos, fx, fy, w, h);
        EmitRing(wire, false, b, u, v, radius, camRight, camUp, camFwd, camPos, fx, fy, w, h);

        // Rounded hemisphere dome arcs at both ends along U and V planes
        EmitArc(wire, a, u, -up, radius, camRight, camUp, camFwd, camPos, fx, fy, w, h);
        EmitArc(wire, a, v, -up, radius, camRight, camUp, camFwd, camPos, fx, fy, w, h);
        EmitArc(wire, b, u, up, radius, camRight, camUp, camFwd, camPos, fx, fy, w, h);
        EmitArc(wire, b, v, up, radius, camRight, camUp, camFwd, camPos, fx, fy, w, h);

        // 4 cylinder ribs connecting the end rings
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
