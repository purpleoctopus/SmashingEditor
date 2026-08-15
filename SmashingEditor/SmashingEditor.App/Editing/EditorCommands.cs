using System.Globalization;
using SmashingEditor.Core.Scenes;

namespace SmashingEditor.App;

/// <summary>
/// Overlay command parser. Numbers are always read with <see cref="CultureInfo.InvariantCulture"/>
/// because the published binary sets <c>InvariantGlobalization</c>.
/// </summary>
public static class EditorCommands
{
    public static string Execute(
        string raw,
        EditorSceneState scene,
        EditorCamera camera,
        ManifestSession manifest,
        EditorSettings settings,
        Action? gridChanged = null)
    {
        string command = raw.Trim();
        if (command.Length == 0)
        {
            return "empty command";
        }

        string[] parts = command.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        string verb = parts[0];

        if (verb.Equals("pos", StringComparison.OrdinalIgnoreCase))
        {
            return ApplyPos(parts, scene);
        }

        if (AuthoringCommands.IsAuthoringVerb(verb))
        {
            return AuthoringCommands.Execute(parts, scene, camera, manifest, settings, gridChanged);
        }

        if (WorldFileCommands.IsWorldVerb(verb))
        {
            return WorldFileCommands.Execute(parts, scene);
        }

        return "unknown command (try: pos, layer, billboard, ground, camerapreset, manifest, grid, camspeed, open, save, saveall, new, world)";
    }

    private static string ApplyPos(string[] parts, EditorSceneState scene)
    {
        if (scene.SelectedObject is null)
        {
            return "nothing selected";
        }

        if (parts.Length != 4)
        {
            return "usage: pos <x> <y> <z>";
        }

        if (!TryParseFloat(parts[1], out float x)
            || !TryParseFloat(parts[2], out float y)
            || !TryParseFloat(parts[3], out float z))
        {
            return "could not parse coordinates";
        }

        scene.TrySetSelectedPosition(new Vector3Data(x, y, z));
        return $"position {Format(x)} {Format(y)} {Format(z)}";
    }

    private static bool TryParseFloat(string text, out float value) =>
        float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);

    private static string Format(float value) => value.ToString("0.###", CultureInfo.InvariantCulture);
}
