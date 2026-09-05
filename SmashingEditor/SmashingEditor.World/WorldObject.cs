using System.Numerics;

namespace SmashingEditor.World;

public sealed class WorldObject
{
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
    public int Layer { get; init; }
    public bool Visible { get; init; } = true;
    public bool RendererEnabled { get; init; } = true;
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
    public string[] Tags { get; init; } = [];

    public T? GetComponent<T>() where T : Component
    {
        for (int i = 0; i < Components.Count; i++)
        {
            if (Components[i] is T match)
            {
                return match;
            }
        }

        return LegacyComponent<T>();
    }

    public List<T> GetComponents<T>() where T : Component
    {
        List<T> matches = [];
        for (int i = 0; i < Components.Count; i++)
        {
            if (Components[i] is T match)
            {
                matches.Add(match);
            }
        }

        if (matches.Count > 0)
        {
            return matches;
        }

        T? legacy = LegacyComponent<T>();
        if (legacy is not null)
        {
            matches.Add(legacy);
        }

        return matches;
    }

    private T? LegacyComponent<T>() where T : Component
    {
        if (typeof(T) == typeof(MeshComponent) && (HasMesh || Kind == WorldObjectKind.Mesh))
        {
            return (T)(object)new MeshComponent
            {
                Enabled = true,
                Shape = Shape,
                Asset = Asset,
                Effect = Effect,
                Maps = Maps,
                Params = Params,
            };
        }

        if (typeof(T) == typeof(SpriteComponent) && (HasSprite || Kind == WorldObjectKind.Sprite))
        {
            return (T)(object)new SpriteComponent
            {
                Enabled = true,
                Asset = Asset,
                Billboard = Billboard,
                Filter = Filter,
                Effect = Effect,
                Maps = Maps,
                Params = Params,
            };
        }

        if (typeof(T) == typeof(LightComponent) && (HasLight || Kind == WorldObjectKind.Light))
        {
            return (T)(object)new LightComponent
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
            };
        }

        if (typeof(T) == typeof(CameraComponent) && (HasCamera || Kind == WorldObjectKind.Camera))
        {
            return (T)(object)new CameraComponent
            {
                Enabled = CameraEnabled,
                FovDegrees = FovDegrees,
                Main = Main,
            };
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
