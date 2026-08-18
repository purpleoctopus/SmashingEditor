using Microsoft.Xna.Framework;
using SmashingEditor.Core.Scenes;

namespace SmashingEditor.App;

/// <summary>
/// Light cameras for shadow maps. Directional maps are fitted to the scene along the sun
/// direction (gizmo position is ignored). Spot and point project from the light origin.
/// </summary>
internal static class ShadowProjection
{
    public const float Dir = 0f;
    public const float Point = 1f;
    public const float Spot = 2f;
    public const float Unused = -1f;

    public static bool TrySceneBounds(
        IReadOnlyList<SceneObject> objects,
        Vector3 cameraPosition,
        Func<SceneObject, PreviewSlot>? preview,
        float pixelsPerUnit,
        out BoundingSphere bounds)
    {
        Vector3 min = new(float.PositiveInfinity);
        Vector3 max = new(float.NegativeInfinity);
        bool any = false;
        for (int i = 0; i < objects.Count; i++)
        {
            SceneObject obj = objects[i];
            if (!obj.Render.Visible || obj.Kind is SceneObjectKind.Camera or SceneObjectKind.Light)
            {
                continue;
            }

            PreviewSlot slot = preview?.Invoke(obj) ?? PreviewSlot.Unassigned;
            Vector3 scale = obj.Kind == SceneObjectKind.Sprite
                ? ObjectTransform.VisualScale(
                    obj,
                    slot.Status == PreviewStatus.Ready ? slot.PixelSize : null,
                    pixelsPerUnit)
                : ObjectTransform.VisualScale(obj, null, 1f, slot.PipelineScale);
            BoundingBox box = ObjectTransform.WorldBounds(obj, cameraPosition, scale, slot.LocalBounds, objects);
            min = Vector3.Min(min, box.Min);
            max = Vector3.Max(max, box.Max);
            any = true;
        }

        if (!any)
        {
            bounds = default;
            return false;
        }

        bounds = BoundingSphere.CreateFromBoundingBox(new BoundingBox(min, max));
        bounds.Radius = MathF.Max(bounds.Radius, 1f);
        return true;
    }

    public static bool TryDirectional(Vector3 travel, BoundingSphere scene, out Matrix view, out Matrix projection)
    {
        view = Matrix.Identity;
        projection = Matrix.Identity;
        if (!IsFinite(travel) || travel.LengthSquared() < 1e-8f)
        {
            return false;
        }

        travel.Normalize();
        Vector3 center = scene.Center;
        float radius = MathF.Max(scene.Radius, 1f);
        Vector3 eye = center - (travel * (radius + 2f));
        Vector3 up = MathF.Abs(Vector3.Dot(travel, Vector3.Up)) > 0.94f ? Vector3.Backward : Vector3.Up;
        view = Matrix.CreateLookAt(eye, center, up);
        float size = radius * 2.4f;
        projection = Matrix.CreateOrthographic(size, size, 0.5f, (radius * 4f) + 4f);
        return true;
    }

    public static bool TryFromLight(
        SceneObject light,
        BoundingSphere scene,
        out ShadowCamera camera,
        IReadOnlyList<SceneObject>? objects = null)
    {
        camera = default;
        if (!SceneLights.IsLight(light) || !light.Render.Visible)
        {
            return false;
        }

        LightData data = light.Light ?? new LightData();
        Vector3 color = ToXna(data.Color) * MathF.Max(data.Intensity, 0f);
        if (!IsFinite(color) || color.LengthSquared() < 1e-8f)
        {
            return false;
        }

        Vector3 position = ObjectTransform.WorldTranslation(light, objects);
        Vector3 travel = ObjectTransform.WorldLightTravel(light, objects);
        if (!IsFinite(travel) || travel.LengthSquared() < 1e-8f)
        {
            return false;
        }

        travel.Normalize();
        Matrix view;
        Matrix projection;
        float type;
        float range = data.Range;
        switch (data.Kind)
        {
            case SceneLightKind.Directional:
                if (!TryDirectional(travel, scene, out view, out projection))
                {
                    return false;
                }

                type = Dir;
                range = 0f;
                break;
            case SceneLightKind.Point:
                if (!float.IsFinite(range) || range <= 0f || !IsFinite(position))
                {
                    return false;
                }

                if (!TryPoint(position, range, scene, out view, out projection))
                {
                    return false;
                }

                type = Point;
                break;
            case SceneLightKind.Spot:
                if (!float.IsFinite(range) || range <= 0f || !IsFinite(position))
                {
                    return false;
                }

                if (!TrySpot(position, travel, range, data.OuterConeDegrees, out view, out projection))
                {
                    return false;
                }

                type = Spot;
                break;
            default:
                return false;
        }

        float inner = MathF.Cos(MathHelper.ToRadians(MathF.Max(data.InnerConeDegrees, 0.1f)));
        float outer = MathF.Cos(MathHelper.ToRadians(MathF.Max(data.OuterConeDegrees, data.InnerConeDegrees + 0.1f)));
        camera = new ShadowCamera(view, projection, color, position, travel, type, range, inner, outer);
        return true;
    }

