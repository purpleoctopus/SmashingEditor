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
               || name.Equals("camerapreset", StringComparison.OrdinalIgnoreCase);
    }

    public static string Execute(string[] parts, EditorSceneState scene, EditorCamera camera)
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
        if (!scene.TrySetCameraPreset(captured, force))
        {
            return "camera preset already set; use camerapreset! to replace";
        }

        return force ? "replaced camera preset" : "saved camera preset";
    }
}
