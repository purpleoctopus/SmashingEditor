using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using SmashingEditor.Core.Scenes;

namespace SmashingEditor.App;

/// <summary>
/// Shadow-map render targets and Lighting.fx parameter binding. Missing or failed effects leave
/// the viewport on <see cref="BasicEffect"/>.
/// </summary>
internal sealed class SceneShadows : IDisposable
{
    public const int DefaultMapSize = 4096;

    public const int MaxLights = SceneLighting.MaxSlots;

    public static readonly int[] Resolutions = [1024, 2048, 4096, 8192];

    private readonly GraphicsDevice _device;
    private readonly RenderTarget2D?[] _maps = new RenderTarget2D[MaxLights];
    private readonly Texture2D _white;
    private readonly RasterizerState _depthRaster;
    private readonly RasterizerState _meshDepthRaster;
    private bool _mapsOk;
    private int _requestedSize = DefaultMapSize;
    private int _mapSize = DefaultMapSize;
    private int _allocated;

    public SceneShadows(GraphicsDevice graphicsDevice, Effect? effect)
    {
        _device = graphicsDevice;
        Effect = effect;
        _white = new Texture2D(graphicsDevice, 1, 1, false, SurfaceFormat.Single);
        _white.SetData([1f]);
        _depthRaster = DepthState(CullMode.None);
        _meshDepthRaster = DepthState(CullMode.CullCounterClockwiseFace);
        _mapsOk = effect is not null;
        _mapSize = PointAtlasSize(DefaultMapSize);
    }

    public Effect? Effect { get; }

    public bool Available => Effect is not null && _mapsOk;

    public int MapSize => _mapSize;

    /// <summary>Live atlas targets. 0 or 1; never past one shared map.</summary>
    public int AllocatedCount => _allocated;

    public Texture2D White => _white;

    public RasterizerState DepthRaster => _depthRaster;

    public RasterizerState MeshDepthRaster => _meshDepthRaster;

    /// <summary>
    /// GPU atlas edge equals the Settings value. Each step doubles
    /// (1024 → 2048 → 4096 → 8192) so Medium/High/Very High are not the same
    /// 8192 map. Point faces are a 4×2 pack inside that atlas (face ≈ atlas/4
    /// for one lamp). Low's 256² faces stair-step more on long umbrae — that is
    /// the quality trade.
    /// </summary>
    public static int PointAtlasSize(int mapSize) => ClampResolution(mapSize);

    public static float ClosedCasterInset(int mapSize) => 16f / Math.Max(mapSize, 1);

    public float ClosedCasterInset() => ClosedCasterInset(_mapSize);

    public RasterizerState CasterRaster(SceneObjectKind kind, BoundingBox worldBounds)
    {
        if (kind == SceneObjectKind.Sprite || !ShadowProjection.IsThinCaster(worldBounds))
        {
            return _depthRaster;
        }

        return _meshDepthRaster;
    }

    public Viewport FaceViewport(Rectangle pointBlock, int face) =>
        ShadowAtlas.FaceViewport(pointBlock, face);

    public Viewport TileViewport(Rectangle tile) => ShadowAtlas.TileViewport(tile);

    public RenderTarget2D Map => _maps[0]!;

    public static int ClampResolution(int size)
    {
        int best = DefaultMapSize;
        int distance = int.MaxValue;
        for (int i = 0; i < Resolutions.Length; i++)
        {
            int option = Resolutions[i];
            int delta = Math.Abs(option - size);
            if (delta < distance)
            {
                distance = delta;
                best = option;
            }
        }

        return best;
    }

    public void EnsureSize(int size, int mapCount)
    {
        int clamped = ClampResolution(size);
        int gpu = PointAtlasSize(clamped);
        int needed = mapCount > 0 ? 1 : 0;
        if (Effect is null)
        {
            DisposeMaps();
            _mapsOk = false;
            return;
        }

        if (_mapsOk && clamped == _requestedSize && gpu == _mapSize && _allocated == needed)
        {
            return;
        }

        if (_mapsOk && clamped == _requestedSize && gpu == _mapSize)
        {
            try
            {
                ResizeAllocation(needed);
                return;
            }
            catch (Exception)
            {
                DisposeMaps();
                _mapsOk = false;
                return;
            }
        }

        AllocateMaps(clamped, needed);
    }

