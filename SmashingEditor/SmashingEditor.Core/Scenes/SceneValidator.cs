namespace SmashingEditor.Core.Scenes;

/// <summary>
/// Checks scene invariants. Returns every problem instead of throwing on the first one so the
/// editor can list them all before a save is attempted.
/// </summary>
public static class SceneValidator
{
    public static IReadOnlyList<string> Validate(SceneData scene)
    {
        ArgumentNullException.ThrowIfNull(scene);

        List<string> errors = [];

        if (scene.Version != SceneData.CurrentVersion)
        {
            errors.Add($"Scene version {scene.Version} is not supported (supported version: {SceneData.CurrentVersion}).");
        }

        HashSet<string> seenIds = new(StringComparer.Ordinal);

        for (int i = 0; i < scene.Objects.Count; i++)
        {
            SceneObject sceneObject = scene.Objects[i];
            string label = string.IsNullOrWhiteSpace(sceneObject.Id) ? $"objects[{i}]" : $"'{sceneObject.Id}'";

            if (string.IsNullOrWhiteSpace(sceneObject.Id))
            {
                errors.Add($"Object {label}: id must not be empty.");
            }
            else if (!seenIds.Add(sceneObject.Id))
            {
                errors.Add($"Object {label}: duplicate id.");
            }

            if (!Enum.IsDefined(sceneObject.Kind))
            {
                errors.Add($"Object {label}: unknown kind '{sceneObject.Kind}'.");
            }

            if (!Enum.IsDefined(sceneObject.Shape))
            {
                errors.Add($"Object {label}: unknown shape '{sceneObject.Shape}'.");
            }

            if (!Enum.IsDefined(sceneObject.Render.Filter))
            {
                errors.Add($"Object {label}: unknown filter '{sceneObject.Render.Filter}'.");
            }

            Vector3Data scale = sceneObject.Transform.Scale;

            if (scale.X == 0f || scale.Y == 0f || scale.Z == 0f)
            {
                errors.Add($"Object {label}: scale components must be non-zero (was {scale.X}, {scale.Y}, {scale.Z}).");
            }

            if (sceneObject.Kind == SceneObjectKind.Camera)
            {
                CameraData camera = sceneObject.Camera ?? new CameraData();
                if (!float.IsFinite(camera.FovDegrees) || camera.FovDegrees <= 0f || camera.FovDegrees >= 180f)
                {
                    errors.Add($"Object {label}: camera FOV must be between 0 and 180 degrees.");
                }
            }

            if (sceneObject.Kind == SceneObjectKind.Light)
            {
                LightData light = sceneObject.Light ?? new LightData();
                if (!Enum.IsDefined(light.Kind))
                {
                    errors.Add($"Object {label}: unknown light kind '{light.Kind}'.");
                }

                if (light.Kind != SceneLightKind.Directional
                    && (!float.IsFinite(light.Range) || light.Range <= 0f))
                {
                    errors.Add($"Object {label}: range must be a positive finite number.");
                }
            }

            string? parentId = SceneHierarchy.Normalize(sceneObject.Parent);
            if (parentId is not null)
            {
                if (string.Equals(parentId, sceneObject.Id, StringComparison.Ordinal))
                {
                    errors.Add($"Object {label}: parent cannot be itself.");
                }
                else if (!seenIds.Contains(parentId)
                         && !scene.Objects.Exists(other => string.Equals(other.Id, parentId, StringComparison.Ordinal)))
                {
                    errors.Add($"Object {label}: parent '{parentId}' does not exist.");
                }
                else if (SceneHierarchy.CreatesCycle(scene.Objects, sceneObject.Id, parentId))
                {
                    errors.Add($"Object {label}: parent '{parentId}' would create a cycle.");
                }
            }

            if (sceneObject.Render.Maps is { Count: > 0 } maps)
            {
                for (int m = 0; m < maps.Count; m++)
                {
                    if (string.IsNullOrWhiteSpace(maps[m].Parameter))
                    {
                        errors.Add($"Object {label}: maps[{m}] is missing parameter.");
                    }
                }
            }

            if (sceneObject.Render.Params is { Count: > 0 } parameters)
            {
                for (int p = 0; p < parameters.Count; p++)
                {
                    if (string.IsNullOrWhiteSpace(parameters[p].Name))
                    {
                        errors.Add($"Object {label}: params[{p}] is missing name.");
                    }
                }
            }
        }

        int mainCameras = 0;
        for (int i = 0; i < scene.Objects.Count; i++)
        {
            if (SceneCameras.IsMain(scene.Objects[i]))
            {
                mainCameras++;
            }
        }

        if (mainCameras > 1)
        {
            errors.Add("A scene can have only one Main camera.");
        }

        return errors;
    }

    public static bool IsValid(SceneData scene) => Validate(scene).Count == 0;
}
