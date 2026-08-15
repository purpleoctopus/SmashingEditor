namespace SmashingEditor.Core.Scenes;

/// <summary>A single placed object. <see cref="Asset"/> is an opaque string resolved by each consumer.</summary>
public sealed class SceneObject
{
    public string Id { get; set; } = string.Empty;

    public SceneObjectKind Kind { get; set; }

    public string Asset { get; set; } = string.Empty;

    public TransformData Transform { get; set; } = new();

    public RenderData Render { get; set; } = new();

    public List<string> Tags { get; set; } = [];

    public static SceneObject CreateMesh(string id, Vector3Data position) => new()
    {
        Id = id,
        Kind = SceneObjectKind.Mesh,
        Transform = new TransformData { Position = position }
    };

    public static SceneObject CreateSprite(string id, Vector3Data position) => new()
    {
        Id = id,
        Kind = SceneObjectKind.Sprite,
        Transform = new TransformData { Position = position },
        Render = new RenderData { Billboard = true }
    };
}
