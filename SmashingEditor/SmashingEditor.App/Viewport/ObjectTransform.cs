using Microsoft.Xna.Framework;
using SmashingEditor.Core.Scenes;

namespace SmashingEditor.App;

/// <summary>
/// Converts Core transform data into MonoGame matrices and bounds. Billboard math lives here so
/// the renderer, the picker, and asset preview share one definition.
/// </summary>
public static class ObjectTransform
{
    /// <summary>
    /// Half-extent of a unit primitive. Click-to-place adds this on Y so a centered mesh/sprite
    /// still rests on the ground plane.
    /// </summary>
    public const float PrimitiveHalfExtent = 0.5f;

    public static Vector3 ToXna(Vector3Data value) => new(value.X, value.Y, value.Z);

    public static Vector3Data FromXna(Vector3 value) => new(value.X, value.Y, value.Z);

    public static Vector3 VisualScale(
        SceneObject obj,
        Vector2? spritePixels,
        float pixelsPerUnit,
        float pipelineScale = 1f)
    {
        Vector3 scale = ToXna(obj.Transform.Scale);
        if (obj.Sprite is not null
            && spritePixels is Vector2 pixels
            && pixelsPerUnit > 0f)
        {
            return new Vector3(
                scale.X * (pixels.X / pixelsPerUnit),
                scale.Y * (pixels.Y / pixelsPerUnit),
                scale.Z);
        }

        if (obj.Mesh is not null && pipelineScale > 0f && pipelineScale != 1f)
        {
            return scale * pipelineScale;
        }

        return scale;
    }

    public static Matrix LocalMatrix(SceneObject obj) =>
        LocalMatrix(obj.Transform.Position, obj.Transform.Rotation, obj.Transform.Scale);

    public static Matrix LocalMatrix(Vector3Data position, Vector3Data rotation, Vector3Data scale)
    {
        Vector3 rot = ToXna(rotation);
        return Matrix.CreateScale(ToXna(scale))
               * Matrix.CreateFromYawPitchRoll(
                   MathHelper.ToRadians(rot.Y),
                   MathHelper.ToRadians(rot.X),
                   MathHelper.ToRadians(rot.Z))
               * Matrix.CreateTranslation(ToXna(position));
    }

    public static Matrix ParentWorldMatrix(SceneObject obj, IReadOnlyList<SceneObject>? objects)
    {
        string? parentId = SceneHierarchy.Normalize(obj.Parent);
        if (parentId is null || objects is null)
        {
            return Matrix.Identity;
        }

        if (SceneHierarchy.CreatesCycle(objects, obj.Id, parentId))
        {
            return Matrix.Identity;
        }

        SceneObject? parent = SceneHierarchy.Find(objects, parentId);
        return parent is null ? Matrix.Identity : AuthoredWorldMatrix(parent, objects);
    }

    /// <summary>
    /// Parent chain times local TRS, without billboard or sprite pixel scale. Gizmos and
    /// reparenting use this so authored values round-trip.
    /// </summary>
    public static Matrix AuthoredWorldMatrix(SceneObject obj, IReadOnlyList<SceneObject>? objects) =>
        LocalMatrix(obj) * ParentWorldMatrix(obj, objects);

    public static Vector3 WorldTranslation(SceneObject obj, IReadOnlyList<SceneObject>? objects) =>
        AuthoredWorldMatrix(obj, objects).Translation;

    public static CameraSettings WorldCameraSettings(SceneObject obj, IReadOnlyList<SceneObject>? objects)
    {
        CameraSettings settings = SceneCameras.ToSettings(obj);
        settings.Position = FromXna(WorldTranslation(obj, objects));
        settings.Rotation = FromXna(ToEulerDegrees(AuthoredWorldMatrix(obj, objects)));
        return settings;
    }

    /// <summary>View matrix from the camera object's world pose (scale stripped). Identity looks along −Z.</summary>
    public static Matrix WorldCameraView(SceneObject obj, IReadOnlyList<SceneObject>? objects)
    {
        Matrix world = AuthoredWorldMatrix(obj, objects);
        if (!world.Decompose(out _, out Quaternion rotation, out Vector3 position))
        {
            position = world.Translation;
            rotation = Quaternion.Identity;
        }

        return Matrix.Invert(Matrix.CreateFromQuaternion(rotation) * Matrix.CreateTranslation(position));
    }

    public static float WorldCameraFov(SceneObject obj) =>
        obj.Camera?.FovDegrees ?? SceneCameras.DefaultFovDegrees;

