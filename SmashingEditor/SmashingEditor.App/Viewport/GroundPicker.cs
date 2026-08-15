using Microsoft.Xna.Framework;

namespace SmashingEditor.App;

/// <summary>
/// Intersects a camera ray with the ground plane <c>Y = groundY</c>. A miss is returned rather than
/// an enormous coordinate when the ray is parallel to the plane or points away from it.
/// </summary>
public static class GroundPicker
{
    /// <summary>
    /// Rays shallower than this against the plane would produce huge hit distances that are not
    /// useful as placement targets.
    /// </summary>
    private const float MinDirectionY = 1e-4f;

    public static bool TryHit(Ray ray, float groundY, out Vector3 hit)
    {
        hit = default;

        if (MathF.Abs(ray.Direction.Y) < MinDirectionY)
        {
            return false;
        }

        float t = (groundY - ray.Position.Y) / ray.Direction.Y;
        if (t < 0f)
        {
            return false;
        }

        hit = ray.Position + ray.Direction * t;
        return float.IsFinite(hit.X) && float.IsFinite(hit.Y) && float.IsFinite(hit.Z);
    }
}
