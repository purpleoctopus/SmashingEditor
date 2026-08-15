using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace SmashingEditor.App;

/// <summary>
/// Right-hand list of world files in the open project. Click a row to switch; the panel swallows
/// clicks so they do not deselect in the viewport.
/// </summary>
public sealed class WorldListOverlay : IDisposable
{
    private static readonly Color PanelColor = new(12, 12, 16, 190);
    private static readonly Color TextColor = new(226, 226, 232);
    private static readonly Color ActiveColor = new(255, 214, 102);
    private static readonly Vector2 Padding = new(10f, 8f);

    private const float LineSpacing = 2f;
    private const int MinWidth = 160;

    private readonly SpriteFont _font;
    private readonly Texture2D _panelTexture;

    private Rectangle _panel;
    private readonly List<Rectangle> _rows = [];

    public WorldListOverlay(GraphicsDevice graphicsDevice, SpriteFont font)
    {
        _font = font;
        _panelTexture = new Texture2D(graphicsDevice, 1, 1);
        _panelTexture.SetData([Color.White]);
    }

    public int Bottom => _panel.Bottom;

    public bool Contains(int x, int y) => !_panel.IsEmpty && _panel.Contains(x, y);

    public bool TryHit(int x, int y, out int index)
    {
        for (int i = 0; i < _rows.Count; i++)
        {
            if (_rows[i].Contains(x, y))
            {
                index = i;
                return true;
            }
        }

        index = -1;
        return false;
    }

    public void Draw(
        SpriteBatch spriteBatch,
        int viewportWidth,
        int top,
        IReadOnlyList<string> worldFiles,
        string? currentPath,
        Func<string, bool>? isDirty = null)
    {
        _rows.Clear();
        _panel = Rectangle.Empty;

        if (worldFiles.Count == 0)
        {
            return;
        }

        float lineHeight = _font.LineSpacing + LineSpacing;
        var lines = new string[worldFiles.Count + 1];
        lines[0] = "worlds  [ ]";
        float width = _font.MeasureString(lines[0]).X;

        for (int i = 0; i < worldFiles.Count; i++)
        {
            bool current = currentPath is not null
                           && string.Equals(currentPath, worldFiles[i], StringComparison.OrdinalIgnoreCase);
            bool dirty = isDirty is not null && isDirty(worldFiles[i]);
            string name = Path.GetFileNameWithoutExtension(worldFiles[i]);
            lines[i + 1] = $"{(current ? ">" : " ")} {i + 1} {name}{(dirty ? "*" : "")}";
            width = MathF.Max(width, _font.MeasureString(lines[i + 1]).X);
        }

        int panelWidth = Math.Max(MinWidth, (int)MathF.Ceiling(width + Padding.X * 2f));
        int panelHeight = (int)MathF.Ceiling(lines.Length * lineHeight + Padding.Y * 2f);
        _panel = new Rectangle(viewportWidth - panelWidth, top, panelWidth, panelHeight);

        spriteBatch.Begin();
        spriteBatch.Draw(_panelTexture, _panel, PanelColor);

        for (int i = 0; i < lines.Length; i++)
        {
            Vector2 position = new(_panel.X + Padding.X, _panel.Y + Padding.Y + i * lineHeight);
            Color color = i > 0
                          && currentPath is not null
                          && string.Equals(currentPath, worldFiles[i - 1], StringComparison.OrdinalIgnoreCase)
                ? ActiveColor
                : TextColor;
            spriteBatch.DrawString(_font, lines[i], position, color);

            if (i > 0)
            {
                _rows.Add(new Rectangle(
                    _panel.X,
                    (int)MathF.Floor(position.Y),
                    _panel.Width,
                    (int)MathF.Ceiling(lineHeight)));
            }
        }

        spriteBatch.End();
    }

    public void Dispose() => _panelTexture.Dispose();
}
