using System.Globalization;
using SmashingEditor.Core.Scenes;

namespace SmashingEditor.App;

internal static class AuthoringCommands
{
    public static bool IsAuthoringVerb(string verb)
    {
        string name = verb.EndsWith('!') ? verb[..^1] : verb;
        return name.Equals("layer", StringComparison.OrdinalIgnoreCase)
               || name.Equals("billboard", StringComparison.OrdinalIgnoreCase)
               || name.Equals("ground", StringComparison.OrdinalIgnoreCase)
               || name.Equals("camerapreset", StringComparison.OrdinalIgnoreCase)
               || name.Equals("manifest", StringComparison.OrdinalIgnoreCase)
               || name.Equals("grid", StringComparison.OrdinalIgnoreCase)
               || name.Equals("camspeed", StringComparison.OrdinalIgnoreCase);
    }

    public static string Execute(
        string[] parts,
        EditorSceneState scene,
        EditorCamera camera,
        ManifestSession manifest,
        EditorSettings settings,
        Action? gridChanged)
    {
        string verb = parts[0];
        bool force = verb.EndsWith('!');
        string name = force ? verb[..^1] : verb;

        if (name.Equals("layer", StringComparison.OrdinalIgnoreCase))
        {
            return ApplyLayer(parts, scene);
        }

        if (name.Equals("billboard", StringComparison.OrdinalIgnoreCase))
        {
            return ApplyBillboard(scene);
        }

        if (name.Equals("ground", StringComparison.OrdinalIgnoreCase))
        {
            return ApplyGround(parts, scene);
        }

        if (name.Equals("camerapreset", StringComparison.OrdinalIgnoreCase))
        {
            return ApplyCameraPreset(scene, camera, force);
        }

        if (name.Equals("manifest", StringComparison.OrdinalIgnoreCase))
        {
            return ApplyManifest(parts, manifest);
        }

        if (name.Equals("grid", StringComparison.OrdinalIgnoreCase))
        {
            return ApplyGrid(parts, settings, gridChanged);
        }

        if (name.Equals("camspeed", StringComparison.OrdinalIgnoreCase))
        {
            return ApplyCameraSpeed(parts, settings);
        }

        return $"unknown command '{verb}'";
    }

    private static string ApplyLayer(string[] parts, EditorSceneState scene)
    {
        if (scene.SelectedObject is null)
        {
            return "nothing selected";
        }

        if (parts.Length != 2
            || !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int layer))
        {
            return "usage: layer <n>";
        }

        scene.TrySetSelectedLayer(layer);
        return $"layer {layer}";
    }

    private static string ApplyBillboard(EditorSceneState scene)
    {
        if (scene.SelectedObject is null)
        {
            return "nothing selected";
        }

        if (scene.SelectedObject.Kind != SceneObjectKind.Sprite)
        {
            return "billboard is ignored on mesh objects";
        }

        scene.TryToggleSelectedBillboard();
        return scene.SelectedObject.Render.Billboard ? "billboard on" : "billboard off";
    }

    private static string ApplyGround(string[] parts, EditorSceneState scene)
    {
        if (parts.Length != 2
            || !float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float groundY))
        {
            return "usage: ground <y>";
        }

        scene.SetGroundY(groundY);
        return $"groundY {groundY.ToString("0.###", CultureInfo.InvariantCulture)}";
    }

    private static string ApplyCameraPreset(EditorSceneState scene, EditorCamera camera, bool force)
    {
        CameraSettings captured = camera.Capture();
        string? id = camera.PresetObjectId;
        if (!scene.TrySetCameraPreset(captured, force, id))
        {
            return "could not write camera";
        }

        return id is null ? "captured Main Camera" : $"captured camera {id}";
    }

    private static string ApplyManifest(string[] parts, ManifestSession manifest)
    {
        if (parts.Length != 2)
        {
            return "usage: manifest <path.json> | manifest clear";
        }

        if (parts[1].Equals("clear", StringComparison.OrdinalIgnoreCase))
        {
            return manifest.Clear();
        }

        return manifest.Load(parts[1]);
    }

    private static string ApplyGrid(string[] parts, EditorSettings settings, Action? gridChanged)
    {
        if (parts.Length != 2
            || !float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float cellSize)
            || !float.IsFinite(cellSize)
            || cellSize <= 0f)
        {
            return "usage: grid <cellSize>";
        }

        settings.GridCellSize = cellSize;
        gridChanged?.Invoke();
        return $"grid {cellSize.ToString("0.###", CultureInfo.InvariantCulture)}";
    }

    private static string ApplyCameraSpeed(string[] parts, EditorSettings settings)
    {
        if (parts.Length != 2
            || !float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float speed)
            || !float.IsFinite(speed)
            || speed <= 0f)
        {
            return "usage: camspeed <radiansPerPixel>";
        }

        settings.CameraOrbitSpeed = speed;
        return $"camspeed {speed.ToString("0.###", CultureInfo.InvariantCulture)}";
    }
}
