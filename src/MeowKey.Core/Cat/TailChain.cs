using System.Numerics;
using MeowKey.Core.Animation;

namespace MeowKey.Core.Cat;

/// <summary>
/// Tail as a chain of joints. Each joint's absolute angle springs toward its parent's
/// angle plus <see cref="Curl"/>, so a change at the base ripples down to the tip with a
/// natural delay (secondary motion).
/// </summary>
public sealed class TailChain
{
    private readonly Spring[] _angles;
    private readonly Vector2[] _points;
    private readonly float _segmentLength;
    private readonly float _baseRadius;
    private readonly float _tipRadius;

    public TailChain(int segments = 7, float segmentLength = 11f, float baseRadius = 9.5f, float tipRadius = 7.5f)
    {
        _segmentLength = segmentLength;
        _baseRadius = baseRadius;
        _tipRadius = tipRadius;
        _angles = new Spring[segments];
        _points = new Vector2[segments + 1];
        BaseAngle = -0.25f;
        Curl = -0.24f;
        for (int i = 0; i < segments; i++)
        {
            // Joints further out are looser: lower frequency, a bit more bounce.
            float f = 2.6f - 1.2f * i / segments;
            _angles[i] = new Spring(BaseAngle + Curl * i, f, 0.6f);
        }
        RebuildPoints();
    }

    /// <summary>Absolute angle of the first segment (radians, 0 = right, negative = up).</summary>
    public float BaseAngle { get; set; }

    /// <summary>Relative bend added at every joint (radians).</summary>
    public float Curl { get; set; }

    /// <summary>Joint positions relative to the tail base.</summary>
    public ReadOnlySpan<Vector2> Points => _points;

    public bool IsSettled
    {
        get
        {
            foreach (var a in _angles) if (!a.IsSettled(2e-3f)) return false;
            return true;
        }
    }

    public void Update(float dt)
    {
        _angles[0].Target = BaseAngle;
        _angles[0].Step(dt);
        for (int i = 1; i < _angles.Length; i++)
        {
            _angles[i].Target = _angles[i - 1].Value + Curl;
            _angles[i].Step(dt);
        }
        RebuildPoints();
    }

    private void RebuildPoints()
    {
        _points[0] = Vector2.Zero;
        for (int i = 0; i < _angles.Length; i++)
        {
            float a = _angles[i].Value;
            _points[i + 1] = _points[i] + new Vector2(MathF.Cos(a), MathF.Sin(a)) * _segmentLength;
        }
    }

    /// <summary>How many spine points a tail of the given length fraction uses (at least 2).</summary>
    public int VisiblePoints(float length) =>
        Math.Clamp((int)MathF.Round((_points.Length - 1) * Math.Clamp(length, 0f, 1f)) + 1, 2, _points.Length);

    /// <summary>Closed, tapered outline around the spine with a rounded tip.</summary>
    /// <param name="bristle">0..1: fur standing on end, a ragged bottle-brush outline.</param>
    public PathData BuildOutline(float fluff = 1f, float length = 1f, float bristle = 0f)
    {
        int n = VisiblePoints(length);
        Span<Vector2> outline = stackalloc Vector2[n * 2 + 3];
        int k = 0;

        Vector2 Tangent(int i)
        {
            Vector2 d = i == 0 ? _points[1] - _points[0]
                      : i == n - 1 ? _points[n - 1] - _points[n - 2]
                      : _points[i + 1] - _points[i - 1];
            return Vector2.Normalize(d);
        }

        float Radius(int i)
        {
            float t = (float)i / (n - 1);
            // Slight swell in the middle reads as a fluffier, more natural tail.
            float swell = 1f + 0.12f * MathF.Sin(t * MathF.PI);
            float jag = 1f + bristle * (i % 2 == 0 ? 0.14f : -0.06f);
            return (_baseRadius + (_tipRadius - _baseRadius) * t) * swell * fluff * jag;
        }

        for (int i = 0; i < n; i++)
        {
            var tg = Tangent(i);
            outline[k++] = _points[i] + new Vector2(-tg.Y, tg.X) * Radius(i);
        }

        // Rounded tip cap.
        var tt = Tangent(n - 1);
        var tn = new Vector2(-tt.Y, tt.X);
        float tr = Radius(n - 1);
        var tip = _points[n - 1];
        outline[k++] = tip + (tn * 0.7071f + tt * 0.7071f) * tr;
        outline[k++] = tip + tt * tr;
        outline[k++] = tip + (-tn * 0.7071f + tt * 0.7071f) * tr;

        for (int i = n - 1; i >= 0; i--)
        {
            var tg = Tangent(i);
            outline[k++] = _points[i] - new Vector2(-tg.Y, tg.X) * Radius(i);
        }

        return PathData.SmoothClosed(outline[..k]);
    }
}
