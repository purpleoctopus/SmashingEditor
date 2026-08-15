using SmashingEditor.Core.Scenes;

namespace SmashingEditor.App;

/// <summary>
/// Session-only asset manifest. A bad path or malformed file warns and leaves the previous list
/// (or none) in place so editing stays usable.
/// </summary>
public sealed class ManifestSession
{
    public string? Path { get; private set; }

    public IReadOnlyList<AssetManifestEntry> Entries { get; private set; } = [];

    public string Load(string path)
    {
        string fullPath = System.IO.Path.GetFullPath(path);
        try
        {
            string json = File.ReadAllText(fullPath);
            IReadOnlyList<AssetManifestEntry> entries = AssetManifest.FromJson(json);
            Path = fullPath;
            Entries = entries;
            return entries.Count == 1 ? "loaded 1 asset" : $"loaded {entries.Count} assets";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SceneFormatException)
        {
            return $"manifest: {exception.Message}";
        }
    }

    public string Clear()
    {
        Path = null;
        Entries = [];
        return "manifest cleared";
    }
}
