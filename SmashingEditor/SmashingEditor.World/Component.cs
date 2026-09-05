using System.Numerics;

namespace SmashingEditor.World;

public abstract class Component
{
    public bool Enabled { get; init; } = true;
}

public sealed class MeshComponent : Component
{
    public WorldMeshShape Shape { get; init; }
    public string Asset { get; init; } = string.Empty;
    public string Effect { get; init; } = string.Empty;
    public WorldEffectMap[] Maps { get; init; } = [];
    public WorldEffectParam[] Params { get; init; } = [];
}

public sealed class SpriteComponent : Component
{
    public string Asset { get; init; } = string.Empty;
    public bool Billboard { get; init; }
    public WorldTextureFilter Filter { get; init; }
    public string Effect { get; init; } = string.Empty;
    public WorldEffectMap[] Maps { get; init; } = [];
    public WorldEffectParam[] Params { get; init; } = [];
}

public sealed class LightComponent : Component
{
    public WorldLightKind Kind { get; init; }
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
}

public sealed class CameraComponent : Component
{
    public float FovDegrees { get; init; } = 45f;
    public bool Main { get; init; }
}
