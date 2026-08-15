using System.Text.Json;

namespace SmashingEditor.Core.Scenes;

/// <summary>
/// Parses a user-supplied asset id list. Games ship their own manifests; SmashingEditor never
/// embeds one. Deserialization goes through <see cref="SceneJsonContext"/> only.
/// </summary>
public static class AssetManifest
{
    public static IReadOnlyList<AssetManifestEntry> FromJson(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        Exception? objectFailure = null;
        try
        {
            AssetManifestEntry[]? entries = JsonSerializer.Deserialize(
                json,
                SceneJsonContext.Default.AssetManifestEntryArray);
            if (entries is not null)
            {
                return NormalizeObjects(entries);
            }
        }
        catch (JsonException exception)
        {
            objectFailure = exception;
        }

        try
        {
            string[]? ids = JsonSerializer.Deserialize(json, SceneJsonContext.Default.StringArray);
            if (ids is not null)
            {
                return NormalizeIds(ids);
            }
        }
        catch (JsonException exception)
        {
            throw new SceneFormatException(
                "Asset manifest JSON could not be parsed. Expected an array of { \"id\", \"label\" } objects or an array of strings.",
                objectFailure ?? exception);
        }

        if (objectFailure is not null)
        {
            throw new SceneFormatException(
                "Asset manifest JSON could not be parsed. Expected an array of { \"id\", \"label\" } objects or an array of strings.",
                objectFailure);
        }

        throw new SceneFormatException("Asset manifest JSON deserialized to null.");
    }

    private static IReadOnlyList<AssetManifestEntry> NormalizeObjects(AssetManifestEntry[] entries)
    {
        AssetManifestEntry[] result = new AssetManifestEntry[entries.Length];
        for (int i = 0; i < entries.Length; i++)
        {
            result[i] = Normalize(entries[i].Id, entries[i].Label, i);
        }

        return result;
    }

    private static IReadOnlyList<AssetManifestEntry> NormalizeIds(string[] ids)
    {
        AssetManifestEntry[] result = new AssetManifestEntry[ids.Length];
        for (int i = 0; i < ids.Length; i++)
        {
            result[i] = Normalize(ids[i], ids[i], i);
        }

        return result;
    }

    private static AssetManifestEntry Normalize(string? id, string? label, int index)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            throw new SceneFormatException($"Asset manifest entry {index} is missing id.");
        }

        string trimmedId = id.Trim();
        string trimmedLabel = string.IsNullOrWhiteSpace(label) ? trimmedId : label.Trim();
        return new AssetManifestEntry { Id = trimmedId, Label = trimmedLabel };
    }
}
