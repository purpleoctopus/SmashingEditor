using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace SmashingEditor.App;

/// <summary>
/// Wireframe inner/outer cone for a spot light. Four meridians (same as the camera frustum
/// edges) plus a far ring; depth is the light's range, radius is <c>range * tan(cone)</c>.
/// </summary>
internal static class SpotLightMarker
{
    public const int Meridians = 4;

    public const int RingSegments = 8;

    public static float Radius(float range, float coneDegrees)
    {
        float degrees = Math.Clamp(coneDegrees, 0.1f, 89f);
        float dist = MathF.Max(range, 0f);
        return dist * MathF.Tan(MathHelper.ToRadians(degrees));
    }

    public static Vector3 RingPoint(
        Vector3 origin,
        Vector3 axis,
        Vector3 right,
        Vector3 up,
        float range,
        float coneDegrees,
        int index,
        int segments)
    {
        int n = Math.Max(segments, 3);
        float radius = Radius(range, coneDegrees);
        Vector3 center = origin + axis * MathF.Max(range, 0f);
        float angle = index * MathHelper.TwoPi / n;
        return center + (right * (MathF.Cos(angle) * radius)) + (up * (MathF.Sin(angle) * radius));
    }

    public static void Append(
        List<VertexPositionColor> lines,
        Vector3 origin,
        Vector3 axis,
        Vector3 right,
        Vector3 up,
        float range,
        float coneDegrees,
        Color color)
    {
        if (!float.IsFinite(range) || range <= 1e-4f)
        {
            return;
        }

        for (int i = 0; i < Meridians; i++)
        {
            Vector3 tip = RingPoint(origin, axis, right, up, range, coneDegrees, i * RingSegments / Meridians, RingSegments);
            lines.Add(new VertexPositionColor(origin, color));
            lines.Add(new VertexPositionColor(tip, color));
        }

        for (int i = 0; i < RingSegments; i++)
        {
            lines.Add(new VertexPositionColor(
                RingPoint(origin, axis, right, up, range, coneDegrees, i, RingSegments),
                color));
            lines.Add(new VertexPositionColor(
                RingPoint(origin, axis, right, up, range, coneDegrees, i + 1, RingSegments),
                color));
        }
    }
}
