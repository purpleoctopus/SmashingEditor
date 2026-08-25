using System.Text.Json.Serialization;

namespace SmashingEditor.Core.Scenes;

/// <summary>
/// Draw-order and presentation hints. Consumers decide how to honour them; the documented
/// sort rule lives in specs/smashing-editor/data-model.md.
/// </summary>
public sealed class RenderData
{
    public int Layer { get; set; }

    public bool Visible { get; set; } = true;

    public bool Billboard { get; set; }

    /// <summary>Sprite texture sampling. Omitted from JSON when point so existing files stay sharp.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public SpriteFilter Filter { get; set; }

    /// <summary>
    /// Optional compiled-effect id under the asset root (<c>effects/tint</c> → <c>.mgfxo</c> / <c>.fx</c>).
    /// Missing or incompatible files fall back to <c>BasicEffect</c>.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Effect { get; set; }

    /// <summary>Extra textures bound by effect parameter name. Omitted when empty.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<EffectMapBinding>? Maps { get; set; }

    /// <summary>Scalar and vector effect overrides. Omitted when empty. Textures stay in <see cref="Maps"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<EffectParamBinding>? Params { get; set; }
}
