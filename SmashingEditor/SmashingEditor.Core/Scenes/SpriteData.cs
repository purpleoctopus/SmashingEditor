namespace SmashingEditor.Core.Scenes;

/// <summary>
/// Sprite renderer. Billboard and filter stay on <see cref="RenderData"/>.
/// </summary>
public sealed class SpriteData : Component
{
    public override SpriteData Clone() => new() { Enabled = Enabled };
}
