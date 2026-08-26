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
    private bool _mapsOk = true;
    private int _mapSize = DefaultMapSize;

    public SceneShadows(GraphicsDevice graphicsDevice, Effect? effect)
    {
        _device = graphicsDevice;
        Effect = effect;
        _white = new Texture2D(graphicsDevice, 1, 1, false, SurfaceFormat.Single);
        _white.SetData([1f]);
        _depthRaster = DepthState(CullMode.None);
        _meshDepthRaster = DepthState(CullMode.CullCounterClockwiseFace);

        if (effect is not null)
        {
            AllocateMaps(DefaultMapSize);
        }
    }

    public Effect? Effect { get; }

    public bool Available => Effect is not null && _mapsOk;

    public int MapSize => _mapSize;

    public Texture2D White => _white;

    public RasterizerState DepthRaster => _depthRaster;

    public RasterizerState MeshDepthRaster => _meshDepthRaster;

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

    public void EnsureSize(int size)
    {
        int clamped = ClampResolution(size);
        if (!_mapsOk || clamped == _mapSize)
        {
            return;
        }

        AllocateMaps(clamped);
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

    private void AllocateMaps(int size)
    {
        DisposeMaps();
        _mapSize = size;
        if (Effect is null)
        {
            _mapsOk = false;
            return;
        }

        try
        {
            for (int i = 0; i < _maps.Length; i++)
            {
                _maps[i] = new RenderTarget2D(
                    _device,
                    size,
                    size,
                    false,
                    SurfaceFormat.Single,
                    DepthFormat.Depth24,
                    0,
                    RenderTargetUsage.PreserveContents);
            }

            _mapsOk = true;
        }
        catch (Exception)
        {
            DisposeMaps();
            _mapsOk = false;
        }
    }

    private void DisposeMaps()
    {
        for (int i = 0; i < _maps.Length; i++)
        {
            _maps[i]?.Dispose();
            _maps[i] = null;
        }
    }
}
