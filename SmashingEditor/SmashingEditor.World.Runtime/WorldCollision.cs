using Microsoft.Xna.Framework;
using SmashingEditor.World;
using Numerics = System.Numerics;

namespace SmashingEditor.World.Runtime;

/// <summary>
/// Overlap tests for <see cref="ColliderComponent"/> and <see cref="Collider2DComponent"/>.
/// 3D and 2D never hit each other. 2D is the XZ ground plane. No physics response.
/// Call after spawn poses are current; <see cref="WorldPlayback.Sync"/> does this.
/// </summary>
public static class WorldCollision
{
    public static void Step(WorldSpawn[] spawns)
    {
        for (int i = 0; i < spawns.Length; i++)
        {
            WorldObject obj = spawns[i].Source;
            obj.GetComponent<ColliderComponent>()?.BeginContacts();
            obj.GetComponent<Collider2DComponent>()?.BeginContacts();
        }

        for (int i = 0; i < spawns.Length; i++)
        {
            ColliderComponent? a3 = ActiveCollider(spawns[i]);
            Collider2DComponent? a2 = ActiveCollider2D(spawns[i]);
            for (int j = i + 1; j < spawns.Length; j++)
            {
                if (a3 is not null)
                {
                    ColliderComponent? b3 = ActiveCollider(spawns[j]);
                    if (b3 is not null && Overlaps3D(spawns[i], a3, spawns[j], b3))
                    {
                        a3.AddContact(spawns[j].Source);
                        b3.AddContact(spawns[i].Source);
                    }
                }

                if (a2 is not null)
                {
                    Collider2DComponent? b2 = ActiveCollider2D(spawns[j]);
                    if (b2 is not null && Overlaps2D(spawns[i], a2, spawns[j], b2))
                    {
                        a2.AddContact(spawns[j].Source);
                        b2.AddContact(spawns[i].Source);
                    }
                }
            }
        }

        for (int i = 0; i < spawns.Length; i++)
        {
            WorldObject obj = spawns[i].Source;
            obj.GetComponent<ColliderComponent>()?.EndContacts();
            obj.GetComponent<Collider2DComponent>()?.EndContacts();
        }
    }

    private static ColliderComponent? ActiveCollider(WorldSpawn spawn)
    {
        WorldObject obj = spawn.Source;
        if (!obj.Visible)
        {
            return null;
        }

        ColliderComponent? collider = obj.GetComponent<ColliderComponent>();
        return collider is { Enabled: true } ? collider : null;
    }

    private static Collider2DComponent? ActiveCollider2D(WorldSpawn spawn)
    {
        WorldObject obj = spawn.Source;
        if (!obj.Visible)
        {
            return null;
        }

        Collider2DComponent? collider = obj.GetComponent<Collider2DComponent>();
        return collider is { Enabled: true } ? collider : null;
    }

    private static bool Overlaps3D(
        WorldSpawn spawnA,
        ColliderComponent a,
        WorldSpawn spawnB,
        ColliderComponent b)
    {
        if (a.Kind == WorldColliderKind.Sphere && b.Kind == WorldColliderKind.Sphere)
        {
            Sphere sa = ToSphere(spawnA.World, a.Center, a.Radius);
            Sphere sb = ToSphere(spawnB.World, b.Center, b.Radius);
            float r = sa.Radius + sb.Radius;
            return Vector3.DistanceSquared(sa.Center, sb.Center) <= r * r;
        }

        if (a.Kind == WorldColliderKind.Sphere)
        {
            return SphereOverlapsObb(ToSphere(spawnA.World, a.Center, a.Radius), ToObb(spawnB.World, b.Center, b.Size));
        }

        if (b.Kind == WorldColliderKind.Sphere)
        {
            return SphereOverlapsObb(ToSphere(spawnB.World, b.Center, b.Radius), ToObb(spawnA.World, a.Center, a.Size));
        }

        return OverlapObb(ToObb(spawnA.World, a.Center, a.Size), ToObb(spawnB.World, b.Center, b.Size));
    }

