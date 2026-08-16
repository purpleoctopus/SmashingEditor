using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace SmashingEditor.Assets;

/// <summary>
/// PNG/JPEG via <see cref="Texture2D.FromStream"/>. Premultiplies alpha to match
/// <c>TextureProcessor</c>'s default so transparent edges match the game.
/// </summary>
public static class TextureLoader
{
    public static Texture2D LoadPremultiplied(GraphicsDevice graphicsDevice, Stream stream)
    {
        Texture2D texture = Texture2D.FromStream(graphicsDevice, stream);
        Premultiply(texture);
        return texture;
    }

    public static Texture2D LoadPremultiplied(GraphicsDevice graphicsDevice, byte[] bytes)
    {
        using MemoryStream stream = new(bytes, writable: false);
        return LoadPremultiplied(graphicsDevice, stream);
    }

    public static void Premultiply(Texture2D texture)
    {
        Color[] pixels = new Color[texture.Width * texture.Height];
        texture.GetData(pixels);
        for (int i = 0; i < pixels.Length; i++)
        {
            Color c = pixels[i];
            int a = c.A;
            pixels[i] = new Color((byte)(c.R * a / 255), (byte)(c.G * a / 255), (byte)(c.B * a / 255), c.A);
        }

        texture.SetData(pixels);
    }
}
