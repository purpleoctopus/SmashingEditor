namespace SmashingEditor.Core.Scenes;

/// <summary>
/// Authored override for a scalar or vector effect parameter. Textures stay in
/// <see cref="EffectMapBinding"/>. <see cref="Value"/> is 1–4 floats (bool is 0 or 1).
/// </summary>
public sealed class EffectParamBinding
{
    public string Name { get; set; } = string.Empty;

    public float[] Value { get; set; } = [];
}
