using System.Text.Json.Serialization;

namespace SmashingEditor.Core.Scenes;

/// <summary>
/// Overlap in the XZ ground plane (Y on center/size is ignored). Matches the 2.5D floor.
/// </summary>
public sealed class Collider2DData : Component
{
    public const float DefaultRadius = 0.5f;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public SceneCollider2DKind Kind { get; set; }

    public Vector3Data Center { get; set; }

    public Vector3Data Size { get; set; } = Vector3Data.One;

    public float Radius { get; set; } = DefaultRadius;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool IsTrigger { get; set; }

    public override Collider2DData Clone() => new()
    {
        Enabled = Enabled,
        Kind = Kind,
        Center = Center,
        Size = Size,
        Radius = Radius,
        IsTrigger = IsTrigger
    };
}
