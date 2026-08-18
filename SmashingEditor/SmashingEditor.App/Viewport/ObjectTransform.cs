using Microsoft.Xna.Framework;
using SmashingEditor.Core.Scenes;

namespace SmashingEditor.App;

/// <summary>
/// Converts Core transform data into MonoGame matrices and bounds. Billboard math lives here so
/// the renderer, the picker, and asset preview share one definition.
/// </summary>
public static class ObjectTransform
{
    public static Vector3 ToXna(Vector3Data value) => new(value.X, value.Y, value.Z);

    public static Vector3Data FromXna(Vector3 value) => new(value.X, value.Y, value.Z);

    public static Vector3 VisualScale(
        SceneObject obj,
        Vector2? spritePixels,
        float pixelsPerUnit,
        float pipelineScale = 1f)
    {
        Vector3 scale = ToXna(obj.Transform.Scale);
        if (obj.Kind == SceneObjectKind.Sprite
            && spritePixels is Vector2 pixels
            && pixelsPerUnit > 0f)
        {
            return new Vector3(
                scale.X * (pixels.X / pixelsPerUnit),
                scale.Y * (pixels.Y / pixelsPerUnit),
                scale.Z);
        }

        if (obj.Kind == SceneObjectKind.Mesh && pipelineScale > 0f && pipelineScale != 1f)
        {
            return scale * pipelineScale;
        }

        return scale;
    }

    public static Matrix WorldMatrix(SceneObject obj, Vector3 cameraPosition, Vector3? visualScale = null)
    {
        Vector3 position = ToXna(obj.Transform.Position);
        Vector3 scale = visualScale ?? ToXna(obj.Transform.Scale);

        if (obj.Kind == SceneObjectKind.Sprite && obj.Render.Billboard)
        {
            return BillboardWorld(position, scale, cameraPosition, ToXna(obj.Transform.Rotation));
        }

        Vector3 rotation = ToXna(obj.Transform.Rotation);
        return Matrix.CreateScale(scale)
               * Matrix.CreateFromYawPitchRoll(
                   MathHelper.ToRadians(rotation.Y),
                   MathHelper.ToRadians(rotation.X),
                   MathHelper.ToRadians(rotation.Z))
               * Matrix.CreateTranslation(position);
    }

    /// <summary>
    /// Y-axis billboard: the quad stays vertical and yaws so its front (local −Z) faces the
    /// camera without mirroring. Authored Euler rotation is applied in the sprite's local frame
    /// so Z spins the art, X tilts it, and Y offsets yaw from the camera.
    /// </summary>
    public static Matrix BillboardWorld(
        Vector3 position,
        Vector3 scale,
        Vector3 cameraPosition,
        Vector3 rotationDegrees)
    {
        return Matrix.CreateScale(scale)
               * Matrix.CreateFromYawPitchRoll(
                   MathHelper.ToRadians(rotationDegrees.Y),
                   MathHelper.ToRadians(rotationDegrees.X),
                   MathHelper.ToRadians(rotationDegrees.Z))
               * BillboardOrientation(position, cameraPosition);
    }

    public static Matrix BillboardOrientation(Vector3 position, Vector3 cameraPosition)
    {
        Vector3 toCamera = cameraPosition - position;
        toCamera.Y = 0f;
        if (toCamera.LengthSquared() < 1e-8f)
        {
            toCamera = Vector3.Backward;
        }
        else
        {
            toCamera.Normalize();
        }

        Vector3 z = -toCamera;
        Vector3 x = Vector3.Cross(z, Vector3.Up);
        if (x.LengthSquared() < 1e-8f)
        {
            x = Vector3.Right;
        }
        else
        {
            x.Normalize();
        }

        Vector3 y = Vector3.Cross(x, z);
        return new Matrix(
            x.X, x.Y, x.Z, 0f,
            y.X, y.Y, y.Z, 0f,
            z.X, z.Y, z.Z, 0f,
            position.X, position.Y, position.Z, 1f);
    }

    /// <summary>
    /// Local AABB. Mesh and sprite both sit on y = 0 so a ground-plane spawn does not bury them.
    /// Sprite Z is given a little thickness so a paper-thin quad is still clickable.
    /// </summary>
    public static BoundingBox LocalBounds(SceneObjectKind kind) => kind switch
    {
        SceneObjectKind.Mesh => new BoundingBox(new Vector3(-0.5f, 0f, -0.5f), new Vector3(0.5f, 1f, 0.5f)),
        SceneObjectKind.Sprite => new BoundingBox(new Vector3(-0.5f, 0f, -0.08f), new Vector3(0.5f, 1f, 0.08f)),
        SceneObjectKind.Camera => new BoundingBox(new Vector3(-0.25f, -0.25f, -0.25f), new Vector3(0.25f, 0.25f, 0.25f)),
        SceneObjectKind.Light => new BoundingBox(new Vector3(-0.25f, -0.25f, -0.25f), new Vector3(0.25f, 0.25f, 0.25f)),
        _ => new BoundingBox(-Vector3.One * 0.5f, Vector3.One * 0.5f)
    };

    public static BoundingBox WorldBounds(
        SceneObject obj,
        Vector3 cameraPosition,
        Vector3? visualScale = null,
        BoundingBox? localBounds = null)
    {
        Vector3[] corners = (localBounds ?? LocalBounds(obj.Kind)).GetCorners();
        Matrix world = WorldMatrix(obj, cameraPosition, visualScale);
        for (int i = 0; i < corners.Length; i++)
        {
            corners[i] = Vector3.Transform(corners[i], world);
        }

        return BoundingBox.CreateFromPoints(corners);
    }

    public static Vector3[] WorldCorners(
        SceneObject obj,
        Vector3 cameraPosition,
        Vector3? visualScale = null,
        BoundingBox? localBounds = null)
    {
        Vector3[] corners = (localBounds ?? LocalBounds(obj.Kind)).GetCorners();
        Matrix world = WorldMatrix(obj, cameraPosition, visualScale);
        for (int i = 0; i < corners.Length; i++)
        {
            corners[i] = Vector3.Transform(corners[i], world);
        }

        return corners;
    }
}
