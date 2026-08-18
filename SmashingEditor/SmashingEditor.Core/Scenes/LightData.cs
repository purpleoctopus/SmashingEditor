namespace SmashingEditor.Core.Scenes;

/// <summary>
/// Authored light on a <see cref="SceneObjectKind.Light"/> object. Origin is
/// <see cref="TransformData.Position"/>; travel direction comes from
/// <see cref="TransformData.Rotation"/> (identity aims down). Enabled is
/// <see cref="RenderData.Visible"/>.
/// </summary>
public sealed class LightData
{
    public SceneLightKind Kind { get; set; }

    public Vector3Data Color { get; set; } = new(1f, 1f, 1f);

    public float Intensity { get; set; } = 1f;

    public float Range { get; set; } = 10f;

    public float InnerConeDegrees { get; set; } = 20f;

    public float OuterConeDegrees { get; set; } = 30f;

    public LightData Clone() => new()
    {
        Kind = Kind,
        Color = Color,
        Intensity = Intensity,
        Range = Range,
        InnerConeDegrees = InnerConeDegrees,
        OuterConeDegrees = OuterConeDegrees
    };
}
