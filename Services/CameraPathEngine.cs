using System.Numerics;
using FromCam.Core;

namespace FromCam.Services;

public readonly record struct CameraKeyframe(Vector3 Position, Quaternion Rotation, float Fov);

public sealed class CameraPathEngine
{
    private const int SamplesPerSegment = 32;

    private readonly object _sync = new();
    private readonly List<CameraKeyframe> _nodes = new();
    private readonly CameraKeyframe?[] _savedSlots = new CameraKeyframe?[3];

    private CameraKeyframe[] _cachedSnap = [];
    private float[] _arcCumulative = [];
    private bool _lutDirty = true;

    private bool _isPlaying;
    private bool _isPaused;
    private double _elapsed;
    private float _timeScale = 1f;

    public int NodeCount
    {
        get { lock (_sync) return _nodes.Count; }
    }

    public bool IsPlaying
    {
        get { lock (_sync) return _isPlaying; }
    }

    public bool IsPaused
    {
        get { lock (_sync) return _isPaused; }
    }

    public float Progress { get; private set; }

    public void AddNode(CameraKeyframe kf)
    {
        lock (_sync)
        {
            _nodes.Add(kf);
            _lutDirty = true;
        }
    }

    public bool RemoveLastNode()
    {
        lock (_sync)
        {
            if (_nodes.Count == 0) return false;
            _nodes.RemoveAt(_nodes.Count - 1);
            _lutDirty = true;
            if (_nodes.Count < 2)
            {
                _isPlaying = false;
                _isPaused = false;
            }
            return true;
        }
    }

    public void ClearSlots()
    {
        lock (_sync)
            Array.Clear(_savedSlots, 0, _savedSlots.Length);
    }

    public void ClearNodes()
    {
        lock (_sync)
        {
            _nodes.Clear();
            _lutDirty = true;
            _isPlaying = false;
            _isPaused = false;
            _elapsed = 0.0;
            _timeScale = 1f;
            Progress = 0f;
        }
    }

    public bool Start()
    {
        lock (_sync)
        {
            if (_nodes.Count < 2) return false;
            _elapsed = 0.0;
            _isPaused = false;
            _timeScale = 1f;
            Progress = 0f;
            _isPlaying = true;
            return true;
        }
    }

    public void Stop()
    {
        lock (_sync)
        {
            _isPlaying = false;
            _isPaused = false;
            _timeScale = 1f;
        }
    }

    public bool TogglePause()
    {
        lock (_sync)
        {
            if (!_isPlaying) return false;
            _isPaused = !_isPaused;
            return _isPaused;
        }
    }

    public bool Restart()
    {
        lock (_sync)
        {
            if (_nodes.Count < 2) return false;
            _elapsed = 0.0;
            _isPaused = false;
            _timeScale = 1f;
            Progress = 0f;
            _isPlaying = true;
            return true;
        }
    }

    public void SaveSlot(int slot, CameraKeyframe kf)
    {
        if (slot < 0 || slot >= _savedSlots.Length) return;
        lock (_sync) _savedSlots[slot] = kf;
    }

    public CameraKeyframe? GetSlot(int slot)
    {
        if (slot < 0 || slot >= _savedSlots.Length) return null;
        lock (_sync) return _savedSlots[slot];
    }

    public bool HasSlot(int slot)
    {
        if (slot < 0 || slot >= _savedSlots.Length) return false;
        lock (_sync) return _savedSlots[slot].HasValue;
    }

