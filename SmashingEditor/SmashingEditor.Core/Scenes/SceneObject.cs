using System.Text.Json.Serialization;

namespace SmashingEditor.Core.Scenes;

/// <summary>A single placed object. <see cref="Asset"/> is an opaque string resolved by each consumer.</summary>
public sealed class SceneObject
{
    public string Id { get; set; } = string.Empty;

    public SceneObjectKind Kind { get; set; }

    public string Asset { get; set; } = string.Empty;

    /// <summary>Placeholder mesh shape. Omitted from JSON when cube so existing files are unchanged.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public MeshShape Shape { get; set; }

    public TransformData Transform { get; set; } = new();

    public RenderData Render { get; set; } = new();

    public List<string> Tags { get; set; } = [];

    public static SceneObject CreateMesh(string id, Vector3Data position, MeshShape shape = MeshShape.Cube) => new()
    {
        Id = id,
        Kind = SceneObjectKind.Mesh,
        Shape = shape,
        Transform = new TransformData { Position = position }
    };

    public static SceneObject CreateSprite(string id, Vector3Data position) => new()
    {
        Id = id,
        Kind = SceneObjectKind.Sprite,
        Transform = new TransformData { Position = position },
        Render = new RenderData { Billboard = true }
    };

    public SceneObject Clone() => new()
    {
        Id = Id,
        Kind = Kind,
        Asset = Asset,
        Shape = Shape,
        Transform = new TransformData
        {
            Position = Transform.Position,
            Rotation = Transform.Rotation,
            Scale = Transform.Scale
        },
        Render = new RenderData
        {
            Layer = Render.Layer,
            Visible = Render.Visible,
            Billboard = Render.Billboard,
            Filter = Render.Filter
        },
        Tags = [.. Tags]
    };
}
