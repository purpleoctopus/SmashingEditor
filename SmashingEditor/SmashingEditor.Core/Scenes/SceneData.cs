namespace SmashingEditor.Core.Scenes;

/// <summary>Root document of a <c>.scene.json</c> file.</summary>
public sealed class SceneData
{
    /// <summary>Only schema version understood by this build; the single source of truth for the version guard.</summary>
    public const int CurrentVersion = 1;

    public int Version { get; set; } = CurrentVersion;

    public string Name { get; set; } = string.Empty;

    public SceneMetadata Metadata { get; set; } = new();

    public SceneSettings Settings { get; set; } = new();

    public List<SceneObject> Objects { get; set; } = [];

    public static SceneData CreateEmpty(string name)
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;

        return new SceneData
        {
            Name = name,
            Metadata = new SceneMetadata { CreatedUtc = now, ModifiedUtc = now }
        };
    }
}
