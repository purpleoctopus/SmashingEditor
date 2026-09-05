using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using SmashingEditor.Core.Scenes;

namespace SmashingEditor.App;

/// <summary>Which collider the viewport gizmo is editing. None means the object transform.</summary>
public enum ColliderEditTarget
{
    None,
    Collider,
    Collider2D
}

/// <summary>
/// Green wireframes for authored colliders. 3D box/sphere and XZ 2D box/circle match
/// <c>WorldCollision</c> (sphere uses max lossy scale; 2D ignores Y on size).
/// </summary>
internal static class ColliderGizmos
{
    public static readonly Color WireColor = new(40, 200, 72);
    public static readonly Color SelectedColor = new(72, 255, 96);
    public static readonly Color EditColor = new(180, 255, 160);

    private const int RingSegments = 32;

    public static Vector3 WorldCenter(SceneObject obj, Vector3Data localCenter, IReadOnlyList<SceneObject> objects) =>
        Vector3.Transform(ObjectTransform.ToXna(localCenter), ObjectTransform.AuthoredWorldMatrix(obj, objects));

    public static void Append(
        List<VertexPositionColor> lines,
        SceneObject obj,
        IReadOnlyList<SceneObject> objects,
        Color color3,
        Color color2)
    {
        if (!obj.Render.Visible)
        {
            return;
        }

        if (obj.Collider is { Enabled: true } collider)
        {
            if (collider.Kind == SceneColliderKind.Sphere)
            {
                AppendSphere(lines, obj, collider, objects, color3);
            }
            else
            {
                AppendBox(lines, obj, collider.Center, collider.Size, objects, color3);
            }
        }

        if (obj.Collider2D is { Enabled: true } collider2D)
        {
            if (collider2D.Kind == SceneCollider2DKind.Circle)
            {
                AppendCircle2D(lines, obj, collider2D, objects, color2);
            }
            else
            {
                AppendBox2D(lines, obj, collider2D, objects, color2);
            }
        }
    }

    public static Vector3[] BoxCorners(SceneObject obj, Vector3Data center, Vector3Data size, IReadOnlyList<SceneObject> objects)
    {
        Matrix world = ObjectTransform.AuthoredWorldMatrix(obj, objects);
        Vector3 c = ObjectTransform.ToXna(center);
        Vector3 h = ObjectTransform.ToXna(size) * 0.5f;
        Vector3[] corners = new Vector3[8];
        int n = 0;
        for (int x = -1; x <= 1; x += 2)
        {
            for (int y = -1; y <= 1; y += 2)
            {
                for (int z = -1; z <= 1; z += 2)
                {
                    corners[n++] = Vector3.Transform(c + new Vector3(x * h.X, y * h.Y, z * h.Z), world);
                }
            }
        }

        return corners;
    }

    private static void AppendBox(
        List<VertexPositionColor> lines,
        SceneObject obj,
        Vector3Data center,
        Vector3Data size,
        IReadOnlyList<SceneObject> objects,
        Color color)
    {
        Vector3[] c = BoxCorners(obj, center, size, objects);
        Line(lines, c[0], c[1], color);
        Line(lines, c[1], c[3], color);
        Line(lines, c[3], c[2], color);
        Line(lines, c[2], c[0], color);
        Line(lines, c[4], c[5], color);
        Line(lines, c[5], c[7], color);
        Line(lines, c[7], c[6], color);
        Line(lines, c[6], c[4], color);
        Line(lines, c[0], c[4], color);
        Line(lines, c[1], c[5], color);
        Line(lines, c[2], c[6], color);
        Line(lines, c[3], c[7], color);
    }

    private static void AppendSphere(
        List<VertexPositionColor> lines,
        SceneObject obj,
        ColliderData collider,
        IReadOnlyList<SceneObject> objects,
        Color color)
    {
        Matrix world = ObjectTransform.AuthoredWorldMatrix(obj, objects);
        Vector3 center = Vector3.Transform(ObjectTransform.ToXna(collider.Center), world);
        float radius = MathF.Max(collider.Radius, 0f) * MaxAxis(world);
        AppendRing(lines, center, Vector3.Right, Vector3.Up, radius, color);
        AppendRing(lines, center, Vector3.Right, Vector3.Backward, radius, color);
        AppendRing(lines, center, Vector3.Up, Vector3.Backward, radius, color);
    }

    private static void AppendBox2D(
        List<VertexPositionColor> lines,
        SceneObject obj,
        Collider2DData collider,
        IReadOnlyList<SceneObject> objects,
        Color color)
    {
        Matrix world = ObjectTransform.AuthoredWorldMatrix(obj, objects);
        Vector3 c = ObjectTransform.ToXna(collider.Center);
        Vector3 h = ObjectTransform.ToXna(collider.Size) * 0.5f;
        Vector3 a = Vector3.Transform(c + new Vector3(-h.X, 0f, -h.Z), world);
        Vector3 b = Vector3.Transform(c + new Vector3(h.X, 0f, -h.Z), world);
        Vector3 d = Vector3.Transform(c + new Vector3(h.X, 0f, h.Z), world);
        Vector3 e = Vector3.Transform(c + new Vector3(-h.X, 0f, h.Z), world);
        Line(lines, a, b, color);
        Line(lines, b, d, color);
        Line(lines, d, e, color);
        Line(lines, e, a, color);
    }

    private static void AppendCircle2D(
        List<VertexPositionColor> lines,
        SceneObject obj,
        Collider2DData collider,
        IReadOnlyList<SceneObject> objects,
        Color color)
    {
        Matrix world = ObjectTransform.AuthoredWorldMatrix(obj, objects);
        Vector3 center = Vector3.Transform(ObjectTransform.ToXna(collider.Center), world);
        float scale = MathF.Max(
            new Vector2(world.Right.X, world.Right.Z).Length(),
            new Vector2(world.Backward.X, world.Backward.Z).Length());
        AppendRing(lines, center, Vector3.Right, Vector3.Backward, MathF.Max(collider.Radius, 0f) * scale, color);
    }

    private static void AppendRing(
        List<VertexPositionColor> lines,
        Vector3 center,
        Vector3 axisA,
        Vector3 axisB,
        float radius,
        Color color)
    {
        if (radius < 1e-5f)
        {
            return;
        }

        axisA.Normalize();
        axisB.Normalize();
        Vector3 prev = center + axisA * radius;
        for (int i = 1; i <= RingSegments; i++)
        {
            float t = i * MathHelper.TwoPi / RingSegments;
            Vector3 next = center + (axisA * MathF.Cos(t) + axisB * MathF.Sin(t)) * radius;
            Line(lines, prev, next, color);
            prev = next;
        }
    }

    private static float MaxAxis(Matrix world) =>
        MathF.Max(world.Right.Length(), MathF.Max(world.Up.Length(), world.Backward.Length()));

    private static void Line(List<VertexPositionColor> lines, Vector3 a, Vector3 b, Color color)
    {
        lines.Add(new VertexPositionColor(a, color));
        lines.Add(new VertexPositionColor(b, color));
    }
}
