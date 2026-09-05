using System.Numerics;

namespace SmashingEditor.World;

public enum WorldObjectKind { None, Mesh, Sprite, Camera, Light }

public enum WorldMeshShape { Cube, Sphere }

public enum WorldTextureFilter { Point, Linear }

public enum WorldLightKind { Directional, Point, Spot }

public enum WorldShadowType { None, Hard, Soft }

public enum WorldColliderKind { Box, Sphere }

public enum WorldCollider2DKind { Box, Circle }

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