    private static bool Overlaps2D(
        WorldSpawn spawnA,
        Collider2DComponent a,
        WorldSpawn spawnB,
        Collider2DComponent b)
    {
        if (a.Kind == WorldCollider2DKind.Circle && b.Kind == WorldCollider2DKind.Circle)
        {
            Circle ca = ToCircle(spawnA.World, a.Center, a.Radius);
            Circle cb = ToCircle(spawnB.World, b.Center, b.Radius);
            float r = ca.Radius + cb.Radius;
            return Vector2.DistanceSquared(ca.Center, cb.Center) <= r * r;
        }

        if (a.Kind == WorldCollider2DKind.Circle)
        {
            return CircleOverlapsObb2(ToCircle(spawnA.World, a.Center, a.Radius), ToObb2(spawnB.World, b.Center, b.Size));
        }

        if (b.Kind == WorldCollider2DKind.Circle)
        {
            return CircleOverlapsObb2(ToCircle(spawnB.World, b.Center, b.Radius), ToObb2(spawnA.World, a.Center, a.Size));
        }

        return OverlapObb2(ToObb2(spawnA.World, a.Center, a.Size), ToObb2(spawnB.World, b.Center, b.Size));
    }

    private static Sphere ToSphere(Matrix world, Numerics.Vector3 localCenter, float radius)
    {
        Vector3 center = Vector3.Transform(WorldMath.ToXna(localCenter), world);
        float scale = MathF.Max(world.Right.Length(), MathF.Max(world.Up.Length(), world.Backward.Length()));
        return new Sphere(center, MathF.Max(radius, 0f) * scale);
    }

    private static Obb ToObb(Matrix world, Numerics.Vector3 localCenter, Numerics.Vector3 size)
    {
        Vector3 center = Vector3.Transform(WorldMath.ToXna(localCenter), world);
        Vector3 half = WorldMath.ToXna(size) * 0.5f;
        return new Obb(center, world.Right * half.X, world.Up * half.Y, world.Backward * half.Z);
    }

    private static Circle ToCircle(Matrix world, Numerics.Vector3 localCenter, float radius)
    {
        Vector3 center = Vector3.Transform(WorldMath.ToXna(localCenter), world);
        float scale = MathF.Max(new Vector2(world.Right.X, world.Right.Z).Length(), new Vector2(world.Backward.X, world.Backward.Z).Length());
        return new Circle(new Vector2(center.X, center.Z), MathF.Max(radius, 0f) * scale);
    }

    private static Obb2 ToObb2(Matrix world, Numerics.Vector3 localCenter, Numerics.Vector3 size)
    {
        Vector3 center = Vector3.Transform(WorldMath.ToXna(localCenter), world);
        Vector3 half = WorldMath.ToXna(size) * 0.5f;
        Vector3 axisX = world.Right * half.X;
        Vector3 axisZ = world.Backward * half.Z;
        return new Obb2(new Vector2(center.X, center.Z), new Vector2(axisX.X, axisX.Z), new Vector2(axisZ.X, axisZ.Z));
    }

    private static bool SphereOverlapsObb(Sphere sphere, Obb box)
    {
        Vector3 closest = ClosestPoint(sphere.Center, box);
        return Vector3.DistanceSquared(sphere.Center, closest) <= sphere.Radius * sphere.Radius;
    }

    private static Vector3 ClosestPoint(Vector3 point, Obb box)
    {
        Vector3 d = point - box.Center;
        Vector3 closest = box.Center;
        closest += ClampAxis(d, box.AxisX);
        closest += ClampAxis(d, box.AxisY);
        closest += ClampAxis(d, box.AxisZ);
        return closest;
    }

    private static Vector3 ClampAxis(Vector3 delta, Vector3 axis)
    {
        float lenSq = axis.LengthSquared();
        if (lenSq < 1e-12f)
        {
            return Vector3.Zero;
        }

        float t = MathHelper.Clamp(Vector3.Dot(delta, axis) / lenSq, -1f, 1f);
        return axis * t;
    }

