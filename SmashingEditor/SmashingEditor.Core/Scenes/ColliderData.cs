using System.Text.Json.Serialization;

namespace SmashingEditor.Core.Scenes;

/// <summary>3D overlap volume. Game code subscribes to enter/exit on the runtime component.</summary>
public sealed class ColliderData : Component
{
    public const float DefaultRadius = 0.5f;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public SceneColliderKind Kind { get; set; }

    public Vector3Data Center { get; set; }

    public Vector3Data Size { get; set; } = Vector3Data.One;

    public float Radius { get; set; } = DefaultRadius;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool IsTrigger { get; set; }

    public override ColliderData Clone() => new()
    {
        Enabled = Enabled,
        Kind = Kind,
        Center = Center,
        Size = Size,
        Radius = Radius,
        IsTrigger = IsTrigger
    };
}
