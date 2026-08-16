using System.Numerics;

namespace SmashingEditor.SampleWorld;

public enum WorldObjectKind { Mesh, Sprite }

public enum WorldMeshShape { Cube, Sphere }

public enum WorldTextureFilter { Point, Linear }

public sealed class WorldSettings
{
    public float GroundY { get; init; }
    public CameraSettings? Camera { get; init; }
}

public sealed class CameraSettings
{
    public Vector3 Position { get; init; }
    public Vector3 Target { get; init; }
    public float FovDegrees { get; init; } = 45f;
}

public sealed class WorldObject
{
    public required string Id { get; init; }
    public WorldObjectKind Kind { get; init; }
    public WorldMeshShape Shape { get; init; }
    public string Asset { get; init; } = string.Empty;
    public Vector3 Position { get; init; }
    public Vector3 Rotation { get; init; }
    public Vector3 Scale { get; init; } = Vector3.One;
    public int Layer { get; init; }
    public bool Visible { get; init; } = true;
    public bool Billboard { get; init; }
    public WorldTextureFilter Filter { get; init; }
    public string[] Tags { get; init; } = [];
}