    private static bool OverlapObb(Obb a, Obb b)
    {
        Vector3[] axes =
        [
            a.AxisX, a.AxisY, a.AxisZ,
            b.AxisX, b.AxisY, b.AxisZ,
            Vector3.Cross(a.AxisX, b.AxisX),
            Vector3.Cross(a.AxisX, b.AxisY),
            Vector3.Cross(a.AxisX, b.AxisZ),
            Vector3.Cross(a.AxisY, b.AxisX),
            Vector3.Cross(a.AxisY, b.AxisY),
            Vector3.Cross(a.AxisY, b.AxisZ),
            Vector3.Cross(a.AxisZ, b.AxisX),
            Vector3.Cross(a.AxisZ, b.AxisY),
            Vector3.Cross(a.AxisZ, b.AxisZ)
        ];

        for (int i = 0; i < axes.Length; i++)
        {
            if (axes[i].LengthSquared() < 1e-12f)
            {
                continue;
            }

            if (!IntervalOverlap(Project(a, axes[i]), Project(b, axes[i])))
            {
                return false;
            }
        }

        return true;
    }

    private static (float Min, float Max) Project(Obb box, Vector3 axis)
    {
        Vector3 n = Vector3.Normalize(axis);
        float c = Vector3.Dot(box.Center, n);
        float r = MathF.Abs(Vector3.Dot(box.AxisX, n))
                  + MathF.Abs(Vector3.Dot(box.AxisY, n))
                  + MathF.Abs(Vector3.Dot(box.AxisZ, n));
        return (c - r, c + r);
    }

    private static bool CircleOverlapsObb2(Circle circle, Obb2 box)
    {
        Vector2 closest = ClosestPoint(circle.Center, box);
        return Vector2.DistanceSquared(circle.Center, closest) <= circle.Radius * circle.Radius;
    }

    private static Vector2 ClosestPoint(Vector2 point, Obb2 box)
    {
        Vector2 d = point - box.Center;
        Vector2 closest = box.Center;
        closest += ClampAxis(d, box.AxisX);
        closest += ClampAxis(d, box.AxisZ);
        return closest;
    }

    private static Vector2 ClampAxis(Vector2 delta, Vector2 axis)
    {
        float lenSq = axis.LengthSquared();
        if (lenSq < 1e-12f)
        {
            return Vector2.Zero;
        }

        float t = MathHelper.Clamp(Vector2.Dot(delta, axis) / lenSq, -1f, 1f);
        return axis * t;
    }

    private static bool OverlapObb2(Obb2 a, Obb2 b)
    {
        Vector2[] axes = [a.AxisX, a.AxisZ, b.AxisX, b.AxisZ];
        for (int i = 0; i < axes.Length; i++)
        {
            if (axes[i].LengthSquared() < 1e-12f)
            {
                continue;
            }

            if (!IntervalOverlap(Project(a, axes[i]), Project(b, axes[i])))
            {
                return false;
            }
        }

        return true;
    }

    private static (float Min, float Max) Project(Obb2 box, Vector2 axis)
    {
        Vector2 n = Vector2.Normalize(axis);
        float c = Vector2.Dot(box.Center, n);
        float r = MathF.Abs(Vector2.Dot(box.AxisX, n)) + MathF.Abs(Vector2.Dot(box.AxisZ, n));
        return (c - r, c + r);
    }

    private static bool IntervalOverlap((float Min, float Max) a, (float Min, float Max) b) =>
        a.Max >= b.Min && b.Max >= a.Min;

    private readonly record struct Sphere(Vector3 Center, float Radius);

    private readonly record struct Obb(Vector3 Center, Vector3 AxisX, Vector3 AxisY, Vector3 AxisZ);

    private readonly record struct Circle(Vector2 Center, float Radius);

    private readonly record struct Obb2(Vector2 Center, Vector2 AxisX, Vector2 AxisZ);
}