    public bool Sample(float dt, float durationSeconds, bool loop, bool useEasing,
        out Vector3 pos, out Quaternion rot, out float fov)
    {
        CameraKeyframe[] snap;
        float[] arcLut;
        float tNorm;

        lock (_sync)
        {
            if (!_isPlaying || _nodes.Count < 2)
            {
                pos = default;
                rot = Quaternion.Identity;
                fov = 48f;
                return false;
            }

            if (_lutDirty)
                RebuildCacheLocked();

            double dur = Math.Max(0.25, durationSeconds);
            float targetScale = _isPaused ? 0f : 1f;
            if (useEasing)
            {
                float alpha = 1f - MathF.Exp(-5.5f * dt);
                _timeScale += (targetScale - _timeScale) * alpha;
                if (_isPaused && _timeScale < 0.001f) _timeScale = 0f;
                else if (!_isPaused && _timeScale > 0.999f) _timeScale = 1f;
            }
            else
            {
                _timeScale = targetScale;
            }

            _elapsed += dt * _timeScale;

            if (_elapsed >= dur)
            {
                if (loop)
                {
                    _elapsed %= dur;
                }
                else
                {
                    _elapsed = dur;
                    _isPlaying = false;
                    _isPaused = false;
                    _timeScale = 1f;
                }
            }

            tNorm = Compat.Clamp((float)(_elapsed / dur), 0f, 1f);
            Progress = tNorm;
            snap = _cachedSnap;
            arcLut = _arcCumulative;
        }

        // C2 Smootherstep (zero velocity and zero acceleration at endpoints)
        float eased = useEasing ? (tNorm * tNorm * tNorm * (tNorm * (6f * tNorm - 15f) + 10f)) : tNorm;

        // Arc-length parameterization: map normalized distance to spline parameter s in [0, segCount]
        float s = MapDistanceToParam(arcLut, eased);
        int segCount = snap.Length - 1;
        int seg = Math.Min((int)MathF.Floor(s), segCount - 1);
        float u = Compat.Clamp(s - seg, 0f, 1f);

        EvaluateAt(snap, seg, u, out pos, out rot, out fov);
        return true;
    }

    private void RebuildCacheLocked()
    {
        _cachedSnap = _nodes.ToArray();
        int segCount = _cachedSnap.Length - 1;
        int totalSamples = segCount * SamplesPerSegment;
        _arcCumulative = new float[totalSamples + 1];
        _arcCumulative[0] = 0f;

        if (segCount <= 0)
        {
            _lutDirty = false;
            return;
        }

        EvaluateAt(_cachedSnap, 0, 0f, out var prevPos, out var prevRot, out float prevFov);
        float acc = 0f;

        for (int seg = 0; seg < segCount; seg++)
        {
            for (int k = 1; k <= SamplesPerSegment; k++)
            {
                float u = (float)k / SamplesPerSegment;
                EvaluateAt(_cachedSnap, seg, u, out var curPos, out var curRot, out float curFov);

                float dp = Vector3.Distance(prevPos, curPos);
                float dot = Compat.Clamp(MathF.Abs(Quaternion.Dot(prevRot, curRot)), 0f, 1f);
                float dAngle = 2f * (float)Math.Acos(dot);
                float dFov = MathF.Abs(curFov - prevFov);

                // Blend spatial distance with angular/FOV motion so stationary pans & zooms stay uniform
                float stepLen = MathF.Sqrt(dp * dp + (dAngle * 2.2f) * (dAngle * 2.2f) + (dFov * 0.04f) * (dFov * 0.04f));
                acc += MathF.Max(stepLen, 1e-4f);

                _arcCumulative[seg * SamplesPerSegment + k] = acc;
                prevPos = curPos;
                prevRot = curRot;
                prevFov = curFov;
            }
        }

        if (acc > 1e-5f)
        {
            float inv = 1f / acc;
            for (int i = 1; i < _arcCumulative.Length; i++)
                _arcCumulative[i] *= inv;
            _arcCumulative[_arcCumulative.Length - 1] = 1f;
        }

        _lutDirty = false;
    }

    private static float MapDistanceToParam(float[] lut, float targetDist)
    {
        int n = lut.Length - 1;
        if (n <= 0) return 0f;
        if (targetDist <= 0f) return 0f;
        if (targetDist >= 1f) return (float)n / SamplesPerSegment;

        // Binary search in monotonic cumulative arc-length table
        int lo = 0, hi = n;
        while (lo + 1 < hi)
        {
            int mid = (lo + hi) >> 1;
            if (lut[mid] <= targetDist) lo = mid;
            else hi = mid;
        }

        float d0 = lut[lo];
        float d1 = lut[hi];
        float frac = (d1 - d0) > 1e-6f ? (targetDist - d0) / (d1 - d0) : 0f;
        return (lo + frac) / SamplesPerSegment;
    }