    public void BindLights(
        Effect effect,
        ReadOnlySpan<ShadowCamera> cameras,
        ReadOnlySpan<Vector4> rects,
        int count,
        float strength = 1f)
    {
        int slots = Math.Min(count, MaxLights);
        effect.Parameters["LightCount"]?.SetValue((float)slots);
        BindReceiverUniforms(effect, cameras, rects, slots, strength);
        effect.Parameters["AmbientColor"]?.SetValue(new Vector3(0.16f, 0.16f, 0.18f));
        for (int i = 0; i < MaxLights; i++)
        {
            string n = i.ToString();
            if (i < slots)
            {
                ShadowCamera camera = cameras[i];
                effect.Parameters["LightColor" + n]?.SetValue(camera.Color);
                effect.Parameters["LightPosition" + n]?.SetValue(camera.Position);
                effect.Parameters["LightDirection" + n]?.SetValue(camera.Travel);
                effect.Parameters["LightType" + n]?.SetValue(camera.Type);
                effect.Parameters["LightRange" + n]?.SetValue(camera.Range);
                effect.Parameters["LightInner" + n]?.SetValue(camera.Inner);
                effect.Parameters["LightOuter" + n]?.SetValue(camera.Outer);
            }
            else
            {
                effect.Parameters["LightType" + n]?.SetValue(ShadowProjection.Unused);
            }
        }
    }

    public void BindReceivers(
        Effect effect,
        ReadOnlySpan<ShadowCamera> cameras,
        ReadOnlySpan<Vector4> rects,
        int count,
        float strength)
    {
        if (effect.Parameters["ShadowMap0"] is null && effect.Parameters["LightViewProjection0"] is null)
        {
            return;
        }

        BindReceiverUniforms(effect, cameras, rects, Math.Min(count, MaxLights), strength);
    }

    public void Dispose()
    {
        DisposeMaps();
        _white.Dispose();
        _depthRaster.Dispose();
        _meshDepthRaster.Dispose();
    }

    private void BindReceiverUniforms(
        Effect effect,
        ReadOnlySpan<ShadowCamera> cameras,
        ReadOnlySpan<Vector4> rects,
        int count,
        float strength)
    {
        // World-space push *away from the light* (see SampleShadow). 0.04 covers a cube
        // sitting ~0.02 above a slab; outward *normal* offset was peter-panning instead.
        effect.Parameters["ShadowBias"]?.SetValue(0.001f);
        effect.Parameters["ShadowSlopeBias"]?.SetValue(0.01f);
        effect.Parameters["ShadowNormalBias"]?.SetValue(0.04f);
        effect.Parameters["ShadowTexelSize"]?.SetValue(1f / Math.Max(_mapSize, 1));
        effect.Parameters["ShadowStrength"]?.SetValue(MathHelper.Clamp(strength, 0f, 1f));
        Texture2D atlas = _mapsOk && _maps[0] is RenderTarget2D map ? map : _white;
        Vector4 full = new(0f, 0f, 1f, 1f);
        for (int i = 0; i < MaxLights; i++)
        {
            string n = i.ToString();
            if (i < count)
            {
                effect.Parameters["LightViewProjection" + n]?.SetValue(cameras[i].ViewProjection);
                effect.Parameters["ShadowRect" + n]?.SetValue(i < rects.Length ? rects[i] : full);
                effect.Parameters["ShadowMap" + n]?.SetValue(atlas);
            }
            else
            {
                effect.Parameters["LightViewProjection" + n]?.SetValue(Matrix.Identity);
                effect.Parameters["ShadowRect" + n]?.SetValue(full);
                effect.Parameters["ShadowMap" + n]?.SetValue(_white);
            }
        }
    }

    private static RasterizerState DepthState(CullMode cull) =>
        new()
        {
            CullMode = cull,
            DepthBias = 0,
            SlopeScaleDepthBias = 0f
        };

    private void AllocateMaps(int size, int count)
    {
        DisposeMaps();
        _requestedSize = ClampResolution(size);
        _mapSize = PointAtlasSize(_requestedSize);
        if (Effect is null)
        {
            _mapsOk = false;
            return;
        }

        try
        {
            ResizeAllocation(Math.Clamp(count, 0, MaxLights));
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
            _maps[i] = CreateMap();
        }

        _allocated = needed;
    }

    private RenderTarget2D CreateMap() =>
        new(
            _device,
            _mapSize,
            _mapSize,
            false,
            SurfaceFormat.Single,
            DepthFormat.Depth24,
            0,
            RenderTargetUsage.PreserveContents);

    private void DisposeMaps()
    {
        for (int i = 0; i < _maps.Length; i++)
        {
            _maps[i]?.Dispose();
            _maps[i] = null;
        }

        _allocated = 0;
    }
}
