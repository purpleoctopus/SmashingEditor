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

    /// <summary>Live depth targets. Grows and shrinks with shadow casters, never past <see cref="MaxLights"/>.</summary>
    public int AllocatedCount => _allocated;

    public Texture2D White => _white;

    public RasterizerState DepthRaster => _depthRaster;

    public RasterizerState MeshDepthRaster => _meshDepthRaster;

    /// <summary>
    /// Point cubemap faces are <c>atlas / 4</c>. A 1024 atlas only gives 256² faces, and a
    /// long umbra then jumps by huge world steps when the lamp moves. Settings below
    /// Very High therefore bump the GPU atlas so Low matches High (4×) and High matches
    /// Very High. Directional/spot use this same RT.
    /// </summary>
    public static int PointAtlasSize(int mapSize)
    {
        int clamped = ClampResolution(mapSize);
        if (clamped >= Resolutions[^1])
        {
            return clamped;
        }

        if (clamped >= DefaultMapSize)
        {
            return Resolutions[^1];
        }

        return Math.Min(clamped * 4, Resolutions[^1]);
    }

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

    public Viewport CubeFaceViewport(int face)
    {
        ShadowProjection.CubeFaceRect(_mapSize, face, out int x, out int y, out int size);
        return new Viewport(x, y, size, size);
    }

    public RenderTarget2D Map(int index) => _maps[index]!;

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
        int needed = Math.Clamp(mapCount, 0, MaxLights);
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

    public void BindLights(Effect effect, ReadOnlySpan<ShadowCamera> cameras, int count, float strength = 1f)
    {
        effect.Parameters["LightCount"]?.SetValue((float)count);
        BindReceiverUniforms(effect, cameras, count, strength);
        effect.Parameters["AmbientColor"]?.SetValue(new Vector3(0.16f, 0.16f, 0.18f));
        for (int i = 0; i < MaxLights; i++)
        {
            string n = i.ToString();
            if (i < count)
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

    public void BindReceivers(Effect effect, ReadOnlySpan<ShadowCamera> cameras, int count, float strength)
    {
        if (effect.Parameters["ShadowMap0"] is null && effect.Parameters["LightViewProjection0"] is null)
        {
            return;
        }

        BindReceiverUniforms(effect, cameras, count, strength);
    }

    public void Dispose()
    {
        DisposeMaps();
        _white.Dispose();
        _depthRaster.Dispose();
        _meshDepthRaster.Dispose();
    }

    private void BindReceiverUniforms(Effect effect, ReadOnlySpan<ShadowCamera> cameras, int count, float strength)
    {
        // World-space push *away from the light* (see SampleShadow). 0.04 covers a cube
        // sitting ~0.02 above a slab; outward *normal* offset was peter-panning instead.
        effect.Parameters["ShadowBias"]?.SetValue(0.001f);
        effect.Parameters["ShadowSlopeBias"]?.SetValue(0.01f);
        effect.Parameters["ShadowNormalBias"]?.SetValue(0.04f);
        effect.Parameters["ShadowTexelSize"]?.SetValue(1f / Math.Max(_mapSize, 1));
        effect.Parameters["ShadowStrength"]?.SetValue(MathHelper.Clamp(strength, 0f, 1f));
        for (int i = 0; i < MaxLights; i++)
        {
            string n = i.ToString();
            if (i < count && _mapsOk && _maps[i] is RenderTarget2D map)
            {
                effect.Parameters["LightViewProjection" + n]?.SetValue(cameras[i].ViewProjection);
                effect.Parameters["ShadowMap" + n]?.SetValue(map);
            }
            else
            {
                effect.Parameters["LightViewProjection" + n]?.SetValue(Matrix.Identity);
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
