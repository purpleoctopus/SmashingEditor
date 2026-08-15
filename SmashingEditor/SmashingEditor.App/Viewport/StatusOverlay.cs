using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace SmashingEditor.App;

/// <summary>
/// Draws editor state over the viewport. Text sits on a translucent panel so it
/// stays readable against both the grid and any placed objects.
/// </summary>
public sealed class StatusOverlay : IDisposable
{
    private static readonly Color PanelColor = new(12, 12, 16, 190);
    private static readonly Color TextColor = new(226, 226, 232);
    private static readonly Vector2 Padding = new(10f, 8f);

    private const float LineSpacing = 2f;

    private readonly SpriteFont _font;
    private readonly Texture2D _panelTexture;

    public StatusOverlay(GraphicsDevice graphicsDevice, SpriteFont font)
    {
        _font = font;
        _panelTexture = new Texture2D(graphicsDevice, 1, 1);
        _panelTexture.SetData([Color.White]);
    }

    public void Draw(SpriteBatch spriteBatch, IReadOnlyList<string> lines, int top = 0)
    {
        if (lines.Count == 0)
        {
            return;
        }

        float lineHeight = _font.LineSpacing + LineSpacing;
        float width = 0f;

        for (int i = 0; i < lines.Count; i++)
        {
            width = MathF.Max(width, _font.MeasureString(lines[i]).X);
        }

        Rectangle panel = new(
            0,
            top,
            (int)MathF.Ceiling(width + Padding.X * 2f),
            (int)MathF.Ceiling(lines.Count * lineHeight + Padding.Y * 2f));

        spriteBatch.Begin();
        spriteBatch.Draw(_panelTexture, panel, PanelColor);

        for (int i = 0; i < lines.Count; i++)
        {
            Vector2 position = new(Padding.X, top + Padding.Y + i * lineHeight);
            spriteBatch.DrawString(_font, lines[i], position, TextColor);
        }

        spriteBatch.End();
    }

    public void Dispose() => _panelTexture.Dispose();
}