    private static void EvaluateAt(CameraKeyframe[] snap, int seg, float u,
        out Vector3 pos, out Quaternion rot, out float fov)
    {
        int last = snap.Length - 1;
        int i0 = Math.Max(0, seg - 1);
        int i1 = seg;
        int i2 = Math.Min(last, seg + 1);
        int i3 = Math.Min(last, seg + 2);

        // Centripetal Catmull-Rom (alpha = 0.5) prevents overshoot/loops on uneven node spacing
        pos = CentripetalCatmullRom(snap[i0].Position, snap[i1].Position, snap[i2].Position, snap[i3].Position, u);

        // C1 Cubic Catmull-Rom Quaternion Spline: hemisphere-align q0..q3 so rotation never kinks at nodes
        Quaternion q0 = snap[i0].Rotation;
        Quaternion q1 = snap[i1].Rotation;
        Quaternion q2 = snap[i2].Rotation;
        Quaternion q3 = snap[i3].Rotation;
        if (Quaternion.Dot(q0, q1) < 0f) q0 = Negate(q0);
        if (Quaternion.Dot(q1, q2) < 0f) q2 = Negate(q2);
        if (Quaternion.Dot(q2, q3) < 0f) q3 = Negate(q3);

        var qVec = CatmullRomVec4(
            new Vector4(q0.X, q0.Y, q0.Z, q0.W),
            new Vector4(q1.X, q1.Y, q1.Z, q1.W),
            new Vector4(q2.X, q2.Y, q2.Z, q2.W),
            new Vector4(q3.X, q3.Y, q3.Z, q3.W),
            u);
        rot = Quaternion.Normalize(new Quaternion(qVec.X, qVec.Y, qVec.Z, qVec.W));

        fov = Compat.Clamp(CatmullRom(snap[i0].Fov, snap[i1].Fov, snap[i2].Fov, snap[i3].Fov, u), 15f, 130f);
    }

    private static Quaternion Negate(Quaternion q) => new(-q.X, -q.Y, -q.Z, -q.W);

    private static Vector3 CentripetalCatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float u)
    {
        // Barry-Goldman centripetal Catmull-Rom (alpha = 0.5)
        float d01 = MathF.Sqrt(MathF.Max(Vector3.Distance(p0, p1), 1e-4f));
        float d12 = MathF.Sqrt(MathF.Max(Vector3.Distance(p1, p2), 1e-4f));
        float d23 = MathF.Sqrt(MathF.Max(Vector3.Distance(p2, p3), 1e-4f));

        float t0 = 0f;
        float t1 = t0 + d01;
        float t2 = t1 + d12;
        float t3 = t2 + d23;
        float t = t1 + (t2 - t1) * u;

        Vector3 a1 = ((t1 - t) / (t1 - t0)) * p0 + ((t - t0) / (t1 - t0)) * p1;
        Vector3 a2 = ((t2 - t) / (t2 - t1)) * p1 + ((t - t1) / (t2 - t1)) * p2;
        Vector3 a3 = ((t3 - t) / (t3 - t2)) * p2 + ((t - t2) / (t3 - t2)) * p3;

        Vector3 b1 = ((t2 - t) / (t2 - t0)) * a1 + ((t - t0) / (t2 - t0)) * a2;
        Vector3 b2 = ((t3 - t) / (t3 - t1)) * a2 + ((t - t1) / (t3 - t1)) * a3;

        return ((t2 - t) / (t2 - t1)) * b1 + ((t - t1) / (t2 - t1)) * b2;
    }

    private static Vector4 CatmullRomVec4(Vector4 p0, Vector4 p1, Vector4 p2, Vector4 p3, float t)
    {
        float t2 = t * t;
        float t3 = t2 * t;
        return 0.5f * (
            (2f * p1) +
            (-p0 + p2) * t +
            (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 +
            (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
    }

    private static float CatmullRom(float p0, float p1, float p2, float p3, float t)
    {
        float t2 = t * t;
        float t3 = t2 * t;
        return 0.5f * (
            (2f * p1) +
            (-p0 + p2) * t +
            (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 +
            (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
    }
}
