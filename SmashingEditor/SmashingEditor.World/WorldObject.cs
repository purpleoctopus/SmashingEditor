using System.Numerics;

namespace SmashingEditor.World;

public sealed class WorldObject
{
    private bool _componentsReady;
    private WorldDirty _dirty;
    private bool _visible = true;
    private bool _rendererEnabled = true;
    private int _layer;

    public required string Id { get; init; }

    public List<Component> Components { get; init; } = [];

    public WorldObjectKind Kind { get; init; }
    public bool HasMesh { get; init; }
    public bool HasSprite { get; init; }
    public WorldMeshShape Shape { get; init; }
    public string Asset { get; init; } = string.Empty;
    public string Parent { get; init; } = string.Empty;
    public Vector3 Position { get; init; }
    public Vector3 Rotation { get; init; }
    public Vector3 Scale { get; init; } = Vector3.One;
    public int Layer
    {
        get => _layer;
        set => _layer = value;
    }

    public bool Visible
    {
        get => _visible;
        set
        {
            if (_visible == value)
            {
                return;
            }

            _visible = value;
            if (HasLight || Kind == WorldObjectKind.Light || Find<LightComponent>() is not null)
            {
                MarkDirty(WorldDirty.Light);
            }

            if (HasCamera || Kind == WorldObjectKind.Camera || Find<CameraComponent>() is not null)
            {
                MarkDirty(WorldDirty.Camera);
            }
        }
    }

    public bool RendererEnabled
    {
        get => _rendererEnabled;
        set => _rendererEnabled = value;
    }
    public bool Billboard { get; init; }
    public WorldTextureFilter Filter { get; init; }
    public string Effect { get; init; } = string.Empty;
    public WorldEffectMap[] Maps { get; init; } = [];
    public WorldEffectParam[] Params { get; init; } = [];
    public Vector3 Target { get; init; }
    public float FovDegrees { get; init; } = 45f;
    public bool Main { get; init; }
    public bool HasCamera { get; init; }
    public bool CameraEnabled { get; init; } = true;
    public bool HasLight { get; init; }
    public bool LightEnabled { get; init; } = true;
    public WorldLightKind LightKind { get; init; }
    public Vector3 Color { get; init; } = Vector3.One;
    public float Intensity { get; init; } = 1f;
    public float Range { get; init; } = 10f;
    public float InnerConeDegrees { get; init; } = 20f;
    public float OuterConeDegrees { get; init; } = 30f;
    public WorldShadowType ShadowType { get; init; } = WorldShadowType.Soft;
    public Vector3 ShadowColor { get; init; }
    public float ShadowStrength { get; init; } = 1f;
    public int ShadowResolution { get; init; } = 4096;
    public float ShadowBias { get; init; } = 0.001f;
    public float ShadowNormalBias { get; init; } = 0.04f;
    public float ShadowNearPlane { get; init; } = 0.2f;
    public bool HasCollider { get; init; }
    public bool ColliderEnabled { get; init; } = true;
    public WorldColliderKind ColliderKind { get; init; }
    public Vector3 ColliderCenter { get; init; }
    public Vector3 ColliderSize { get; init; } = Vector3.One;
    public float ColliderRadius { get; init; } = ColliderComponent.DefaultRadius;
    public bool ColliderIsTrigger { get; init; }
    public bool HasCollider2D { get; init; }
    public bool Collider2DEnabled { get; init; } = true;
    public WorldCollider2DKind Collider2DKind { get; init; }
    public Vector3 Collider2DCenter { get; init; }
    public Vector3 Collider2DSize { get; init; } = Vector3.One;
    public float Collider2DRadius { get; init; } = Collider2DComponent.DefaultRadius;
    public bool Collider2DIsTrigger { get; init; }
    public string[] Tags { get; init; } = [];

    public TransformComponent Transform
    {
        get
        {
            EnsureComponents();
            return Find<TransformComponent>()!;
        }
    }

