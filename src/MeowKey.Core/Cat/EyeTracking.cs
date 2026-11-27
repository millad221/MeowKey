using System.Numerics;

namespace MeowKey.Core.Cat;

/// <summary>Maps the pointer position (relative to the head centre, design units) to gaze.</summary>
public static class EyeTracking
{
    /// <returns>
    /// pupil: offset within the eye, length ≤ 1; dilation: 0..1 (1 = round and wide when the
    /// pointer is close); headLook: how far the head turns toward the pointer, [-0.6, 0.6] × [-0.3, 0.3].
    /// </returns>
    public static (Vector2 pupil, float dilation, Vector2 headLook) Compute(Vector2 delta)
    {
        float len = delta.Length();
        if (len < 1e-4f) return (Vector2.Zero, 1f, Vector2.Zero);
        Vector2 dir = delta / len;
        Vector2 pupil = dir * SmoothStep(0f, 60f, len);
        float dilation = 1f - SmoothStep(40f, 260f, len);
        Vector2 look = dir * (SmoothStep(0f, 900f, len) * 0.6f);
        look.Y *= 0.5f;
        return (pupil, dilation, look);
    }

    public static float SmoothStep(float edge0, float edge1, float x)
    {
        float t = Math.Clamp((x - edge0) / (edge1 - edge0), 0f, 1f);
        return t * t * (3f - 2f * t);
    }
}
