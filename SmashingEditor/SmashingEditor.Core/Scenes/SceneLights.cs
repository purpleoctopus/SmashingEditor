namespace SmashingEditor.Core.Scenes;

/// <summary>Helpers for authored light objects. Legacy <see cref="SceneSettings.Lights"/> is promoted on load.</summary>
public static class SceneLights
{
    public static Vector3Data DefaultDirectionalPosition => new(0f, 4f, 0f);

    public static bool IsLight(SceneObject obj) => obj.Kind == SceneObjectKind.Light;

    public static void PromoteSettingsLights(SceneData scene)
    {
        if (scene.Settings.Lights is not { Count: > 0 } lights)
        {
            scene.Settings.Lights = null;
            return;
        }

        HashSet<string> used = new(StringComparer.Ordinal);
        for (int i = 0; i < scene.Objects.Count; i++)
        {
            used.Add(scene.Objects[i].Id);
        }

        for (int i = 0; i < lights.Count; i++)
        {
            SceneLight light = lights[i];
            if (string.IsNullOrWhiteSpace(light.Id) || !used.Add(light.Id))
            {
                continue;
            }

            scene.Objects.Add(FromSettingsLight(light));
        }

        scene.Settings.Lights = null;
    }

    public static SceneObject FromSettingsLight(SceneLight light)
    {
        bool directional = light.Kind == SceneLightKind.Directional;
        Vector3Data position = directional && IsZero(light.Position)
            ? DefaultDirectionalPosition
            : light.Position;
        Vector3Data rotation = light.Kind == SceneLightKind.Point
            ? Vector3Data.Zero
            : LightOrientation.RotationFromDirection(light.Direction);
        return new SceneObject
        {
            Id = light.Id,
            Kind = SceneObjectKind.Light,
            Transform = new TransformData { Position = position, Rotation = rotation },
            Render = new RenderData { Visible = light.Enabled },
            Light = ToData(light)
        };
    }

    public static LightData ToData(SceneLight light) => new()
    {
        Kind = light.Kind,
        Color = light.Color,
        Intensity = light.Intensity,
        Range = light.Range,
        InnerConeDegrees = light.InnerConeDegrees,
        OuterConeDegrees = light.OuterConeDegrees
    };

    private static bool IsZero(Vector3Data value) =>
        MathF.Abs(value.X) <= 1e-5f && MathF.Abs(value.Y) <= 1e-5f && MathF.Abs(value.Z) <= 1e-5f;
}
