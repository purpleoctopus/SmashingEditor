using System.Numerics;

namespace SmashingEditor.SampleWorld;

public enum WorldObjectKind { Mesh, Sprite, Camera, Light }

public enum WorldMeshShape { Cube, Sphere }

public enum WorldTextureFilter { Point, Linear }

public enum WorldLightKind { Directional, Point, Spot }

public enum WorldShadowType { None, Hard, Soft }

public sealed class WorldSettings
{
    public float GroundY { get; init; }
    public CameraSettings? Camera { get; init; }
    public WorldLight[] Lights { get; init; } = [];
}

public sealed class CameraSettings
{
    public Vector3 Position { get; init; }
    public Vector3 Target { get; init; }
    public float FovDegrees { get; init; } = 45f;
}

public sealed class WorldLight
{
    public required string Id { get; init; }
    public WorldLightKind Kind { get; init; }
    public bool Enabled { get; init; } = true;
    public Vector3 Color { get; init; } = Vector3.One;
    public float Intensity { get; init; } = 1f;
    public Vector3 Direction { get; init; } = new(0f, -1f, 0f);
    public Vector3 Position { get; init; }
    public float Range { get; init; } = 10f;
    public float InnerConeDegrees { get; init; } = 20f;
    public float OuterConeDegrees { get; init; } = 30f;
}

public sealed class WorldEffectMap
{
    public required string Parameter { get; init; }
    public string Asset { get; init; } = string.Empty;
}

public sealed class WorldEffectParam
{
    public required string Name { get; init; }
    public float[] Value { get; init; } = [];
}

public sealed class WorldObject
{
    public required string Id { get; init; }
    public WorldObjectKind Kind { get; init; }
    public WorldMeshShape Shape { get; init; }
    public string Asset { get; init; } = string.Empty;
    public string Parent { get; init; } = string.Empty;
    public Vector3 Position { get; init; }
    public Vector3 Rotation { get; init; }
    public Vector3 Scale { get; init; } = Vector3.One;
    public int Layer { get; init; }
    public bool Visible { get; init; } = true;
    public bool Billboard { get; init; }
    public WorldTextureFilter Filter { get; init; }
    public string Effect { get; init; } = string.Empty;
    public WorldEffectMap[] Maps { get; init; } = [];
    public WorldEffectParam[] Params { get; init; } = [];
    public Vector3 Target { get; init; }
    public float FovDegrees { get; init; } = 45f;
    public bool Main { get; init; }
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
}
