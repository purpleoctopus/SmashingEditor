using Microsoft.Xna.Framework;
using XnaViewport = Microsoft.Xna.Framework.Graphics.Viewport;

namespace SmashingEditor.App;

/// <summary>
/// Orbit camera for the editor viewport: rotates around <see cref="Target"/> at a given
/// yaw, pitch, and distance.
/// </summary>
public sealed class EditorCamera
{
    public const float MinDistance = 1.5f;
    public const float MaxDistance = 150f;

    private const float NearPlane = 0.1f;
    private const float FarPlane = 500f;
    private const float ZoomPerNotch = 1.15f;

    /// <summary>Kept just short of vertical so the view matrix never degenerates against world up.</summary>
    private const float PitchLimit = MathHelper.PiOver2 - 0.05f;

    public Vector3 Target { get; set; } = Vector3.Zero;

    public float Yaw { get; private set; } = MathHelper.ToRadians(45f);

    public float Pitch { get; private set; } = MathHelper.ToRadians(30f);

    public float Distance { get; private set; } = 18f;

    public float FieldOfView { get; set; } = MathHelper.PiOver4;

    public Vector3 Position => Target + Offset * Distance;

    public Matrix View => Matrix.CreateLookAt(Position, Target, Vector3.Up);

    private Vector3 Offset => new(
        MathF.Cos(Pitch) * MathF.Sin(Yaw),
        MathF.Sin(Pitch),
        MathF.Cos(Pitch) * MathF.Cos(Yaw));

    public Matrix GetProjection(float aspectRatio) =>
        Matrix.CreatePerspectiveFieldOfView(FieldOfView, aspectRatio, NearPlane, FarPlane);

    /// <summary>Rotates around the target. Deltas are in radians, derived from mouse displacement.</summary>
    public void Orbit(float yawDelta, float pitchDelta)
    {
        Yaw = MathHelper.WrapAngle(Yaw + yawDelta);
        Pitch = Math.Clamp(Pitch + pitchDelta, -PitchLimit, PitchLimit);
    }

    /// <summary>
    /// Moves the target along the camera's right and up axes. Pixel deltas are converted using the
    /// distance to the target, so a drag moves the same amount of visible scene at any zoom level.
    /// </summary>
    public void Pan(float rightPixels, float upPixels, int viewportHeight)
    {
        if (viewportHeight <= 0)
        {
            return;
        }

        float worldUnitsPerPixel = 2f * Distance * MathF.Tan(FieldOfView * 0.5f) / viewportHeight;

        Matrix view = View;
        Vector3 right = new(view.M11, view.M21, view.M31);
        Vector3 up = new(view.M12, view.M22, view.M32);

        Target += (right * rightPixels + up * upPixels) * worldUnitsPerPixel;
    }

    /// <summary>Zooms toward the target. Multiplicative so each notch feels equal at any distance.</summary>
    public void Zoom(float notches)
    {
        Distance = Math.Clamp(Distance * MathF.Pow(ZoomPerNotch, -notches), MinDistance, MaxDistance);
    }

    public Ray ScreenPointToRay(Point screenPoint, XnaViewport viewport)
    {
        Matrix view = View;
        Matrix projection = GetProjection(viewport.AspectRatio);

        Vector3 near = viewport.Unproject(new Vector3(screenPoint.X, screenPoint.Y, 0f), projection, view, Matrix.Identity);
        Vector3 far = viewport.Unproject(new Vector3(screenPoint.X, screenPoint.Y, 1f), projection, view, Matrix.Identity);

        return new Ray(near, Vector3.Normalize(far - near));
    }
}
