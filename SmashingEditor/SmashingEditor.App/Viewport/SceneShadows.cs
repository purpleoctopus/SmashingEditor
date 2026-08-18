using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace SmashingEditor.App;

/// <summary>
/// Shadow-map render targets and Lighting.fx parameter binding. Missing or failed effects leave
/// the viewport on <see cref="BasicEffect"/>.
/// </summary>
internal sealed class SceneShadows : IDisposable
{
    public const int MapSize = 2048;
    public const int MaxLights = SceneLighting.MaxSlots;

    private readonly RenderTarget2D[] _maps = new RenderTarget2D[MaxLights];
    private readonly Texture2D _white;
    private readonly RasterizerState _depthRaster;
    private bool _mapsOk = true;

    public SceneShadows(GraphicsDevice graphicsDevice, Effect? effect)
    {
        Effect = effect;
        _white = new Texture2D(graphicsDevice, 1, 1, false, SurfaceFormat.Single);
        _white.SetData([1f]);
        _depthRaster = new RasterizerState
        {
            CullMode = CullMode.None,
            DepthBias = 0,
            SlopeScaleDepthBias = 0f
        };

        if (effect is null)
        {
            return;
        }

        try
        {
            for (int i = 0; i < _maps.Length; i++)
            {
                _maps[i] = new RenderTarget2D(
                    graphicsDevice,
                    MapSize,
                    MapSize,
                    false,
                    SurfaceFormat.Single,
                    DepthFormat.Depth24,
                    0,
                    RenderTargetUsage.PreserveContents);
            }
        }
        catch (Exception)
        {
            _mapsOk = false;
        }
    }

    public Effect? Effect { get; }

    public bool Available => Effect is not null && _mapsOk;

    public RenderTarget2D Map(int index) => _maps[index];

    public Texture2D White => _white;

    public RasterizerState DepthRaster => _depthRaster;

    public void BindLights(Effect effect, ReadOnlySpan<ShadowCamera> cameras, int count)
    {
        effect.Parameters["LightCount"]?.SetValue((float)count);
        effect.Parameters["ShadowBias"]?.SetValue(0.005f);
        effect.Parameters["ShadowSlopeBias"]?.SetValue(0.035f);
        effect.Parameters["ShadowNormalBias"]?.SetValue(0.02f);
        effect.Parameters["ShadowTexelSize"]?.SetValue(1f / MapSize);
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
                effect.Parameters["LightViewProjection" + n]?.SetValue(camera.ViewProjection);
                effect.Parameters["ShadowMap" + n]?.SetValue(_maps[i]);
            }
            else
            {
                effect.Parameters["LightType" + n]?.SetValue(ShadowProjection.Unused);
                effect.Parameters["ShadowMap" + n]?.SetValue(_white);
            }
        }
    }

    public void Dispose()
    {
        for (int i = 0; i < _maps.Length; i++)
        {
            _maps[i]?.Dispose();
        }

        _white.Dispose();
        _depthRaster.Dispose();
    }
}
