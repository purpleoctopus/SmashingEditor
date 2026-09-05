using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using SmashingEditor.World;

namespace SmashingEditor.World.Runtime;

/// <summary>
/// One shared depth atlas sampled by stock <c>effects/diffuse</c>. Same compare as the editor
/// preview (2×2 PCF, Y-flip, slope/normal bias). Point lights store six 90° faces in a 4×2
/// block inside that atlas. Missing <see cref="DepthEffectAsset"/> leaves custom effects fully
/// lit (<c>ShadowStrength = 0</c>).
/// </summary>
public sealed class WorldShadows : IDisposable
{
    public const string DepthEffectAsset = "effects/shadow_depth";

    public const int MapSize = 4096;

    public const int CubeFaceCount = 6;

    public const int CubeAtlasColumns = 4;

    public const float PointFaceNear = 0.2f;

    public const int MaxCasters = WorldLighting.MaxAtlasLights;

    public const int MaxShaderSlots = WorldLighting.MaxShaderShadowSlots;

    private readonly GraphicsDevice _device;
    private readonly RenderTarget2D?[] _maps = new RenderTarget2D[1];
    private readonly WorldShadowCamera[] _cameras = new WorldShadowCamera[MaxCasters];
    private readonly PackedLight[] _sources = new PackedLight[MaxCasters];
    private readonly bool[] _valid = new bool[MaxCasters];
    private readonly Rectangle[] _tiles = new Rectangle[MaxCasters];
    private readonly Vector4[] _uvs = new Vector4[MaxCasters];
    private readonly bool[] _isPoint = new bool[MaxCasters];
    private readonly int[] _requested = new int[MaxCasters];
    private readonly Texture2D _white;
    private readonly Texture2D _paramBuffer;
    private readonly Vector4[] _paramScratch = new Vector4[WorldLighting.ShadowParamTextureWidth];
    private readonly RasterizerState _depthRaster;
    private readonly RasterizerState _meshDepthRaster;
    private PackedLight[] _packedLights = [];
    private bool _mapsOk;
    private int _count;
    private int _allocated;
    private int _insetMapSize = MapSize;

    public WorldShadows(GraphicsDevice device, Effect? depth)
    {
        _device = device;
        Depth = depth;
        _white = new Texture2D(device, 1, 1, false, SurfaceFormat.Single);
        _white.SetData([1f]);
        _paramBuffer = new Texture2D(device, WorldLighting.ShadowParamTextureWidth, 1, false, SurfaceFormat.Vector4);
        _depthRaster = DepthState(CullMode.None);
        _meshDepthRaster = DepthState(CullMode.CullCounterClockwiseFace);
        _mapsOk = depth is not null;
    }

    public Effect? Depth { get; }

    public bool Available => Depth is not null && _mapsOk;

    public RasterizerState DepthRaster => _depthRaster;

    public RasterizerState MeshDepthRaster => _meshDepthRaster;

    public float ClosedCasterInset => 16f / Math.Max(_insetMapSize, 1);

    public PackedLight[] PackedLights => _packedLights;

    public RasterizerState CasterRaster(bool sprite, Matrix world, bool closedModel)
    {
        if (sprite || closedModel || !IsThinWorldCube(world))
        {
            return _depthRaster;
        }

        return _meshDepthRaster;
    }

    public float CasterInset(bool sprite, Matrix world, bool closedModel)
    {
        if (sprite)
        {
            return 0f;
        }

        if (closedModel || !IsThinWorldCube(world))
        {
            return ClosedCasterInset;
        }

        return 0f;
    }

    public int LightCount => _count;

    public void Dispose()
    {
        DisposeMaps();
        _white.Dispose();
        _paramBuffer.Dispose();
        _depthRaster.Dispose();
        _meshDepthRaster.Dispose();
    }