    public static bool TryPoint(Vector3 position, float range, BoundingSphere scene, out Matrix view, out Matrix projection)
    {
        view = Matrix.Identity;
        projection = Matrix.Identity;
        Vector3 target = scene.Center;
        Vector3 look = target - position;
        if (look.LengthSquared() < 1e-6f)
        {
            look = Vector3.Down;
        }
        else
        {
            look.Normalize();
        }

        Vector3 up = MathF.Abs(Vector3.Dot(look, Vector3.Up)) > 0.94f ? Vector3.Backward : Vector3.Up;
        view = Matrix.CreateLookAt(position, position + look, up);
        float dist = Vector3.Distance(position, scene.Center);
        float fov = 2f * MathF.Atan((scene.Radius + 0.5f) / MathF.Max(dist, 0.1f));
        fov = Math.Clamp(fov, MathHelper.ToRadians(90f), MathHelper.ToRadians(170f));
        float near = 0.2f;
        float far = MathF.Max(range, near + 1f);
        projection = Matrix.CreatePerspectiveFieldOfView(fov, 1f, near, far);
        return true;
    }

    public static bool TrySpot(
        Vector3 position,
        Vector3 travel,
        float range,
        float outerConeDegrees,
        out Matrix view,
        out Matrix projection)
    {
        view = Matrix.Identity;
        projection = Matrix.Identity;
        if (!IsFinite(travel) || travel.LengthSquared() < 1e-8f)
        {
            return false;
        }

        travel.Normalize();
        Vector3 up = MathF.Abs(Vector3.Dot(travel, Vector3.Up)) > 0.94f ? Vector3.Backward : Vector3.Up;
        view = Matrix.CreateLookAt(position, position + travel, up);
        float fov = MathHelper.ToRadians(Math.Clamp(outerConeDegrees * 2f, 1f, 170f));
        float near = 0.2f;
        float far = MathF.Max(range, near + 1f);
        projection = Matrix.CreatePerspectiveFieldOfView(fov, 1f, near, far);
        return true;
    }

    public static float ClipDepth(Vector3 point, Matrix viewProjection)
    {
        Vector4 clip = Vector4.Transform(new Vector4(point, 1f), viewProjection);
        return clip.Z / clip.W;
    }

    private static Vector3 ToXna(Vector3Data value) => new(value.X, value.Y, value.Z);

    private static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
}

internal readonly struct ShadowCamera
{
    public ShadowCamera(
        Matrix view,
        Matrix projection,
        Vector3 color,
        Vector3 position,
        Vector3 travel,
        float type,
        float range,
        float inner,
        float outer)
    {
        View = view;
        Projection = projection;
        Color = color;
        Position = position;
        Travel = travel;
        Type = type;
        Range = range;
        Inner = inner;
        Outer = outer;
    }

    public Matrix View { get; }
    public Matrix Projection { get; }
    public Matrix ViewProjection => View * Projection;
    public Vector3 Color { get; }
    public Vector3 Position { get; }
    public Vector3 Travel { get; }
    public float Type { get; }
    public float Range { get; }
    public float Inner { get; }
    public float Outer { get; }
}
