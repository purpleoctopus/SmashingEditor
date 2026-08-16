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

    public static Vector3 VisualScale(SceneObject obj, Vector2? spritePixels, float pixelsPerUnit)
    {
        Vector3 scale = ToXna(obj.Transform.Scale);
        if (obj.Kind != SceneObjectKind.Sprite
            || spritePixels is not Vector2 pixels
            || pixelsPerUnit <= 0f)
        {
            return scale;
        }

        return new Vector3(
            scale.X * (pixels.X / pixelsPerUnit),
            scale.Y * (pixels.Y / pixelsPerUnit),
            scale.Z);
    }

    public static Matrix WorldMatrix(SceneObject obj, Vector3 cameraPosition, Vector3? visualScale = null)
    {
        Vector3 position = ToXna(obj.Transform.Position);
        Vector3 scale = visualScale ?? ToXna(obj.Transform.Scale);

        if (obj.Kind == SceneObjectKind.Sprite && obj.Render.Billboard)
        {
            return BillboardWorld(position, scale, cameraPosition);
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
    /// Y-axis billboard: the quad stays vertical and yaws to face the camera. Full spherical
    /// billboards would tilt sprites onto the ground plane in a 2.5D view.
    /// </summary>
    public static Matrix BillboardWorld(Vector3 position, Vector3 scale, Vector3 cameraPosition)
    {
        Vector3 forward = cameraPosition - position;
        forward.Y = 0f;

        if (forward.LengthSquared() < 1e-8f)
        {
            forward = Vector3.Forward;
        }
        else
        {
            forward.Normalize();
        }

        return Matrix.CreateScale(scale) * Matrix.CreateWorld(position, forward, Vector3.Up);
    }

    /// <summary>
    /// Local AABB. Mesh and sprite both sit on y = 0 so a ground-plane spawn does not bury them.
    /// Sprite Z is given a little thickness so a paper-thin quad is still clickable.
    /// </summary>
    public static BoundingBox LocalBounds(SceneObjectKind kind) => kind switch
    {
        SceneObjectKind.Mesh => new BoundingBox(new Vector3(-0.5f, 0f, -0.5f), new Vector3(0.5f, 1f, 0.5f)),
        SceneObjectKind.Sprite => new BoundingBox(new Vector3(-0.5f, 0f, -0.08f), new Vector3(0.5f, 1f, 0.08f)),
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
