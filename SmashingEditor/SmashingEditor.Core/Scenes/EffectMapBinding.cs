namespace SmashingEditor.Core.Scenes;

/// <summary>
/// Binds a texture under <c>assetRoot</c> to a named effect parameter (for example
/// <c>MaskTexture</c>). The editor never invents Blender material graphs.
/// </summary>
public sealed class EffectMapBinding
{
    public string Parameter { get; set; } = string.Empty;

    public string Asset { get; set; } = string.Empty;
}