    public static Vector3 WorldLightTravel(SceneObject obj, IReadOnlyList<SceneObject>? objects)
    {
        Vector3 travel = Vector3.TransformNormal(Vector3.Down, AuthoredWorldMatrix(obj, objects));
        if (travel.LengthSquared() < 1e-12f)
        {
            return Vector3.Down;
        }

        travel.Normalize();
        return travel;
    }

    public static Matrix WorldMatrix(SceneObject obj, Vector3 cameraPosition, Vector3? visualScale = null) =>
        WorldMatrix(obj, cameraPosition, visualScale, null);

    public static Matrix WorldMatrix(
        SceneObject obj,
        Vector3 cameraPosition,
        Vector3? visualScale,
        IReadOnlyList<SceneObject>? objects)
    {
        Vector3 scale = visualScale ?? ToXna(obj.Transform.Scale);
        Matrix local = LocalMatrix(obj.Transform.Position, obj.Transform.Rotation, FromXna(scale));
        Matrix world = local * ParentWorldMatrix(obj, objects);
        if (obj.Sprite is not null && obj.Render.Billboard)
        {
            if (!world.Decompose(out Vector3 lossyScale, out _, out Vector3 position))
            {
                position = world.Translation;
                lossyScale = scale;
            }

            return BillboardWorld(position, lossyScale, cameraPosition, ToXna(obj.Transform.Rotation));
        }

        return world;
    }

    public static bool TryLocalFromWorld(
        SceneObject obj,
        IReadOnlyList<SceneObject>? objects,
        Matrix world,
        out Vector3Data position,
        out Vector3Data rotation,
        out Vector3Data scale,
        Vector3Data? nearestRotation = null)
    {
        position = Vector3Data.Zero;
        rotation = Vector3Data.Zero;
        scale = Vector3Data.One;
        Matrix parent = ParentWorldMatrix(obj, objects);
        if (!TryInvert(parent, out Matrix inverseParent))
        {
            return false;
        }

        Matrix local = world * inverseParent;
        Vector3 translation = local.Translation;
        if (!local.Decompose(out Vector3 localScale, out Quaternion quaternion, out _))
        {
            return false;
        }

        if (MathF.Abs(localScale.X) < 1e-5f || MathF.Abs(localScale.Y) < 1e-5f || MathF.Abs(localScale.Z) < 1e-5f)
        {
            return false;
        }

        if (!IsFinite(translation) || !IsFinite(localScale))
        {
            return false;
        }

        position = FromXna(translation);
        Vector3 euler = ToEulerDegrees(quaternion);
        if (nearestRotation is Vector3Data nearest)
        {
            euler = ClosestEulerDegrees(euler, ToXna(nearest));
        }

        rotation = FromXna(euler);
        scale = FromXna(localScale);
        return true;
    }

    public static bool TryWriteLocalFromWorld(
        SceneObject obj,
        IReadOnlyList<SceneObject>? objects,
        Matrix world)
    {
        if (!TryLocalFromWorld(obj, objects, world, out Vector3Data position, out Vector3Data rotation, out Vector3Data scale))
        {
            return false;
        }

        obj.Transform.Position = position;
        obj.Transform.Rotation = rotation;
        obj.Transform.Scale = scale;
        return true;
    }

    public static bool TryLocalPositionFromWorld(
        SceneObject obj,
        IReadOnlyList<SceneObject>? objects,
        Matrix world,
        out Vector3Data position)
    {
        position = Vector3Data.Zero;
        Matrix parent = ParentWorldMatrix(obj, objects);
        if (!TryInvert(parent, out Matrix inverseParent))
        {
            return false;
        }

        Vector3 translation = (world * inverseParent).Translation;
        if (!IsFinite(translation))
        {
            return false;
        }

        position = FromXna(translation);
        return true;
    }

    public static bool TryWriteLocalPositionFromWorld(
        SceneObject obj,
        IReadOnlyList<SceneObject>? objects,
        Matrix world)
    {
        if (!TryLocalPositionFromWorld(obj, objects, world, out Vector3Data position))
        {
            return false;
        }

        obj.Transform.Position = position;
        return true;
    }

    /// <summary>
    /// Inverse of <see cref="Matrix.CreateFromYawPitchRoll"/> (degrees: pitch X, yaw Y, roll Z).
    /// MonoGame stores that as YXZ; pitch is <c>asin(-M32)</c>, not <c>M23</c>.
    /// </summary>
    public static Vector3 ToEulerDegrees(Quaternion quaternion) =>
        ToEulerDegrees(Matrix.CreateFromQuaternion(quaternion));

