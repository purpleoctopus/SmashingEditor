using Microsoft.Xna.Framework;
using SmashingEditor.World;
using Numerics = System.Numerics;

namespace SmashingEditor.World.Runtime;

public static class WorldMath
{
    public const float PixelsPerUnit = 100f;

    [ThreadStatic]
    private static HashSet<string>? _visiting;

    public static Vector3 ToXna(Numerics.Vector3 value) => new(value.X, value.Y, value.Z);

    public static bool DrawsMesh(WorldObject obj) =>
        obj.GetComponent<MeshComponent>() is { Enabled: true };

    public static bool DrawsSprite(WorldObject obj) =>
        obj.GetComponent<SpriteComponent>() is { Enabled: true };

    public static bool HasLightComponent(WorldObject obj) =>
        obj.GetComponent<LightComponent>() is not null;

    public static bool HasCameraComponent(WorldObject obj) =>
        obj.GetComponent<CameraComponent>() is not null;

    public static Matrix LocalMatrix(WorldObject obj)
    {
        TransformComponent pose = obj.Transform;
        Vector3 position = ToXna(pose.Position);
        Vector3 rotation = ToXna(pose.Rotation);
        Vector3 scale = ToXna(pose.Scale);
        return Matrix.CreateScale(scale)
               * Matrix.CreateFromYawPitchRoll(
                   MathHelper.ToRadians(rotation.Y),
                   MathHelper.ToRadians(rotation.X),
                   MathHelper.ToRadians(rotation.Z))
               * Matrix.CreateTranslation(position);
    }

    public static string ParentId(WorldObject obj) => obj.Transform.Parent;

    public static Matrix WorldMatrix(WorldObject obj, IReadOnlyList<WorldObject> objects)
    {
        HashSet<string> visiting = _visiting ??= [];
        visiting.Clear();
        return WorldMatrix(obj, objects, visiting);
    }

    private static Matrix WorldMatrix(WorldObject obj, IReadOnlyList<WorldObject> objects, HashSet<string> visiting)
    {
        if (!visiting.Add(obj.Id))
        {
            return LocalMatrix(obj);
        }

        string parentId = ParentId(obj);
        if (string.IsNullOrWhiteSpace(parentId))
        {
            return LocalMatrix(obj);
        }

        WorldObject? parent = Find(objects, parentId);
        if (parent is null)
        {
            return LocalMatrix(obj);
        }

        return LocalMatrix(obj) * WorldMatrix(parent, objects, visiting);
    }

    public static Vector3 WorldOrigin(WorldObject obj, IReadOnlyList<WorldObject> objects) =>
        WorldMatrix(obj, objects).Translation;

    public static Matrix ViewMatrix(WorldObject camera, IReadOnlyList<WorldObject> objects)
    {
        Matrix world = WorldMatrix(camera, objects);
        if (!world.Decompose(out _, out Quaternion rotation, out Vector3 position))
        {
            position = world.Translation;
            rotation = Quaternion.Identity;
        }

        return Matrix.Invert(Matrix.CreateFromQuaternion(rotation) * Matrix.CreateTranslation(position));
    }

    public static Matrix SpriteWorld(
        WorldObject obj,
        IReadOnlyList<WorldObject> objects,
        Vector3 visualScale,
        Vector3 cameraPosition)
    {
        TransformComponent pose = obj.Transform;
        Vector3 position = ToXna(pose.Position);
        Vector3 rotation = ToXna(pose.Rotation);
        Matrix local = Matrix.CreateScale(visualScale)
                       * Matrix.CreateFromYawPitchRoll(
                           MathHelper.ToRadians(rotation.Y),
                           MathHelper.ToRadians(rotation.X),
                           MathHelper.ToRadians(rotation.Z))
                       * Matrix.CreateTranslation(position);

        string parentId = ParentId(obj);
        WorldObject? parent = string.IsNullOrWhiteSpace(parentId) ? null : Find(objects, parentId);
        Matrix world = parent is null ? local : local * WorldMatrix(parent, objects);
        if (!(obj.GetComponent<SpriteComponent>()?.Billboard ?? obj.Billboard))
        {
            return world;
        }

        if (!world.Decompose(out Vector3 lossyScale, out _, out Vector3 origin))
        {
            origin = world.Translation;
            lossyScale = visualScale;
        }

        return BillboardWorld(origin, lossyScale, cameraPosition, rotation);
    }

    public static Matrix BillboardWorld(Vector3 position, Vector3 scale, Vector3 cameraPosition, Vector3 rotationDegrees)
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
        Vector3 x = Vector3.Cross(Vector3.Up, z);
        if (x.LengthSquared() < 1e-8f)
        {
            x = Vector3.Right;
        }
        else
        {
            x.Normalize();
        }

        Vector3 y = Vector3.Cross(z, x);
        Matrix facing = new(
            x.X, x.Y, x.Z, 0f,
            y.X, y.Y, y.Z, 0f,
            z.X, z.Y, z.Z, 0f,
            0f, 0f, 0f, 1f);

        return Matrix.CreateScale(scale)
               * Matrix.CreateFromYawPitchRoll(
                   MathHelper.ToRadians(rotationDegrees.Y),
                   MathHelper.ToRadians(rotationDegrees.X),
                   MathHelper.ToRadians(rotationDegrees.Z))
               * facing
               * Matrix.CreateTranslation(position);
    }

    public static Vector3 SpriteVisualScale(WorldObject obj, Point? texturePixels)
    {
        Vector3 scale = ToXna(obj.Transform.Scale);
        if (texturePixels is Point pixels && PixelsPerUnit > 0f)
        {
            return new Vector3(
                scale.X * (pixels.X / PixelsPerUnit),
                scale.Y * (pixels.Y / PixelsPerUnit),
                scale.Z);
        }

        return scale;
    }

    public static Vector3 LightTravel(Matrix world)
    {
        Vector3 travel = Vector3.TransformNormal(Vector3.Down, world);
        if (travel.LengthSquared() < 1e-12f)
        {
            return Vector3.Down;
        }

        travel.Normalize();
        return travel;
    }

    public static WorldObject? Find(IReadOnlyList<WorldObject> objects, string id)
    {
        for (int i = 0; i < objects.Count; i++)
        {
            if (objects[i].Id == id)
            {
                return objects[i];
            }
        }

        return null;
    }
}
