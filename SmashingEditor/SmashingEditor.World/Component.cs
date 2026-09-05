using System.Numerics;

namespace SmashingEditor.World;

public abstract class Component
{
    private bool _enabled = true;

    internal WorldObject? Host { get; set; }

    public bool Enabled
    {
        get => _enabled;
        set => Set(ref _enabled, value, EnabledDirty);
    }

    protected virtual WorldDirty EnabledDirty => WorldDirty.None;

    internal void Attach(WorldObject host) => Host = host;

    protected void Changed(WorldDirty flags) => Host?.MarkDirty(flags);

    protected void Set<T>(ref T field, T value, WorldDirty flags)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return;
        }

        field = value;
        Changed(flags);
    }
}

public sealed class TransformComponent : Component
{
    private Vector3 _position;
    private Vector3 _rotation;
    private Vector3 _scale = Vector3.One;
    private string _parent = string.Empty;

    public Vector3 Position
    {
        get => _position;
        set => Set(ref _position, value, WorldDirty.Transform);
    }

    public Vector3 Rotation
    {
        get => _rotation;
        set => Set(ref _rotation, value, WorldDirty.Transform);
    }

    public Vector3 Scale
    {
        get => _scale;
        set => Set(ref _scale, value, WorldDirty.Transform);
    }

    public string Parent
    {
        get => _parent;
        set => Set(ref _parent, value ?? string.Empty, WorldDirty.Transform);
    }
}

public sealed class MeshComponent : Component
{
    private WorldMeshShape _shape;
    private string _asset = string.Empty;
    private string _effect = string.Empty;
    private WorldEffectMap[] _maps = [];
    private WorldEffectParam[] _params = [];

    public WorldMeshShape Shape
    {
        get => _shape;
        set => Set(ref _shape, value, WorldDirty.None);
    }

    public string Asset
    {
        get => _asset;
        set => Set(ref _asset, value ?? string.Empty, WorldDirty.None);
    }

    public string Effect
    {
        get => _effect;
        set => Set(ref _effect, value ?? string.Empty, WorldDirty.None);
    }

    public WorldEffectMap[] Maps
    {
        get => _maps;
        set => Set(ref _maps, value ?? [], WorldDirty.None);
    }

    public WorldEffectParam[] Params
    {
        get => _params;
        set => Set(ref _params, value ?? [], WorldDirty.None);
    }
}

public sealed class SpriteComponent : Component
{
    private string _asset = string.Empty;
    private bool _billboard;
    private WorldTextureFilter _filter;
    private string _effect = string.Empty;
    private WorldEffectMap[] _maps = [];
    private WorldEffectParam[] _params = [];

    public string Asset
    {
        get => _asset;
        set => Set(ref _asset, value ?? string.Empty, WorldDirty.None);
    }

    public bool Billboard
    {
        get => _billboard;
        set => Set(ref _billboard, value, WorldDirty.None);
    }

    public WorldTextureFilter Filter
    {
        get => _filter;
        set => Set(ref _filter, value, WorldDirty.None);
    }

    public string Effect
    {
        get => _effect;
        set => Set(ref _effect, value ?? string.Empty, WorldDirty.None);
    }

    public WorldEffectMap[] Maps
    {
        get => _maps;
        set => Set(ref _maps, value ?? [], WorldDirty.None);
    }

    public WorldEffectParam[] Params
    {
        get => _params;
        set => Set(ref _params, value ?? [], WorldDirty.None);
    }
}

public sealed class LightComponent : Component
{
    private WorldLightKind _kind;
    private Vector3 _color = Vector3.One;
    private float _intensity = 1f;
    private float _range = 10f;
    private float _innerCone = 20f;
    private float _outerCone = 30f;
    private WorldShadowType _shadowType = WorldShadowType.Soft;
    private Vector3 _shadowColor;
    private float _shadowStrength = 1f;
    private int _shadowResolution = 4096;
    private float _shadowBias = 0.001f;
    private float _shadowNormalBias = 0.04f;
    private float _shadowNearPlane = 0.2f;

    protected override WorldDirty EnabledDirty => WorldDirty.Light;

    public WorldLightKind Kind
    {
        get => _kind;
        set => Set(ref _kind, value, WorldDirty.Light);
    }

    public Vector3 Color
    {
        get => _color;
        set => Set(ref _color, value, WorldDirty.Light);
    }

    public float Intensity
    {
        get => _intensity;
        set => Set(ref _intensity, value, WorldDirty.Light);
    }

    public float Range
    {
        get => _range;
        set => Set(ref _range, value, WorldDirty.Light);
    }

    public float InnerConeDegrees
    {
        get => _innerCone;
        set => Set(ref _innerCone, value, WorldDirty.Light);
    }

    public float OuterConeDegrees
    {
        get => _outerCone;
        set => Set(ref _outerCone, value, WorldDirty.Light);
    }

    public WorldShadowType ShadowType
    {
        get => _shadowType;
        set => Set(ref _shadowType, value, WorldDirty.Light);
    }

    public Vector3 ShadowColor
    {
        get => _shadowColor;
        set => Set(ref _shadowColor, value, WorldDirty.Light);
    }

    public float ShadowStrength
    {
        get => _shadowStrength;
        set => Set(ref _shadowStrength, value, WorldDirty.Light);
    }

    public int ShadowResolution
    {
        get => _shadowResolution;
        set => Set(ref _shadowResolution, value, WorldDirty.Light);
    }

    public float ShadowBias
    {
        get => _shadowBias;
        set => Set(ref _shadowBias, value, WorldDirty.Light);
    }

    public float ShadowNormalBias
    {
        get => _shadowNormalBias;
        set => Set(ref _shadowNormalBias, value, WorldDirty.Light);
    }

    public float ShadowNearPlane
    {
        get => _shadowNearPlane;
        set => Set(ref _shadowNearPlane, value, WorldDirty.Light);
    }
}

public sealed class CameraComponent : Component
{
    private float _fov = 45f;
    private bool _main;

    protected override WorldDirty EnabledDirty => WorldDirty.Camera;

    public float FovDegrees
    {
        get => _fov;
        set => Set(ref _fov, value, WorldDirty.Camera);
    }

    public bool Main
    {
        get => _main;
        set => Set(ref _main, value, WorldDirty.Camera);
    }
}
