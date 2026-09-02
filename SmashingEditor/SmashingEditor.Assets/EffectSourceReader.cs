using System.Globalization;
using System.Text.RegularExpressions;
using System.Text;

namespace SmashingEditor.Assets;

/// <summary>
/// Lists authorable uniforms from HLSL <c>.fx</c> source when a compiled effect is not loaded.
/// Engine-owned matrices and the object's albedo texture are omitted.
/// </summary>
public static class EffectSourceReader
{
    private static readonly HashSet<string> Hidden = new(StringComparer.OrdinalIgnoreCase)
    {
        "World",
        "View",
        "Projection",
        "WorldView",
        "WorldProjection",
        "ViewProjection",
        "WorldViewProjection",
        "WorldInverse",
        "WorldInverseTranspose",
        "WorldViewInverse",
        "ViewInverse",
        "ProjectionInverse",
        "EyePosition",
        "CameraPosition",
        "DiffuseColor",
        "AmbientColor",
        "LightCount",
        "Texture",
        "TextureEnabled"
    };

    private static readonly Regex Uniform = new(
        @"^(?<type>texture2D|Texture2D|texture|Texture|bool|float4x4|float3x3|float2x2|float4x3|float3x4|float4|float3|float2|float)\s+(?<name>[A-Za-z_][A-Za-z0-9_]*)\s*(?<rest>.*)$",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    public static bool IsEngineOwned(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        string trimmed = name.Trim();
        if (Hidden.Contains(trimmed))
        {
            return true;
        }

        if (trimmed.StartsWith("Shadow", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return trimmed.StartsWith("Light", StringComparison.OrdinalIgnoreCase)
               && trimmed.Length > 5
               && char.IsDigit(trimmed[^1])
               || trimmed.StartsWith("AdditionalLight", StringComparison.OrdinalIgnoreCase);
    }

    public static bool TryDescribeFile(string path, out List<EffectParamInfo> parameters)
    {
        parameters = [];
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return false;
        }

        try
        {
            return TryDescribe(File.ReadAllText(path), out parameters);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public static bool TryDescribe(string hlsl, out List<EffectParamInfo> parameters)
    {
        parameters = [];
        if (string.IsNullOrWhiteSpace(hlsl))
        {
            return false;
        }

        string stripped = StripComments(hlsl);
        int depth = 0;
        foreach (string raw in stripped.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0)
            {
                continue;
            }

            string keyword = LeadingKeyword(line);
            if (keyword is "struct" or "technique" or "pass" or "sampler_state")
            {
                depth += BraceDelta(line);
                if (!line.Contains('}', StringComparison.Ordinal) && !line.Contains('{', StringComparison.Ordinal))
                {
                    depth++;
                }

                continue;
            }

            if (depth > 0)
            {
                depth += BraceDelta(line);
                if (depth < 0)
                {
                    depth = 0;
                }

                continue;
            }

            Match match = Uniform.Match(line.TrimEnd(';'));
            if (!match.Success)
            {
                continue;
            }

            string type = match.Groups["type"].Value;
            string name = match.Groups["name"].Value;
            if (IsEngineOwned(name) || IsMatrix(type))
            {
                continue;
            }

            if (parameters.Exists(existing => string.Equals(existing.Name, name, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            EffectParamKind kind = KindOf(type);
            parameters.Add(new EffectParamInfo
            {
                Name = name,
                Kind = kind,
                Defaults = DefaultsOf(kind, match.Groups["rest"].Value)
            });
        }

        return parameters.Count > 0;
    }

    private static bool IsMatrix(string type) =>
        type.StartsWith("float", StringComparison.OrdinalIgnoreCase)
        && type.Contains('x', StringComparison.OrdinalIgnoreCase);

    private static EffectParamKind KindOf(string type)
    {
        if (type.Equals("bool", StringComparison.OrdinalIgnoreCase))
        {
            return EffectParamKind.Bool;
        }

        if (type.StartsWith("tex", StringComparison.OrdinalIgnoreCase)
            || type.StartsWith("Tex", StringComparison.Ordinal))
        {
            return EffectParamKind.Texture;
        }

        if (type.Equals("float2", StringComparison.OrdinalIgnoreCase))
        {
            return EffectParamKind.Vector2;
        }

        if (type.Equals("float3", StringComparison.OrdinalIgnoreCase))
        {
            return EffectParamKind.Vector3;
        }

        if (type.Equals("float4", StringComparison.OrdinalIgnoreCase))
        {
            return EffectParamKind.Vector4;
        }

        return EffectParamKind.Float;
    }

    private static float[] DefaultsOf(EffectParamKind kind, string rest)
    {
        int count = kind switch
        {
            EffectParamKind.Vector2 => 2,
            EffectParamKind.Vector3 => 3,
            EffectParamKind.Vector4 => 4,
            EffectParamKind.Texture => 0,
            _ => 1
        };
        if (count == 0)
        {
            return [];
        }

        int open = rest.IndexOf('(');
        int close = rest.LastIndexOf(')');
        string source = open >= 0 && close > open ? rest[(open + 1)..close] : rest;
        List<float> numbers = [];
        foreach (Match match in Regex.Matches(source, @"-?\d+(?:\.\d+)?(?:[eE][-+]?\d+)?"))
        {
            if (float.TryParse(match.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float value))
            {
                numbers.Add(value);
            }
        }

        float[] values = new float[count];
        for (int i = 0; i < count && i < numbers.Count; i++)
        {
            values[i] = numbers[i];
        }

        return values;
    }

    private static string LeadingKeyword(string line)
    {
        int i = 0;
        while (i < line.Length && char.IsLetter(line[i]))
        {
            i++;
        }

        return i == 0 ? string.Empty : line[..i];
    }

    private static int BraceDelta(string line)
    {
        int delta = 0;
        foreach (char c in line)
        {
            if (c == '{')
            {
                delta++;
            }
            else if (c == '}')
            {
                delta--;
            }
        }

        return delta;
    }

    private static string StripComments(string text)
    {
        StringBuilder builder = new(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            if (i + 1 < text.Length && text[i] == '/' && text[i + 1] == '/')
            {
                while (i < text.Length && text[i] != '\n')
                {
                    i++;
                }

                if (i < text.Length)
                {
                    builder.Append('\n');
                }

                continue;
            }

            if (i + 1 < text.Length && text[i] == '/' && text[i + 1] == '*')
            {
                i += 2;
                while (i + 1 < text.Length && !(text[i] == '*' && text[i + 1] == '/'))
                {
                    i++;
                }

                i++;
                continue;
            }

            builder.Append(text[i]);
        }

        return builder.ToString();
    }
}