    public int BuildCameras(
        PackedLight[] lights,
        WorldSpawn[] spawns,
        IReadOnlyList<WorldObject> objects,
        WorldAssets assets,
        Vector3 cameraPosition)
    {
        Array.Clear(_valid);
        _count = 0;
        _packedLights = [];
        if (!TrySceneBounds(spawns, objects, assets, cameraPosition, out BoundingSphere scene, out BoundingBox sceneBox))
        {
            EnsureMaps(0);
            return 0;
        }

        PackedLight[] slots = lights.Length == 0
            ?
            [
                new PackedLight(
                    WorldLightKind.Directional,
                    Vector3.One,
                    Vector3.Zero,
                    WorldLighting.DefaultKeyDirection,
                    0f,
                    0f,
                    0f)
            ]
            : lights;

        int used = Math.Min(slots.Length, MaxCasters);
        int candidate = 0;
        for (int i = 0; i < used; i++)
        {
            if (slots[i].ShadowType == WorldShadowType.None)
            {
                continue;
            }

            if (!TryFromPacked(slots[i], scene, sceneBox, out WorldShadowCamera camera))
            {
                continue;
            }

            _cameras[candidate] = camera;
            _sources[candidate] = slots[i];
            _isPoint[candidate] = camera.IsPoint;
            _requested[candidate] = slots[i].ShadowResolution;
            _valid[candidate] = true;
            candidate++;
        }

        if (candidate == 0)
        {
            EnsureMaps(0);
            return 0;
        }

        int packed = WorldShadowAtlas.Pack(
            _isPoint.AsSpan(0, candidate),
            MapSize,
            _tiles,
            out _,
            _requested.AsSpan(0, candidate));
        for (int i = packed; i < candidate; i++)
        {
            _valid[i] = false;
        }

        _count = packed;
        _packedLights = new PackedLight[packed];
        for (int i = 0; i < packed; i++)
        {
            _uvs[i] = WorldShadowAtlas.ToUv(_tiles[i], MapSize);
            _packedLights[i] = _sources[i];
        }

        EnsureMaps(packed > 0 ? 1 : 0);
        if (!_mapsOk)
        {
            _count = 0;
            _packedLights = [];
            return 0;
        }

        return packed;
    }

    public void BeginAtlas()
    {
        _device.SetRenderTarget(_maps[0]);
        _device.Viewport = new Viewport(0, 0, MapSize, MapSize);
        _device.Clear(ClearOptions.Target | ClearOptions.DepthBuffer, Color.White, 1f, 0);
        _insetMapSize = MapSize;
    }

    public void BeginTile(int light)
    {
        _device.Viewport = WorldShadowAtlas.TileViewport(_tiles[light]);
        _insetMapSize = Math.Max(_tiles[light].Width, 1);
    }

    public void BeginFace(int light, int face)
    {
        Viewport viewport = WorldShadowAtlas.FaceViewport(_tiles[light], face);
        _device.Viewport = viewport;
        _insetMapSize = Math.Max(viewport.Width, 1);
    }

    public bool IsPoint(int light) => light >= 0 && light < _count && _cameras[light].IsPoint;

    public bool HasOrigin(int light) =>
        light >= 0 && light < _count && _cameras[light].Kind != WorldLightKind.Directional;

    public Vector3 LightOrigin(int light) => _cameras[light].Position;

    public bool TryPointFaceViewProjection(int light, int face, out Matrix viewProjection)
    {
        viewProjection = Matrix.Identity;
        if (!IsLit(light)
            || !TryPointFace(
                _cameras[light].Position,
                _cameras[light].Range,
                face,
                out Matrix view,
                out Matrix projection,
                _sources[light].ShadowNearPlane))
        {
            return false;
        }

        viewProjection = view * projection;
        return true;
    }

    public bool TryAtlas(PackedLight light, out Vector4 rect, out Matrix viewProjection) =>
        TryAtlas(light, out rect, out viewProjection, out _);

    public bool TryAtlas(PackedLight light, out Vector4 rect, out Matrix viewProjection, out int slot)
    {
        rect = new Vector4(0f, 0f, 1f, 1f);
        viewProjection = Matrix.Identity;
        slot = 0;
        for (int i = 0; i < _count; i++)
        {
            if (_valid[i] && _sources[i] == light)
            {
                rect = _uvs[i];
                viewProjection = _cameras[i].ViewProjection;
                slot = i;
                return true;
            }
        }

        return false;
    }

    public bool IsLit(int light) => light >= 0 && light < _count && _valid[light];