    public void EnsureComponents()
    {
        if (_componentsReady)
        {
            return;
        }

        _componentsReady = true;
        if (Find<TransformComponent>() is null)
        {
            Components.Add(
                new TransformComponent
                {
                    Position = Position,
                    Rotation = Rotation,
                    Scale = Scale,
                    Parent = Parent,
                });
        }

        if (Find<MeshComponent>() is null && (HasMesh || Kind == WorldObjectKind.Mesh))
        {
            Components.Add(
                new MeshComponent
                {
                    Enabled = true,
                    Shape = Shape,
                    Asset = Asset,
                    Effect = Effect,
                    Maps = Maps,
                    Params = Params,
                });
        }

        if (Find<SpriteComponent>() is null && (HasSprite || Kind == WorldObjectKind.Sprite))
        {
            Components.Add(
                new SpriteComponent
                {
                    Enabled = true,
                    Asset = Asset,
                    Billboard = Billboard,
                    Filter = Filter,
                    Effect = Effect,
                    Maps = Maps,
                    Params = Params,
                });
        }

        if (Find<LightComponent>() is null && (HasLight || Kind == WorldObjectKind.Light))
        {
            Components.Add(
                new LightComponent
                {
                    Enabled = LightEnabled,
                    Kind = LightKind,
                    Color = Color,
                    Intensity = Intensity,
                    Range = Range,
                    InnerConeDegrees = InnerConeDegrees,
                    OuterConeDegrees = OuterConeDegrees,
                    ShadowType = ShadowType,
                    ShadowColor = ShadowColor,
                    ShadowStrength = ShadowStrength,
                    ShadowResolution = ShadowResolution,
                    ShadowBias = ShadowBias,
                    ShadowNormalBias = ShadowNormalBias,
                    ShadowNearPlane = ShadowNearPlane,
                });
        }

        if (Find<CameraComponent>() is null && (HasCamera || Kind == WorldObjectKind.Camera))
        {
            Components.Add(
                new CameraComponent
                {
                    Enabled = CameraEnabled,
                    FovDegrees = FovDegrees,
                    Main = Main,
                });
        }

        if (Find<ColliderComponent>() is null && HasCollider)
        {
            Components.Add(
                new ColliderComponent
                {
                    Enabled = ColliderEnabled,
                    Kind = ColliderKind,
                    Center = ColliderCenter,
                    Size = ColliderSize,
                    Radius = ColliderRadius,
                    IsTrigger = ColliderIsTrigger,
                });
        }

        if (Find<Collider2DComponent>() is null && HasCollider2D)
        {
            Components.Add(
                new Collider2DComponent
                {
                    Enabled = Collider2DEnabled,
                    Kind = Collider2DKind,
                    Center = Collider2DCenter,
                    Size = Collider2DSize,
                    Radius = Collider2DRadius,
                    IsTrigger = Collider2DIsTrigger,
                });
        }

        BindHosts();
    }

    private void BindHosts()
    {
        for (int i = 0; i < Components.Count; i++)
        {
            Components[i].Attach(this);
        }
    }

    public bool IsDirty(WorldDirty flags) => (_dirty & flags) != 0;

    public void ClearDirty() => _dirty = WorldDirty.None;

    public void MarkDirty(WorldDirty flags)
    {
        _dirty |= flags;
        if ((flags & WorldDirty.Transform) == 0)
        {
            return;
        }

        if (Find<LightComponent>() is not null)
        {
            _dirty |= WorldDirty.Light;
        }

        if (Find<CameraComponent>() is not null)
        {
            _dirty |= WorldDirty.Camera;
        }
    }

    public T? GetComponent<T>() where T : Component
    {
        EnsureComponents();
        return Find<T>();
    }

    public List<T> GetComponents<T>() where T : Component
    {
        EnsureComponents();
        List<T> matches = [];
        for (int i = 0; i < Components.Count; i++)
        {
            if (Components[i] is T match)
            {
                matches.Add(match);
            }
        }

        return matches;
    }

    private T? Find<T>() where T : class
    {
        for (int i = 0; i < Components.Count; i++)
        {
            if (Components[i] is T match)
            {
                return match;
            }
        }

        return null;
    }

    public string MeshAsset => GetComponent<MeshComponent>()?.Asset ?? Asset;

    public WorldMeshShape MeshShape => GetComponent<MeshComponent>()?.Shape ?? Shape;

    public string SpriteAsset => GetComponent<SpriteComponent>()?.Asset ?? Asset;

    public WorldTextureFilter SpriteFilter => GetComponent<SpriteComponent>()?.Filter ?? Filter;

    public string RendererEffect =>
        GetComponent<MeshComponent>()?.Effect
        ?? GetComponent<SpriteComponent>()?.Effect
        ?? Effect;

    public WorldEffectMap[] RendererMaps =>
        GetComponent<MeshComponent>()?.Maps
        ?? GetComponent<SpriteComponent>()?.Maps
        ?? Maps;

    public WorldEffectParam[] RendererParams =>
        GetComponent<MeshComponent>()?.Params
        ?? GetComponent<SpriteComponent>()?.Params
        ?? Params;
}
