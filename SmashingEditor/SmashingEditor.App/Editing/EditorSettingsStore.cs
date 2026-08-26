using System.Text.Json;

namespace SmashingEditor.App;

/// <summary>
/// Reads and writes <c>editor.settings.json</c> through <see cref="EditorJsonContext"/>. A missing
/// or corrupt file becomes defaults plus an optional warning — never a failed launch.
/// </summary>
internal static class EditorSettingsStore
{
    public const string FileName = "editor.settings.json";

    public static string SettingsDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "SmashingEditor");

    public static string DefaultPath => Path.Combine(SettingsDirectory, FileName);

    public static string IniPath => Path.Combine(SettingsDirectory, "imgui.ini");

    public static EditorSettings Load(out string? warning) => Load(DefaultPath, out warning);

    public static EditorSettings Load(string path, out string? warning)
    {
        warning = null;
        if (!File.Exists(path))
        {
            return new EditorSettings();
        }

        try
        {
            string json = File.ReadAllText(path);
            EditorSettings? settings = JsonSerializer.Deserialize(json, EditorJsonContext.Default.EditorSettings);
            if (settings is null)
            {
                warning = "editor settings were empty; using defaults";
                return new EditorSettings();
            }

            Sanitize(settings, ref warning);
            return settings;
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            warning = $"editor settings could not be read ({exception.Message}); using defaults";
            return new EditorSettings();
        }
    }

    public static void Save(EditorSettings settings) => Save(DefaultPath, settings);

    public static void Save(string path, EditorSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        string? directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (directory is not null)
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(path, JsonSerializer.Serialize(settings, EditorJsonContext.Default.EditorSettings));
    }

    private static void Sanitize(EditorSettings settings, ref string? warning)
    {
        if (!IsPositiveFinite(settings.GridCellSize))
        {
            settings.GridCellSize = EditorSettings.DefaultGridCellSize;
            warning = "editor settings had an invalid grid size; using 1";
        }

        if (!IsPositiveFinite(settings.CameraOrbitSpeed))
        {
            settings.CameraOrbitSpeed = EditorSettings.DefaultCameraOrbitSpeed;
            warning ??= "editor settings had an invalid camera speed; using default";
        }

        int resolution = SceneShadows.ClampResolution(settings.ShadowResolution);
        if (resolution != settings.ShadowResolution)
        {
            settings.ShadowResolution = resolution;
            warning ??= "editor settings had an invalid shadow resolution; using default";
        }

        if (!float.IsFinite(settings.ShadowStrength))
        {
            settings.ShadowStrength = 1f;
            warning ??= "editor settings had an invalid shadow strength; using 1";
        }
        else
        {
            settings.ShadowStrength = Math.Clamp(settings.ShadowStrength, 0f, 1f);
        }
    }

    private static bool IsPositiveFinite(float value) =>
        float.IsFinite(value) && value > 0f;
}
