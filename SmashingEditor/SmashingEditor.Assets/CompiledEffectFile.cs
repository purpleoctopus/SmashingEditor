using System.Text;
using System.Text.RegularExpressions;

namespace SmashingEditor.Assets;

/// <summary>
/// Compiled MonoGame effect bytes (<c>.mgfxo</c>) live beside the <c>.fx</c> source.
/// MGCB wraps that payload in an <c>.xnb</c>; the editor loads the inner MGFX blob.
/// </summary>
public static class CompiledEffectFile
{
    private static readonly byte[] Magic = "MGFX"u8.ToArray();

    private static readonly Regex PixelPack = new(
        @"uniform\s+vec4\s+ps_uniforms_vec4\[(\d+)\]",
        RegexOptions.CultureInvariant);

    private static readonly Regex PixelConstant = new(
        @"(?<![A-Za-z0-9_])ps_c(\d+)",
        RegexOptions.CultureInvariant);

    public static string MgfxoPath(string fxPath) =>
        Path.ChangeExtension(fxPath, ".mgfxo");

    public static bool TryGetFxSource(string effectPath, out string fxPath)
    {
        fxPath = string.Empty;
        if (string.IsNullOrWhiteSpace(effectPath))
        {
            return false;
        }

        if (effectPath.EndsWith(".fx", StringComparison.OrdinalIgnoreCase))
        {
            fxPath = effectPath;
            return File.Exists(fxPath);
        }

        if (effectPath.EndsWith(".mgfxo", StringComparison.OrdinalIgnoreCase))
        {
            fxPath = Path.ChangeExtension(effectPath, ".fx");
            return File.Exists(fxPath);
        }

        return false;
    }

    /// <summary>
    /// True when a sibling <c>.fx</c> exists and is newer than the compiled <c>.mgfxo</c>.
    /// Asset resolve prefers <c>.mgfxo</c>, so this must be checked on that path too.
    /// </summary>
    public static bool NeedsCompile(string effectPath) =>
        TryGetFxSource(effectPath, out string fxPath) && !IsCurrent(fxPath, MgfxoPath(fxPath));

    public static bool IsCurrent(string fxPath, string mgfxoPath)
    {
        if (!File.Exists(fxPath) || !File.Exists(mgfxoPath))
        {
            return false;
        }

        return File.GetLastWriteTimeUtc(mgfxoPath) >= File.GetLastWriteTimeUtc(fxPath);
    }

    public static bool TryExtractFromXnb(ReadOnlySpan<byte> xnb, out byte[] mgfxo)
    {
        mgfxo = [];
        int index = IndexOf(xnb, Magic);
        if (index < 0 || xnb.Length - index < Magic.Length + 4)
        {
            return false;
        }

        mgfxo = xnb[index..].ToArray();
        return true;
    }

    /// <summary>
    /// DesktopGL/MojoShader GLSL that fills <b>exactly</b> 32 pixel constant slots and then
    /// indexes past that array can hang <c>new Effect</c>. Larger packs (Lighting.fx) and
    /// smaller ones (tint) stay loadable.
    /// </summary>
    public static bool HasDesktopGlPixelPackOverflow(ReadOnlySpan<byte> blob)
    {
        string text = AsciiView(blob);
        foreach (Match declaration in PixelPack.Matches(text))
        {
            if (!int.TryParse(declaration.Groups[1].Value, out int pack) || pack != 32)
            {
                continue;
            }

            int main = text.IndexOf("void main()", declaration.Index, StringComparison.Ordinal);
            if (main < 0)
            {
                continue;
            }

            if (!TrySliceMain(text, main, out string body))
            {
                continue;
            }

            int max = -1;
            foreach (Match use in PixelConstant.Matches(body))
            {
                if (int.TryParse(use.Groups[1].Value, out int index) && index > max)
                {
                    max = index;
                }
            }

            if (max + 1 - pack >= 2)
            {
                return true;
            }
        }

        return false;
    }

    private static string AsciiView(ReadOnlySpan<byte> blob)
    {
        StringBuilder builder = new(blob.Length);
        for (int i = 0; i < blob.Length; i++)
        {
            byte value = blob[i];
            builder.Append(value is 9 or 10 or 13 || value is >= 32 and < 127 ? (char)value : '\n');
        }

        return builder.ToString();
    }

    private static bool TrySliceMain(string text, int main, out string body)
    {
        body = string.Empty;
        int open = text.IndexOf('{', main);
        if (open < 0)
        {
            return false;
        }

        int depth = 0;
        for (int i = open; i < text.Length; i++)
        {
            if (text[i] == '{')
            {
                depth++;
            }
            else if (text[i] == '}')
            {
                depth--;
                if (depth == 0)
                {
                    body = text[main..(i + 1)];
                    return true;
                }
            }
        }

        return false;
    }

    private static int IndexOf(ReadOnlySpan<byte> haystack, ReadOnlySpan<byte> needle)
    {
        if (needle.Length == 0 || haystack.Length < needle.Length)
        {
            return -1;
        }

        for (int i = 0; i <= haystack.Length - needle.Length; i++)
        {
            if (haystack[i..].StartsWith(needle))
            {
                return i;
            }
        }

        return -1;
    }
}