    public Matrix LightViewProjection(int light) => _cameras[light].ViewProjection;

    public void EndMaps(Viewport previous, RenderTargetBinding[] previousTargets)
    {
        if (previousTargets.Length == 0)
        {
            _device.SetRenderTarget(null);
        }
        else
        {
            _device.SetRenderTargets(previousTargets);
        }

        _device.Viewport = previous;
    }

    public void BindReceivers(Effect effect)
    {
        if (effect.Parameters["ShadowMap0"] is null && effect.Parameters["LightViewProjection0"] is null)
        {
            return;
        }

        bool live = Available && _count > 0;
        int slots = live ? Math.Min(_count, MaxShaderSlots) : 0;
        effect.Parameters["ShadowBias"]?.SetValue(0.001f);
        effect.Parameters["ShadowSlopeBias"]?.SetValue(0.01f);
        effect.Parameters["ShadowNormalBias"]?.SetValue(0.04f);
        effect.Parameters["ShadowTexelSize"]?.SetValue(1f / MapSize);
        effect.Parameters["ShadowStrength"]?.SetValue(live ? 1f : 0f);
        Texture2D atlas = live && _maps[0] is RenderTarget2D map ? map : _white;
        Vector4 full = new(0f, 0f, 1f, 1f);
        for (int i = 0; i < MaxShaderSlots; i++)
        {
            string n = i.ToString();
            if (i < slots)
            {
                effect.Parameters["LightViewProjection" + n]?.SetValue(_cameras[i].ViewProjection);
                effect.Parameters["ShadowRect" + n]?.SetValue(_uvs[i]);
                effect.Parameters["ShadowMap" + n]?.SetValue(atlas);
            }
            else
            {
                effect.Parameters["LightViewProjection" + n]?.SetValue(Matrix.Identity);
                effect.Parameters["ShadowRect" + n]?.SetValue(full);
                effect.Parameters["ShadowMap" + n]?.SetValue(_white);
            }
        }

        BindShadowParams(effect, live, slots);
    }

    private void BindShadowParams(Effect effect, bool live, int slots)
    {
        if (effect.Parameters["ShadowLightParams"] is null)
        {
            return;
        }

        Array.Clear(_paramScratch);
        int n = live ? Math.Min(_count, MaxCasters) : 0;
        for (int i = 0; i < n; i++)
        {
            PackedLight light = _sources[i];
            int o = i * WorldLighting.ShadowParamTexelsPerLight;
            _paramScratch[o] = new Vector4(
                light.ShadowBias,
                light.ShadowNormalBias,
                light.ShadowStrength,
                light.ShadowType == WorldShadowType.Soft && light.Kind != WorldLightKind.Point ? 1f : 0f);
            _paramScratch[o + 1] = new Vector4(light.ShadowColor, light.ShadowNearPlane);
        }

        _paramBuffer.SetData(_paramScratch);
        effect.Parameters["ShadowLightParams"].SetValue(_paramBuffer);
    }

    private static RasterizerState DepthState(CullMode cull) =>
        new()
        {
            CullMode = cull,
            DepthBias = 0,
            SlopeScaleDepthBias = 0f
        };

    private void EnsureMaps(int count)
    {
        int needed = count > 0 ? 1 : 0;
        if (Depth is null)
        {
            DisposeMaps();
            _mapsOk = false;
            return;
        }

        if (_mapsOk && _allocated == needed)
        {
            return;
        }

        try
        {
            ResizeAllocation(needed);
            _mapsOk = true;
        }
        catch (Exception)
        {
            DisposeMaps();
            _mapsOk = false;
        }
    }

    private void ResizeAllocation(int needed)
    {
        for (int i = needed; i < _allocated; i++)
        {
            _maps[i]?.Dispose();
            _maps[i] = null;
        }

        for (int i = _allocated; i < needed; i++)
        {
            _maps[i] = new RenderTarget2D(
                _device,
                MapSize,
                MapSize,
                false,
                SurfaceFormat.Single,
                DepthFormat.Depth24,
                0,
                RenderTargetUsage.PreserveContents);
        }

        _allocated = needed;
    }

