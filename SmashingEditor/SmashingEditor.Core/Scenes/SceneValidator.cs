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
        }

        return errors;
    }

    public static bool IsValid(SceneData scene) => Validate(scene).Count == 0;
}
