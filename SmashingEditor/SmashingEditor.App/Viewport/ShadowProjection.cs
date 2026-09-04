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
    /// Point lights store six faces in one square map (4×2 atlas, two cells unused).
    /// Face size is <c>atlas / 4</c> for a single point lamp (4×2 pack). The GPU
    /// atlas is the Settings resolution (see <c>SceneShadows.PointAtlasSize</c>).
    /// Gizmo rotation is ignored.
    /// Face pick is still the 90° largest-axis octant. Render/sample FOV is 90° plus a
    /// small Unity-style guard so a caster on the 45° join is not on the clip plane.
    /// Do not use 120° or union adjacent silhouettes.
    /// </summary>
    public const int CubeFaceCount = 6;

    public const int CubeAtlasColumns = 4;

    public const float PointFaceFovDegrees = 94f;

    /// <summary>tan(47°). Matches <see cref="PointFaceFovDegrees"/> in HLSL UV.</summary>
    public const float PointFaceTanHalf = 1.0723687f;

    public const float PointFaceNear = 0.2f;

    public const int PointFacePosX = 0;

    public const int PointFaceNegX = 1;

    public const int PointFacePosY = 2;

    public const int PointFaceNegY = 3;

    public const int PointFacePosZ = 4;

    public const int PointFaceNegZ = 5;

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

    public static bool TryDirectional(
        Vector3 travel,
        BoundingSphere scene,
        out Matrix view,
        out Matrix projection,
        float nearPlane = 0.5f)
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
        float near = MathF.Max(nearPlane, 0.05f);
        projection = Matrix.CreateOrthographic(size, size, near, (radius * 4f) + 4f);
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
        _ = casters;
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
        float near = Math.Clamp(
            float.IsFinite(data.ShadowNearPlane) ? data.ShadowNearPlane : LightData.DefaultShadowNearPlane,
            0.05f,
            50f);
        switch (data.Kind)
        {
            case SceneLightKind.Directional:
                if (!TryDirectional(travel, scene, out view, out projection, near))
                {
                    return false;
                }

                type = Dir;
                range = 0f;
                break;
            case SceneLightKind.Point:
                if (!TryPointFace(position, range, PointFaceNegY, out view, out projection, near))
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

                if (!TrySpot(position, travel, range, data.OuterConeDegrees, scene, sceneBox, out view, out projection, near))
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
        camera = new ShadowCamera(
            view,
            projection,
            color,
            position,
            travel,
            type,
            range,
            inner,
            outer,
            ShadowSample.FromLight(data));
        return true;
    }

    public static int CubeFaceSize(int mapSize) => Math.Max(mapSize / CubeAtlasColumns, 1);

    public static void CubeFaceRect(int mapSize, int face, out int x, out int y, out int size)
    {
        int index = Math.Clamp(face, 0, CubeFaceCount - 1);
        size = CubeFaceSize(mapSize);
        x = (index % CubeAtlasColumns) * size;
        y = (index / CubeAtlasColumns) * size;
    }

    public static void PointFaceLook(int face, out Vector3 look, out Vector3 up)
    {
        look = Math.Clamp(face, 0, CubeFaceCount - 1) switch
        {
            PointFaceNegX => Vector3.Left,
            PointFacePosY => Vector3.Up,
            PointFaceNegY => Vector3.Down,
            PointFacePosZ => Vector3.Backward,
            PointFaceNegZ => Vector3.Forward,
            _ => Vector3.Right
        };
        up = MathF.Abs(Vector3.Dot(look, Vector3.Up)) > 0.94f ? Vector3.Backward : Vector3.Up;
    }

    public static int PointFaceFromDirection(Vector3 fromLight)
    {
        Vector3 a = new(MathF.Abs(fromLight.X), MathF.Abs(fromLight.Y), MathF.Abs(fromLight.Z));
        if (a.X >= a.Y && a.X >= a.Z)
        {
            return fromLight.X >= 0f ? PointFacePosX : PointFaceNegX;
        }

        if (a.Y >= a.Z)
        {
            return fromLight.Y >= 0f ? PointFacePosY : PointFaceNegY;
        }

        return fromLight.Z >= 0f ? PointFacePosZ : PointFaceNegZ;
    }

    /// <summary>
    /// One cubemap face from the lamp origin (FOV <see cref="PointFaceFovDegrees"/>).
    /// Far plane is range; near is <see cref="PointFaceNear"/>. Scene AABB and
    /// gizmo rotation are ignored.
    /// </summary>
    public static bool TryPointFace(
        Vector3 position,
        float range,
        int face,
        out Matrix view,
        out Matrix projection,
        float nearPlane = PointFaceNear)
    {
        view = Matrix.Identity;
        projection = Matrix.Identity;
        if (!IsFinite(position) || !float.IsFinite(range) || range <= 0f)
        {
            return false;
        }

        PointFaceLook(face, out Vector3 look, out Vector3 up);
        view = Matrix.CreateLookAt(position, position + look, up);
        float near = MathF.Max(nearPlane, 0.05f);
        float far = MathF.Max(range, near + 1f);
        projection = Matrix.CreatePerspectiveFieldOfView(
            MathHelper.ToRadians(PointFaceFovDegrees),
            1f,
            near,
            far);
        return true;
    }

    /// <summary>
    /// Atlas-local UV and clip depth for a point on a cubemap face, matching
    /// <see cref="TryPointFace"/> without a 4×4 (DesktopGL pixel shaders cannot
    /// reconstruct <c>CreateLookAt</c> — in-shader <c>float4x4</c> disagrees with
    /// uploaded uniforms, which MonoGame transposes).
    /// </summary>
    public static bool TryPointFaceUvDepth(
        Vector3 fromLight,
        int face,
        float range,
        out Vector2 local,
        out float depth)
    {
        local = Vector2.Zero;
        depth = 0f;
        float dist;
        float viewX;
        float viewY;
        switch (Math.Clamp(face, 0, CubeFaceCount - 1))
        {
            case PointFaceNegX:
                dist = -fromLight.X;
                viewX = -fromLight.Z;
                viewY = fromLight.Y;
                break;
            case PointFacePosY:
                dist = fromLight.Y;
                viewX = fromLight.X;
                viewY = fromLight.Z;
                break;
            case PointFaceNegY:
                dist = -fromLight.Y;
                viewX = -fromLight.X;
                viewY = fromLight.Z;
                break;
            case PointFacePosZ:
                dist = fromLight.Z;
                viewX = -fromLight.X;
                viewY = fromLight.Y;
                break;
            case PointFaceNegZ:
                dist = -fromLight.Z;
                viewX = fromLight.X;
                viewY = fromLight.Y;
                break;
            default:
                dist = fromLight.X;
                viewX = fromLight.Z;
                viewY = fromLight.Y;
                break;
        }

        if (dist <= PointFaceNear)
        {
            return false;
        }

        float near = PointFaceNear;
        float far = MathF.Max(range, near + 1f);
        local = new Vector2(
            viewX / dist / PointFaceTanHalf * 0.5f + 0.5f,
            1f - (viewY / dist / PointFaceTanHalf * 0.5f + 0.5f));
        depth = far * (dist - near) / (dist * (far - near));
        return local.X is >= 0f and <= 1f && local.Y is >= 0f and <= 1f && depth <= 1f;
    }

    /// <summary>
    /// Look-axis distance encoded by a face's stored clip <c>z/w</c> (near 0.2, far = range).
    /// </summary>
    public static float LinearFromClipDepth(float clipDepth, float range)
    {
        float n = PointFaceNear;
        float f = MathF.Max(range, n + 1f);
        return n * f / MathF.Max(f - clipDepth * (f - n), n);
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
        out Matrix projection,
        float nearPlane = PointFaceNear)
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
        PerspectiveClipPlanes(position, travel, range, scene, view, sceneBox, out float near, out float far, nearPlane);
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
        out float far,
        float minNear = PointFaceNear)
    {
        float floor = MathF.Max(minNear, 0.05f);
        if (HasVolume(sceneBox))
        {
            ClipFromViewBox(view, sceneBox, range, lightPosition, out near, out far, floor);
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
        near = floor;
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
        out float far,
        float minNear = PointFaceNear)
    {
        near = MathF.Max(minNear, 0.05f);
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

internal readonly struct ShadowSample
{
    public static ShadowSample Default { get; } = FromLight(new LightData());

    public ShadowSample(
        float strength,
        float bias,
        float normalBias,
        bool soft,
        Vector3 tint,
        float near,
        int resolution)
    {
        Strength = strength;
        Bias = bias;
        NormalBias = normalBias;
        Soft = soft;
        Tint = tint;
        Near = near;
        Resolution = resolution;
    }

    public static ShadowSample FromLight(LightData data)
    {
        float strength = float.IsFinite(data.ShadowStrength)
            ? Math.Clamp(data.ShadowStrength, 0f, 1f)
            : LightData.DefaultShadowStrength;
        float bias = float.IsFinite(data.ShadowBias) ? Math.Max(data.ShadowBias, 0f) : LightData.DefaultShadowBias;
        float normal = float.IsFinite(data.ShadowNormalBias)
            ? Math.Max(data.ShadowNormalBias, 0f)
            : LightData.DefaultShadowNormalBias;
        float near = float.IsFinite(data.ShadowNearPlane)
            ? Math.Clamp(data.ShadowNearPlane, 0.05f, 50f)
            : LightData.DefaultShadowNearPlane;
        int resolution = data.ShadowResolution > 0 ? data.ShadowResolution : LightData.DefaultShadowResolution;
        Vector3 tint = new(data.ShadowColor.X, data.ShadowColor.Y, data.ShadowColor.Z);
        if (!float.IsFinite(tint.X) || !float.IsFinite(tint.Y) || !float.IsFinite(tint.Z))
        {
            tint = Vector3.Zero;
        }

        tint = Vector3.Clamp(tint, Vector3.Zero, Vector3.One);
        return new ShadowSample(strength, bias, normal, data.SoftShadows, tint, near, resolution);
    }

    public float Strength { get; }

    public float Bias { get; }

    public float NormalBias { get; }

    public bool Soft { get; }

    public Vector3 Tint { get; }

    public float Near { get; }

    public int Resolution { get; }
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
        float outer,
        ShadowSample? sample = null)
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
        Sample = sample ?? ShadowSample.Default;
    }

    public bool IsPoint => Type > 0.5f && Type < 1.5f;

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
    public ShadowSample Sample { get; }
}