    private void DisposeMaps()
    {
        for (int i = 0; i < _maps.Length; i++)
        {
            _maps[i]?.Dispose();
            _maps[i] = null;
        }

        _allocated = 0;
    }

    private static bool TrySceneBounds(
        WorldSpawn[] spawns,
        IReadOnlyList<WorldObject> objects,
        WorldAssets assets,
        Vector3 cameraPosition,
        out BoundingSphere bounds,
        out BoundingBox box)
    {
        Vector3 min = new(float.PositiveInfinity);
        Vector3 max = new(float.NegativeInfinity);
        bool any = false;
        for (int i = 0; i < spawns.Length; i++)
        {
            WorldObject obj = spawns[i].Source;
            if (!obj.Visible || !obj.RendererEnabled || (!WorldMath.DrawsMesh(obj) && !WorldMath.DrawsSprite(obj)))
            {
                continue;
            }

            if (WorldMath.DrawsSprite(obj))
            {
                Texture2D? texture = string.IsNullOrWhiteSpace(obj.SpriteAsset) ? null : assets.Texture(obj.SpriteAsset);
                Point? pixels = texture is null ? null : new Point(texture.Width, texture.Height);
                Vector3 visual = WorldMath.SpriteVisualScale(obj, pixels);
                Matrix world = WorldMath.SpriteWorld(obj, objects, visual, cameraPosition);
                ExpandQuad(world, ref min, ref max);
                any = true;
                continue;
            }

            Model? model = string.IsNullOrWhiteSpace(obj.MeshAsset) ? null : assets.Model(obj.MeshAsset);
            if (model is not null)
            {
                Matrix[] bones = new Matrix[model.Bones.Count];
                model.CopyAbsoluteBoneTransformsTo(bones);
                foreach (ModelMesh mesh in model.Meshes)
                {
                    BoundingSphere sphere = mesh.BoundingSphere.Transform(bones[mesh.ParentBone.Index] * spawns[i].World);
                    ExpandSphere(sphere, ref min, ref max);
                    any = true;
                }

                continue;
            }

            ExpandBox(spawns[i].World, ref min, ref max);
            any = true;
        }

        if (!any)
        {
            bounds = default;
            box = default;
            return false;
        }

        box = new BoundingBox(min, max);
        bounds = BoundingSphere.CreateFromBoundingBox(box);
        bounds.Radius = MathF.Max(bounds.Radius, 1f);
        return true;
    }

    private static bool IsThinWorldCube(Matrix world)
    {
        Vector3 min = new(float.PositiveInfinity);
        Vector3 max = new(float.NegativeInfinity);
        ExpandBox(world, ref min, ref max);
        Vector3 size = max - min;
        float thin = MathF.Min(size.X, MathF.Min(size.Y, size.Z));
        float wide = MathF.Max(size.X, MathF.Max(size.Y, size.Z));
        return wide > 1e-5f && thin < wide * 0.25f;
    }

    private static void ExpandBox(Matrix world, ref Vector3 min, ref Vector3 max)
    {
        Expand(Vector3.Transform(new Vector3(-0.5f, -0.5f, -0.5f), world), ref min, ref max);
        Expand(Vector3.Transform(new Vector3(0.5f, -0.5f, -0.5f), world), ref min, ref max);
        Expand(Vector3.Transform(new Vector3(-0.5f, 0.5f, -0.5f), world), ref min, ref max);
        Expand(Vector3.Transform(new Vector3(0.5f, 0.5f, -0.5f), world), ref min, ref max);
        Expand(Vector3.Transform(new Vector3(-0.5f, -0.5f, 0.5f), world), ref min, ref max);
        Expand(Vector3.Transform(new Vector3(0.5f, -0.5f, 0.5f), world), ref min, ref max);
        Expand(Vector3.Transform(new Vector3(-0.5f, 0.5f, 0.5f), world), ref min, ref max);
        Expand(Vector3.Transform(new Vector3(0.5f, 0.5f, 0.5f), world), ref min, ref max);
    }

