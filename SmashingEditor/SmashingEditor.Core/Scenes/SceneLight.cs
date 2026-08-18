namespace SmashingEditor.Core.Scenes;

/// <summary>
/// Legacy settings-list light. Loaders promote these into <see cref="SceneObjectKind.Light"/>
/// objects. Colour channels are linear 0–1.
/// </summary>
public sealed class SceneLight
{
    public string Id { get; set; } = string.Empty;

    public SceneLightKind Kind { get; set; }

    public bool Enabled { get; set; } = true;

    public Vector3Data Color { get; set; } = new(1f, 1f, 1f);

    public float Intensity { get; set; } = 1f;

    /// <summary>World-space direction the light travels. Used by directional and spot.</summary>
    public Vector3Data Direction { get; set; } = new(0f, -1f, 0f);

    /// <summary>World-space origin. Used by point and spot.</summary>
    public Vector3Data Position { get; set; }

    public float Range { get; set; } = 10f;

    public float InnerConeDegrees { get; set; } = 20f;

    public float OuterConeDegrees { get; set; } = 30f;

    public SceneLight Clone() => new()
    {
        Id = Id,
        Kind = Kind,
        Enabled = Enabled,
        Color = Color,
        Intensity = Intensity,
        Direction = Direction,
        Position = Position,
        Range = Range,
        InnerConeDegrees = InnerConeDegrees,
        OuterConeDegrees = OuterConeDegrees
    };
}
