using System.Text.Json.Serialization;

namespace SmashingEditor.Core.Scenes;

/// <summary>
/// Authored light on a <see cref="SceneObjectKind.Light"/> object. Origin is
/// <see cref="TransformData.Position"/>; travel direction comes from
/// <see cref="TransformData.Rotation"/> (identity aims down). Enabled is
/// <see cref="RenderData.Visible"/>.
/// </summary>
public sealed class LightData
{
    public const int DefaultShadowResolution = 4096;

    public const float DefaultShadowStrength = 1f;

    public const float DefaultShadowBias = 0.001f;

    public const float DefaultShadowNormalBias = 0.04f;

    public const float DefaultShadowNearPlane = 0.2f;

    public SceneLightKind Kind { get; set; }

    public Vector3Data Color { get; set; } = new(1f, 1f, 1f);

    public float Intensity { get; set; } = 1f;

    public float Range { get; set; } = 10f;

    public float InnerConeDegrees { get; set; } = 20f;

    public float OuterConeDegrees { get; set; } = 30f;

    public LightShadowType ShadowType { get; set; } = LightShadowType.Soft;

    public Vector3Data ShadowColor { get; set; }

    public float ShadowStrength { get; set; } = DefaultShadowStrength;

    public int ShadowResolution { get; set; } = DefaultShadowResolution;

    public float ShadowBias { get; set; } = DefaultShadowBias;

    public float ShadowNormalBias { get; set; } = DefaultShadowNormalBias;

    public float ShadowNearPlane { get; set; } = DefaultShadowNearPlane;

    [JsonIgnore]
    public bool CastsShadows => ShadowType != LightShadowType.None;

    [JsonIgnore]
    public bool SoftShadows => ShadowType == LightShadowType.Soft;

    public LightData Clone() => new()
    {
        Kind = Kind,
        Color = Color,
        Intensity = Intensity,
        Range = Range,
        InnerConeDegrees = InnerConeDegrees,
        OuterConeDegrees = OuterConeDegrees,
        ShadowType = ShadowType,
        ShadowColor = ShadowColor,
        ShadowStrength = ShadowStrength,
        ShadowResolution = ShadowResolution,
        ShadowBias = ShadowBias,
        ShadowNormalBias = ShadowNormalBias,
        ShadowNearPlane = ShadowNearPlane
    };
}
