namespace SmashingEditor.Core.Scenes;

/// <summary>Authoring metadata. Timestamps are UTC and written by the editor on save.</summary>
public sealed class SceneMetadata
{
    public string Author { get; set; } = string.Empty;

    public DateTimeOffset? CreatedUtc { get; set; }

    public DateTimeOffset? ModifiedUtc { get; set; }
}