    public static Vector3 ToEulerDegrees(Matrix m)
    {
        float pitch = MathF.Asin(MathHelper.Clamp(-m.M32, -1f, 1f));
        float yaw;
        float roll;
        if (MathF.Abs(MathF.Cos(pitch)) > 1e-4f)
        {
            yaw = MathF.Atan2(m.M31, m.M33);
            roll = MathF.Atan2(m.M12, m.M22);
        }
        else
        {
            roll = 0f;
            yaw = MathF.Atan2(-m.M13, m.M11);
        }

        return new Vector3(
            MathHelper.ToDegrees(pitch),
            MathHelper.ToDegrees(yaw),
            MathHelper.ToDegrees(roll));
    }

    public static Vector3 ClosestEulerDegrees(Vector3 euler, Vector3 previous)
    {
        Vector3 matched = MatchTurns(euler, previous);
        Vector3 alternate = MatchTurns(
            new Vector3(180f - euler.X, euler.Y + 180f, euler.Z + 180f),
            previous);
        return DistanceSquared(matched, previous) <= DistanceSquared(alternate, previous)
            ? matched
            : alternate;
    }

    private static Vector3 MatchTurns(Vector3 euler, Vector3 previous) =>
        new(
            previous.X + DeltaDegrees(euler.X - previous.X),
            previous.Y + DeltaDegrees(euler.Y - previous.Y),
            previous.Z + DeltaDegrees(euler.Z - previous.Z));

    private static float DeltaDegrees(float degrees)
    {
        degrees %= 360f;
        if (degrees > 180f)
        {
            degrees -= 360f;
        }

        if (degrees <= -180f)
        {
            degrees += 360f;
        }

        return degrees;
    }

    private static float DistanceSquared(Vector3 a, Vector3 b)
    {
        float dx = a.X - b.X;
        float dy = a.Y - b.Y;
        float dz = a.Z - b.Z;
        return dx * dx + dy * dy + dz * dz;
    }

    private static bool TryInvert(Matrix matrix, out Matrix inverse)
    {
        inverse = Matrix.Invert(matrix);
        return float.IsFinite(inverse.M11)
               && float.IsFinite(inverse.M22)
               && float.IsFinite(inverse.M33)
               && float.IsFinite(inverse.M44)
               && MathF.Abs(inverse.M11) < 1e8f;
    }

    private static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);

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

    public static Vector3 SitOnGround(Vector3 groundHit, SceneObjectKind kind)
    {
        if (kind is SceneObjectKind.Mesh or SceneObjectKind.Sprite)
        {
            groundHit.Y += PrimitiveHalfExtent;
        }

        return groundHit;
    }

    /// <summary>
    /// Lowest authored Y of the local AABB. Used to snap a centered mesh/sprite onto the ground.
    /// </summary>
    public static float AuthoredMinY(SceneObject obj, IReadOnlyList<SceneObject>? objects)
    {
        Vector3[] corners = LocalBounds(obj).GetCorners();
        Matrix world = AuthoredWorldMatrix(obj, objects);
        float min = float.PositiveInfinity;
        for (int i = 0; i < corners.Length; i++)
        {
            min = MathF.Min(min, Vector3.Transform(corners[i], world).Y);
        }

        return min;
    }

    /// <summary>
    /// Local AABB. Mesh and sprite are centered on the origin so the gizmo sits in the volume.
    /// Sprite Z is given a little thickness so a paper-thin quad is still clickable.
    /// </summary>
    public static BoundingBox LocalBounds(SceneObject obj)
    {
        if (obj.Sprite is not null)
        {
            return new BoundingBox(new Vector3(-0.5f, -0.5f, -0.08f), new Vector3(0.5f, 0.5f, 0.08f));
        }

        if (obj.Mesh is not null)
        {
            return new BoundingBox(new Vector3(-0.5f, -0.5f, -0.5f), new Vector3(0.5f, 0.5f, 0.5f));
        }

        return new BoundingBox(new Vector3(-0.25f, -0.25f, -0.25f), new Vector3(0.25f, 0.25f, 0.25f));
    }

    public static BoundingBox WorldBounds(
        SceneObject obj,
        Vector3 cameraPosition,
        Vector3? visualScale = null,
        BoundingBox? localBounds = null,
        IReadOnlyList<SceneObject>? objects = null)
    {
        Vector3[] corners = (localBounds ?? LocalBounds(obj)).GetCorners();
        Matrix world = WorldMatrix(obj, cameraPosition, visualScale, objects);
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
        BoundingBox? localBounds = null,
        IReadOnlyList<SceneObject>? objects = null)
    {
        Vector3[] corners = (localBounds ?? LocalBounds(obj)).GetCorners();
        Matrix world = WorldMatrix(obj, cameraPosition, visualScale, objects);
        for (int i = 0; i < corners.Length; i++)
        {
            corners[i] = Vector3.Transform(corners[i], world);
        }

        return corners;
    }
}
