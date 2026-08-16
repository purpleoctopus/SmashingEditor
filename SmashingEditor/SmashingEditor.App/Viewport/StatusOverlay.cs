using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace SmashingEditor.App;

/// <summary>Latest action as a small unbacked line in the bottom-left of the window.</summary>
public sealed class StatusOverlay
{
    private static readonly Color TextColor = new(226, 226, 232);

    private const float Scale = 0.7f;
    private const float Margin = 10f;

    private readonly SpriteFont _font;

    public StatusOverlay(SpriteFont font) => _font = font;

    public void Draw(SpriteBatch spriteBatch, string? message, int viewportHeight)
    {
        if (string.IsNullOrEmpty(message))
        {
            return;
        }

        Vector2 size = _font.MeasureString(message) * Scale;
        Vector2 position = new(Margin, viewportHeight - size.Y - Margin);

        spriteBatch.Begin();
        spriteBatch.DrawString(
            _font,
            message,
            position,
            TextColor,
            rotation: 0f,
            origin: Vector2.Zero,
            Scale,
            SpriteEffects.None,
            layerDepth: 0f);
        spriteBatch.End();
    }
}