    private static void ExpandQuad(Matrix world, ref Vector3 min, ref Vector3 max)
    {
        Expand(Vector3.Transform(new Vector3(-0.5f, -0.5f, 0f), world), ref min, ref max);
        Expand(Vector3.Transform(new Vector3(0.5f, -0.5f, 0f), world), ref min, ref max);
        Expand(Vector3.Transform(new Vector3(0.5f, 0.5f, 0f), world), ref min, ref max);
        Expand(Vector3.Transform(new Vector3(-0.5f, 0.5f, 0f), world), ref min, ref max);
    }

    private static void ExpandSphere(BoundingSphere sphere, ref Vector3 min, ref Vector3 max)
    {
        Vector3 extent = new(sphere.Radius);
        Expand(sphere.Center - extent, ref min, ref max);
        Expand(sphere.Center + extent, ref min, ref max);
    }

    private static void Expand(Vector3 point, ref Vector3 min, ref Vector3 max)
    {
        min = Vector3.Min(min, point);
        max = Vector3.Max(max, point);
    }

    private static bool TryFromPacked(PackedLight light, BoundingSphere scene, BoundingBox sceneBox, out WorldShadowCamera camera)
    {
        camera = default;
        Matrix view;
        Matrix projection;
        switch (light.Kind)
        {
            case WorldLightKind.Directional:
                if (!TryDirectional(light.Direction, scene, out view, out projection, light.ShadowNearPlane))
                {
                    return false;
                }

                break;
            case WorldLightKind.Point:
                if (!float.IsFinite(light.Range) || light.Range <= 0f
                    || !TryPointFace(light.Position, light.Range, 3, out view, out projection, light.ShadowNearPlane))
                {
                    return false;
                }

                break;
            case WorldLightKind.Spot:
                if (!float.IsFinite(light.Range) || light.Range <= 0f
                    || !TrySpot(light.Position, light.Direction, light.Range, light.OuterConeDegrees, scene, sceneBox, out view, out projection, light.ShadowNearPlane))
                {
                    return false;
                }

                break;
            default:
                return false;
        }

        camera = new WorldShadowCamera(view, projection, light.Kind, light.Position, light.Range);
        return true;
    }

    private static bool TryDirectional(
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
        projection = Matrix.CreateOrthographic(size, size, MathF.Max(nearPlane, 0.05f), (radius * 4f) + 4f);
        return true;
    }

    private static bool TryPointFace(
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
            MathHelper.ToRadians(94f),
            1f,
            near,
            far);
        return true;
    }

    private static void PointFaceLook(int face, out Vector3 look, out Vector3 up)
    {
        look = Math.Clamp(face, 0, CubeFaceCount - 1) switch
        {
            1 => Vector3.Left,
            2 => Vector3.Up,
            3 => Vector3.Down,
            4 => Vector3.Backward,
            5 => Vector3.Forward,
            _ => Vector3.Right
        };
        up = MathF.Abs(Vector3.Dot(look, Vector3.Up)) > 0.94f ? Vector3.Backward : Vector3.Up;
    }

    private static bool TrySpot(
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
        if (!IsFinite(position) || !IsFinite(travel) || travel.LengthSquared() < 1e-8f)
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

    private static void PerspectiveClipPlanes(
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

    private static void ClipFromViewBox(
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

    private static float DistanceToAabb(Vector3 point, BoundingBox box)
    {
        Vector3 clamped = Vector3.Clamp(point, box.Min, box.Max);
        return Vector3.Distance(point, clamped);
    }

    private static bool HasVolume(BoundingBox box) =>
        box.Max.X > box.Min.X || box.Max.Y > box.Min.Y || box.Max.Z > box.Min.Z;

    private static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
}

public readonly struct WorldShadowCamera
{
    public WorldShadowCamera(Matrix view, Matrix projection, WorldLightKind kind, Vector3 position, float range)
    {
        View = view;
        Projection = projection;
        Kind = kind;
        Position = position;
        Range = range;
    }

    public Matrix View { get; }

    public Matrix Projection { get; }

    public WorldLightKind Kind { get; }

    public Vector3 Position { get; }

    public float Range { get; }

    public bool IsPoint => Kind == WorldLightKind.Point;

    public Matrix ViewProjection => View * Projection;
}
