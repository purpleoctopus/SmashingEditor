using Microsoft.Xna.Framework;
using SmashingEditor.World;

namespace SmashingEditor.World.Runtime;

public readonly struct WorldView
{
    public WorldView(Vector3 position, Matrix view, Matrix projection)
    {
        Position = position;
        View = view;
        Projection = projection;
    }

    public Vector3 Position { get; }
    public Matrix View { get; }
    public Matrix Projection { get; }
}

public static class WorldCamera
{
    public const float DefaultFovDegrees = 45f;
    public const float NearPlane = 0.1f;
    public const float FarPlane = 200f;

    /// <summary>
    /// Builds the gameplay view from an authored camera object. Identity rotation looks along −Z.
    /// Returns false when <paramref name="camera"/> is null, hidden, or has no camera component.
    /// </summary>
    public static bool TrySwitch(
        WorldObject? camera,
        IReadOnlyList<WorldObject> objects,
        float aspectRatio,
        out WorldView view,
        float nearPlane = NearPlane,
        float farPlane = FarPlane)
    {
        CameraComponent? component = camera?.GetComponent<CameraComponent>();
        if (camera is null || !camera.Visible || component is null || !component.Enabled)
        {
            view = default;
            return false;
        }

        float fov = component.FovDegrees > 0f ? component.FovDegrees : DefaultFovDegrees;
        float aspect = aspectRatio > 0f ? aspectRatio : 1f;
        view = new WorldView(
            WorldMath.WorldOrigin(camera, objects),
            WorldMath.ViewMatrix(camera, objects),
            Matrix.CreatePerspectiveFieldOfView(
                MathHelper.ToRadians(fov),
                aspect,
                nearPlane,
                farPlane));
        return true;
    }
}
