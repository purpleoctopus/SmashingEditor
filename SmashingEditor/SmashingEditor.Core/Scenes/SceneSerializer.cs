using System.Text.Json;

namespace SmashingEditor.Core.Scenes;

/// <summary>
/// Reads and writes <c>.scene.json</c> documents. All serialization goes through the
/// source-generated <see cref="SceneJsonContext"/> so the API is Native AOT safe.
/// </summary>
public static class SceneSerializer
{
    /// <summary>Extension every scene file uses.</summary>
    public const string FileExtension = ".scene.json";

    public static string ToJson(SceneData scene)
    {
        ArgumentNullException.ThrowIfNull(scene);

        return JsonSerializer.Serialize(scene, SceneJsonContext.Default.SceneData);
    }

    /// <summary>Parses and validates a scene document.</summary>
    /// <exception cref="SceneFormatException">
    /// The document is malformed, uses an unsupported version, or fails validation.
    /// </exception>
    public static SceneData FromJson(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        SceneData? scene;

        try
        {
            scene = JsonSerializer.Deserialize(json, SceneJsonContext.Default.SceneData);
        }
        catch (JsonException exception)
        {
            throw new SceneFormatException($"Scene JSON could not be parsed: {exception.Message}", exception);
        }

        if (scene is null)
        {
            throw new SceneFormatException("Scene JSON deserialized to null.");
        }

        if (scene.Version != SceneData.CurrentVersion)
        {
            throw new SceneFormatException(
                $"Scene version {scene.Version} is not supported (supported version: {SceneData.CurrentVersion}).");
        }

        SceneLights.PromoteSettingsLights(scene);
        SceneComponents.MigrateLegacyKind(scene);

        IReadOnlyList<string> errors = SceneValidator.Validate(scene);

        if (errors.Count > 0)
        {
            throw new SceneFormatException($"Scene is invalid:{Environment.NewLine}- {string.Join($"{Environment.NewLine}- ", errors)}");
        }

        return scene;
    }
}
