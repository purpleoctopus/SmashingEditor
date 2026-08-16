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
}
