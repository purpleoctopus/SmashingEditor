namespace SmashingEditor.Core.Scenes;

/// <summary>
/// One row in a user-supplied asset manifest. <see cref="Id"/> is the opaque string stored on
/// <see cref="SceneObject.Asset"/>; <see cref="Label"/> is display-only.
/// </summary>
public sealed class AssetManifestEntry
{
    public string Id { get; set; } = string.Empty;

    public string Label { get; set; } = string.Empty;
}
