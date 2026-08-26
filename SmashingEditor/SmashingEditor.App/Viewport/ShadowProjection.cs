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

    /// <summary>
    /// One cubemap face is 90°. A downward floor map uses that cap so a long slab cannot
    /// open to 170°. A map aimed at a closed caster may go to 120° so a lamp beside a cube
    /// still sees the whole occluder.
    /// </summary>
    public const float PointMapFovDegrees = 90f;

    public const float PointCasterFovDegrees = 120f;

    public static bool TrySceneBounds(
        IReadOnlyList<SceneObject> objects,
        Vector3 cameraPosition,
        Func<SceneObject, PreviewSlot>? preview,
        float pixelsPerUnit,
        out BoundingSphere bounds)
    {
        return TrySceneBounds(objects, cameraPosition, preview, pixelsPerUnit, out bounds, out _);
    }

    public static bool TrySceneBounds(
        IReadOnlyList<SceneObject> objects,
        Vector3 cameraPosition,
        Func<SceneObject, PreviewSlot>? preview,
        float pixelsPerUnit,
        out BoundingSphere bounds,
        out BoundingBox box) =>
        TrySceneBounds(objects, cameraPosition, preview, pixelsPerUnit, out bounds, out box, out _);

    public static bool TrySceneBounds(
        IReadOnlyList<SceneObject> objects,
        Vector3 cameraPosition,
        Func<SceneObject, PreviewSlot>? preview,
        float pixelsPerUnit,
        out BoundingSphere bounds,
        out BoundingBox box,
        out BoundingBox casters)
    {
        Vector3 min = new(float.PositiveInfinity);
        Vector3 max = new(float.NegativeInfinity);
        Vector3 casterMin = new(float.PositiveInfinity);
        Vector3 casterMax = new(float.NegativeInfinity);
        bool any = false;
        bool anyCaster = false;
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
            BoundingBox world = ObjectTransform.WorldBounds(obj, cameraPosition, scale, slot.LocalBounds, objects);
            min = Vector3.Min(min, world.Min);
            max = Vector3.Max(max, world.Max);
            any = true;
            if (!IsThinCaster(world))
            {
                casterMin = Vector3.Min(casterMin, world.Min);
                casterMax = Vector3.Max(casterMax, world.Max);
                anyCaster = true;
            }
        }

        if (!any)
        {
            bounds = default;
            box = default;
            casters = default;
            return false;
        }

        box = new BoundingBox(min, max);
        casters = anyCaster ? new BoundingBox(casterMin, casterMax) : default;
        bounds = BoundingSphere.CreateFromBoundingBox(box);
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
        IReadOnlyList<SceneObject>? objects = null,
        BoundingBox sceneBox = default,
        BoundingBox casters = default)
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

                if (!TryPoint(position, range, scene, sceneBox, casters, travel, out view, out projection))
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

                if (!TrySpot(position, travel, range, data.OuterConeDegrees, scene, sceneBox, out view, out projection))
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

    public static bool TryPoint(
        Vector3 position,
        float range,
        BoundingSphere scene,
        out Matrix view,
        out Matrix projection) =>
        TryPoint(position, range, scene, default, default, Vector3.Down, out view, out projection);

    public static bool TryPoint(
        Vector3 position,
        float range,
        BoundingSphere scene,
        BoundingBox sceneBox,
        Vector3 travel,
        out Matrix view,
        out Matrix projection) =>
        TryPoint(position, range, scene, sceneBox, default, travel, out view, out projection);

    public static bool TryPoint(
        Vector3 position,
        float range,
        BoundingSphere scene,
        BoundingBox sceneBox,
        BoundingBox casters,
        Vector3 travel,
        out Matrix view,
        out Matrix projection)
    {
        view = Matrix.Identity;
        projection = Matrix.Identity;
        BoundingBox focus = ClampToRange(sceneBox, position, range);
        BoundingBox casterFocus = ClampToRange(casters, position, range);
        Vector3 look = PickPointLook(position, travel, scene, focus, casterFocus);
        Vector3 up = MathF.Abs(Vector3.Dot(look, Vector3.Up)) > 0.94f ? Vector3.Backward : Vector3.Up;
        view = Matrix.CreateLookAt(position, position + look, up);
        BoundingBox fovBox = HasVolume(casterFocus) ? casterFocus : focus;
        float cap = HasVolume(casterFocus) ? PointCasterFovDegrees : PointMapFovDegrees;
        float fov = Math.Min(PerspectiveFov(position, look, scene, fovBox), MathHelper.ToRadians(cap));
        PerspectiveClipPlanes(position, look, range, scene, view, focus, out float near, out float far);
        projection = Matrix.CreatePerspectiveFieldOfView(fov, 1f, near, far);
        return true;
    }

    public static bool TrySpot(
        Vector3 position,
        Vector3 travel,
        float range,
        float outerConeDegrees,
        BoundingSphere scene,
        out Matrix view,
        out Matrix projection) =>
        TrySpot(position, travel, range, outerConeDegrees, scene, default, out view, out projection);

    public static bool TrySpot(
        Vector3 position,
        Vector3 travel,
        float range,
        float outerConeDegrees,
        BoundingSphere scene,
        BoundingBox sceneBox,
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
        PerspectiveClipPlanes(position, travel, range, scene, view, sceneBox, out float near, out float far);
        projection = Matrix.CreatePerspectiveFieldOfView(fov, 1f, near, far);
        return true;
    }

    /// <summary>
    /// Pull the clip range onto the scene so a distant spot/point does not flatten casters
    /// into a few NDC units (constant bias then punches a hole through the back face).
    /// Prefers the AABB in light view (a large floor's bounding sphere would keep near at 0.2).
    /// Near never goes below 0.2 when the light sits inside the bounds.
    /// </summary>
    public static void PerspectiveClipPlanes(
        Vector3 lightPosition,
        Vector3 look,
        float range,
        BoundingSphere scene,
        out float near,
        out float far) =>
        PerspectiveClipPlanes(lightPosition, look, range, scene, Matrix.Identity, default, out near, out far);

    public static void PerspectiveClipPlanes(
        Vector3 lightPosition,
        Vector3 look,
        float range,
        BoundingSphere scene,
        Matrix view,
        BoundingBox sceneBox,
        out float near,
        out float far)
    {
        if (HasVolume(sceneBox))
        {
            ClipFromViewBox(view, sceneBox, range, lightPosition, out near, out far);
            return;
        }

        if (look.LengthSquared() < 1e-8f)
        {
            look = Vector3.Forward;
        }
        else
        {
            look.Normalize();
        }

        float radius = MathF.Max(scene.Radius, 0.5f);
        float along = Vector3.Dot(scene.Center - lightPosition, look);
        const float slack = 0.5f;
        near = 0.2f;
        if (float.IsFinite(along))
        {
            near = MathF.Max(near, along - radius - slack);
        }

        far = MathF.Max(range, near + 1f);
        float sceneFar = along + radius + slack;
        if (float.IsFinite(sceneFar) && sceneFar > near + 1f)
        {
            far = MathF.Min(far, sceneFar);
        }

        if (!float.IsFinite(far) || far <= near)
        {
            far = near + 1f;
        }
    }

    public static void ClipFromViewBox(
        Matrix view,
        BoundingBox box,
        float range,
        Vector3 lightPosition,
        out float near,
        out float far)
    {
        near = 0.2f;
        far = MathF.Max(range, near + 1f);
        float closest = DistanceToAabb(lightPosition, box);
        if (closest > 0f)
        {
            near = MathF.Max(near, closest * 0.85f);
        }

        Vector3[] corners = box.GetCorners();
        float maxDist = 0f;
        for (int i = 0; i < corners.Length; i++)
        {
            Vector3 viewPos = Vector3.Transform(corners[i], view);
            if (viewPos.Z >= 0f || !float.IsFinite(viewPos.Z))
            {
                continue;
            }

            maxDist = MathF.Max(maxDist, -viewPos.Z);
        }

        far = MathF.Max(range, near + 1f);
        if (maxDist > near + 1f)
        {
            far = MathF.Min(far, maxDist + 0.5f);
        }

        if (!float.IsFinite(far) || far <= near)
        {
            far = near + 1f;
        }
    }

    /// <summary>
    /// Point lights are omnidirectional. The single map looks at <paramref name="casters"/>
    /// (closed cubes in range) so a lamp beside a cube stores a side silhouette and the umbra
    /// on the floor behind it. A long floor is a thin receiver — aiming at its AABB shears the
    /// umbra into a trapezoid, so with no closed casters the map looks down under the lamp.
    /// Gizmo rotation is ignored.
    /// </summary>
    public static Vector3 PickPointLook(
        Vector3 position,
        Vector3 travel,
        BoundingSphere scene,
        BoundingBox sceneBox,
        BoundingBox casters = default)
    {
        _ = travel;
        _ = scene;
        BoundingBox aim = HasVolume(casters) ? casters : default;
        if (HasVolume(aim))
        {
            Vector3 center = (aim.Min + aim.Max) * 0.5f;
            Vector3 toCaster = center - position;
            if (toCaster.LengthSquared() > 1e-6f)
            {
                toCaster.Normalize();
                return toCaster;
            }
        }

        if (!HasVolume(sceneBox))
        {
            return Vector3.Down;
        }

        float groundY = sceneBox.Min.Y;
        Vector3 target = new(position.X, groundY, position.Z);
        Vector3 to = target - position;
        if (to.LengthSquared() < 1e-6f || position.Y <= groundY + 0.05f)
        {
            return Vector3.Down;
        }

        to.Normalize();
        return to;
    }

    /// <summary>
    /// Clip the scene AABB to the lamp's range so a long floor does not force a huge FOV
    /// or flatten depth. Used by the point map; spots keep their cone FOV.
    /// </summary>
    public static BoundingBox ClampToRange(BoundingBox scene, Vector3 origin, float range)
    {
        if (!HasVolume(scene) || !float.IsFinite(range) || range <= 0f)
        {
            return scene;
        }

        Vector3 extent = new(range);
        Vector3 min = Vector3.Max(scene.Min, origin - extent);
        Vector3 max = Vector3.Min(scene.Max, origin + extent);
        if (min.X <= max.X && min.Y <= max.Y && min.Z <= max.Z)
        {
            return new BoundingBox(min, max);
        }

        Vector3 closest = Vector3.Clamp(origin, scene.Min, scene.Max);
        Vector3 pad = new(0.5f);
        return new BoundingBox(closest - pad, closest + pad);
    }

    private static float PerspectiveFov(
        Vector3 position,
        Vector3 look,
        BoundingSphere scene,
        BoundingBox sceneBox)
    {
        if (look.LengthSquared() < 1e-8f)
        {
            look = Vector3.Down;
        }
        else
        {
            look.Normalize();
        }

        float minCos = 1f;
        bool any = false;
        if (HasVolume(sceneBox))
        {
            Vector3[] corners = sceneBox.GetCorners();
            for (int i = 0; i < corners.Length; i++)
            {
                Vector3 to = corners[i] - position;
                float lenSq = to.LengthSquared();
                if (lenSq < 1e-8f)
                {
                    continue;
                }

                to *= 1f / MathF.Sqrt(lenSq);
                float facing = Vector3.Dot(to, look);
                if (facing <= 0f)
                {
                    continue;
                }

                minCos = MathF.Min(minCos, facing);
                any = true;
            }
        }

        if (!any)
        {
            float dist = Vector3.Distance(position, scene.Center);
            return Math.Clamp(
                2f * MathF.Atan((scene.Radius + 0.5f) / MathF.Max(dist, 0.1f)),
                MathHelper.ToRadians(1f),
                MathHelper.ToRadians(170f));
        }

        float angle = MathF.Acos(Math.Clamp(minCos, -1f, 1f));
        return Math.Clamp(angle * 2.1f, MathHelper.ToRadians(1f), MathHelper.ToRadians(170f));
    }

    /// <summary>
    /// Thin slabs front-cull on the depth pass so the receiving face is not in its own map.
    /// Closed casters (cubes) write both faces: looking down, the nearer top is larger in
    /// perspective than the bottom, which otherwise leaves a lit ring around a cube sitting on a floor.
    /// </summary>
    public static bool IsThinCaster(BoundingBox box)
    {
        Vector3 size = box.Max - box.Min;
        float min = MathF.Min(size.X, MathF.Min(size.Y, size.Z));
        float max = MathF.Max(size.X, MathF.Max(size.Y, size.Z));
        return max > 1e-5f && min < max * 0.25f;
    }

    private static float DistanceToAabb(Vector3 point, BoundingBox box)
    {
        Vector3 clamped = Vector3.Clamp(point, box.Min, box.Max);
        return Vector3.Distance(point, clamped);
    }

    private static bool HasVolume(BoundingBox box) =>
        box.Max.X > box.Min.X || box.Max.Y > box.Min.Y || box.Max.Z > box.Min.Z;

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
