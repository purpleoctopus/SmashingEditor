using System.Globalization;
using System.Text;

namespace SmashingEditor.Assets;

public sealed class ContentProjectEntry
{
    public required string BeginPath { get; init; }

    public string? Importer { get; init; }

    public string? Processor { get; init; }

    public Dictionary<string, string> ProcessorParams { get; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class ContentProjectDocument
{
    public required string Path { get; init; }

    public required byte[] OriginalBytes { get; init; }

    public required string NewLine { get; init; }

    public required IReadOnlyList<ContentProjectEntry> Entries { get; init; }

    public required bool Writable { get; init; }

    public string? UnwritableReason { get; init; }

    public IReadOnlyList<string> BeginPaths
    {
        get
        {
            string[] paths = new string[Entries.Count];
            for (int i = 0; i < Entries.Count; i++)
            {
                paths[i] = Entries[i].BeginPath;
            }

            return paths;
        }
    }
}

/// <summary>
/// Reads and appends <c>Content.mgcb</c> without reformatting existing lines.
/// Unrecognised structure is left alone; only a trailing block is added.
/// </summary>
public static class ContentProjectFile
{
    private static readonly Encoding Utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    public static ContentProjectDocument? TryLoad(string path, out string error)
    {
        error = string.Empty;
        string full = Path.GetFullPath(path);
        if (!File.Exists(full))
        {
            error = $"content project not found ({full})";
            return null;
        }

        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(full);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            error = $"content project could not be read ({exception.Message})";
            return null;
        }

        if (ContainsNul(bytes))
        {
            error = "content project looks binary; left unread";
            return null;
        }

        string text = Utf8.GetString(bytes);
        string newLine = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        if (!LooksLikeMgcb(text))
        {
            return new ContentProjectDocument
            {
                Path = full,
                OriginalBytes = bytes,
                NewLine = newLine,
                Entries = [],
                Writable = false,
                UnwritableReason = "unrecognised Content.mgcb structure (no /platform or /outputDir)"
            };
        }

        List<ContentProjectEntry> entries = [];
        string? emptyBegin = null;
        ParseEntries(text, entries, ref emptyBegin);
        if (emptyBegin is not null)
        {
            return new ContentProjectDocument
            {
                Path = full,
                OriginalBytes = bytes,
                NewLine = newLine,
                Entries = entries,
                Writable = false,
                UnwritableReason = emptyBegin
            };
        }

        return new ContentProjectDocument
        {
            Path = full,
            OriginalBytes = bytes,
            NewLine = newLine,
            Entries = entries,
            Writable = true
        };
    }

    public static bool Contains(ContentProjectDocument document, string beginPath)
    {
        string normalized = NormalizeBeginPath(beginPath);
        foreach (ContentProjectEntry entry in document.Entries)
        {
            if (string.Equals(entry.BeginPath, normalized, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    public static string BeginPathFor(string contentProjectPath, string assetFilePath)
    {
        string relative = Path.GetRelativePath(
            Path.GetDirectoryName(Path.GetFullPath(contentProjectPath))!,
            Path.GetFullPath(assetFilePath));
        return NormalizeBeginPath(relative);
    }

    public static string BuildEntry(
        string beginPath,
        string importer,
        string processor,
        IReadOnlyList<(string Name, string Value)>? parameters,
        string newLine)
    {
        string path = NormalizeBeginPath(beginPath);
        var builder = new StringBuilder();
        builder.Append(newLine);
        builder.Append("#begin ");
        builder.Append(path);
        builder.Append(newLine);
        builder.Append("/importer:");
        builder.Append(importer);
        builder.Append(newLine);
        builder.Append("/processor:");
        builder.Append(processor);
        builder.Append(newLine);
        if (parameters is not null)
        {
            for (int i = 0; i < parameters.Count; i++)
            {
                builder.Append("/processorParam:");
                builder.Append(parameters[i].Name);
                builder.Append('=');
                builder.Append(parameters[i].Value);
                builder.Append(newLine);
            }
        }

        builder.Append("/build:");
        builder.Append(path);
        builder.Append(newLine);
        return builder.ToString();
    }

    public static IReadOnlyList<(string Name, string Value)> DefaultParameters(AssetKind kind) =>
        kind == AssetKind.Model
            ? [("DefaultEffect", "BasicEffect"), ("Scale", "1")]
            : [];

    public static byte[] ComposeAppend(ContentProjectDocument document, string entryText)
    {
        byte[] prefix = WithTrailingNewline(document.OriginalBytes, document.NewLine);
        byte[] extra = Utf8.GetBytes(entryText.TrimStart('\r', '\n'));
        byte[] combined = new byte[prefix.Length + extra.Length];
        prefix.CopyTo(combined, 0);
        extra.CopyTo(combined, prefix.Length);
        return combined;
    }

    /// <summary>
    /// Appends one block. <paramref name="writeBytes"/> must replace the file atomically.
    /// On verification failure the original bytes are written back.
    /// </summary>
    public static string Append(
        ContentProjectDocument document,
        string beginPath,
        string importer,
        string processor,
        IReadOnlyList<(string Name, string Value)>? parameters,
        Action<string, byte[]> writeBytes)
    {
        string normalized = NormalizeBeginPath(beginPath);
        if (!document.Writable)
        {
            return document.UnwritableReason ?? "content project is not writable";
        }

        if (Contains(document, normalized))
        {
            return $"already registered: {normalized}";
        }

        string entry = BuildEntry(normalized, importer, processor, parameters, document.NewLine);
        byte[] combined = ComposeAppend(document, entry);
        byte[] original = document.OriginalBytes;
        writeBytes(document.Path, combined);

        byte[] written;
        try
        {
            written = File.ReadAllBytes(document.Path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            TryRestore(document.Path, original, writeBytes);
            return $"content project verify failed ({exception.Message})";
        }

        string? mismatch = VerifyAppend(original, written, normalized, document.NewLine);
        if (mismatch is not null)
        {
            TryRestore(document.Path, original, writeBytes);
            return mismatch;
        }

        return $"registered {normalized}";
    }

    public static string? VerifyAppend(byte[] original, byte[] written, string beginPath, string newLine)
    {
        byte[] prefix = WithTrailingNewline(original, newLine);
        if (written.Length < prefix.Length)
        {
            return "content project verify failed (file shrank)";
        }

        if (!written.AsSpan(0, prefix.Length).SequenceEqual(prefix))
        {
            return "content project verify failed (existing bytes changed)";
        }

        string text = Utf8.GetString(written);
        List<ContentProjectEntry> entries = [];
        string? emptyBegin = null;
        ParseEntries(text, entries, ref emptyBegin);
        string normalized = NormalizeBeginPath(beginPath);
        foreach (ContentProjectEntry entry in entries)
        {
            if (string.Equals(entry.BeginPath, normalized, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }
        }

        return $"content project verify failed (missing #begin {normalized})";
    }

    public static float ModelScale(ContentProjectDocument? document, string assetName)
    {
        if (document is null || string.IsNullOrWhiteSpace(assetName))
        {
            return 1f;
        }

        foreach (ContentProjectEntry entry in document.Entries)
        {
            if (!MatchesAsset(entry.BeginPath, assetName))
            {
                continue;
            }

            if (entry.ProcessorParams.TryGetValue("Scale", out string? raw)
                && float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out float scale)
                && float.IsFinite(scale)
                && scale > 0f)
            {
                return scale;
            }
        }

        return 1f;
    }

    public static string NormalizeBeginPath(string path) =>
        path.Replace('\\', '/').Trim().TrimStart('/', '\\');

    public static bool MatchesAsset(string beginPath, string assetName)
    {
        string noExt = StripExtension(NormalizeBeginPath(beginPath));
        string asset = NormalizeBeginPath(assetName);
        return noExt.Equals(asset, StringComparison.OrdinalIgnoreCase)
               || noExt.EndsWith('/' + asset, StringComparison.OrdinalIgnoreCase);
    }

    private static string StripExtension(string path)
    {
        int slash = path.LastIndexOf('/');
        int dot = path.LastIndexOf('.');
        if (dot > slash && dot >= 0)
        {
            return path[..dot];
        }

        return path;
    }

    private static void ParseEntries(string text, List<ContentProjectEntry> entries, ref string? emptyBegin)
    {
        ContentProjectEntry? current = null;
        using StringReader reader = new(text);
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            if (line.StartsWith("#begin", StringComparison.Ordinal))
            {
                string path = NormalizeBeginPath(line["#begin".Length..].TrimStart());
                if (path.Length == 0)
                {
                    emptyBegin = "unrecognised Content.mgcb structure (empty #begin)";
                    current = null;
                    continue;
                }

                current = new ContentProjectEntry { BeginPath = path };
                entries.Add(current);
                continue;
            }

            if (current is null || line.Length == 0 || line[0] != '/')
            {
                continue;
            }

            if (line.StartsWith("/importer:", StringComparison.Ordinal))
            {
                current = WithImporter(current, line["/importer:".Length..].Trim());
                ReplaceLast(entries, current);
            }
            else if (line.StartsWith("/processor:", StringComparison.Ordinal)
                     && !line.StartsWith("/processorParam:", StringComparison.Ordinal))
            {
                current = WithProcessor(current, line["/processor:".Length..].Trim());
                ReplaceLast(entries, current);
            }
            else if (line.StartsWith("/processorParam:", StringComparison.Ordinal))
            {
                string spec = line["/processorParam:".Length..];
                int eq = spec.IndexOf('=');
                if (eq > 0)
                {
                    current.ProcessorParams[spec[..eq].Trim()] = spec[(eq + 1)..].Trim();
                }
            }
        }
    }

    private static ContentProjectEntry WithImporter(ContentProjectEntry entry, string importer)
    {
        ContentProjectEntry copy = new()
        {
            BeginPath = entry.BeginPath,
            Importer = importer,
            Processor = entry.Processor
        };
        foreach (KeyValuePair<string, string> pair in entry.ProcessorParams)
        {
            copy.ProcessorParams[pair.Key] = pair.Value;
        }

        return copy;
    }

    private static ContentProjectEntry WithProcessor(ContentProjectEntry entry, string processor)
    {
        ContentProjectEntry copy = new()
        {
            BeginPath = entry.BeginPath,
            Importer = entry.Importer,
            Processor = processor
        };
        foreach (KeyValuePair<string, string> pair in entry.ProcessorParams)
        {
            copy.ProcessorParams[pair.Key] = pair.Value;
        }

        return copy;
    }

    private static void ReplaceLast(List<ContentProjectEntry> entries, ContentProjectEntry entry)
    {
        if (entries.Count > 0)
        {
            entries[^1] = entry;
        }
    }

    private static bool LooksLikeMgcb(string text) =>
        text.Contains("/platform:", StringComparison.Ordinal)
        || text.Contains("/outputDir:", StringComparison.Ordinal);

    private static bool ContainsNul(byte[] bytes)
    {
        int limit = Math.Min(bytes.Length, 8192);
        for (int i = 0; i < limit; i++)
        {
            if (bytes[i] == 0)
            {
                return true;
            }
        }

        return false;
    }

    private static byte[] WithTrailingNewline(byte[] bytes, string newLine)
    {
        if (bytes.Length == 0)
        {
            return Utf8.GetBytes(newLine);
        }

        if (bytes[^1] == (byte)'\n')
        {
            return bytes;
        }

        byte[] nl = Utf8.GetBytes(newLine);
        byte[] prefixed = new byte[bytes.Length + nl.Length];
        bytes.CopyTo(prefixed, 0);
        nl.CopyTo(prefixed, bytes.Length);
        return prefixed;
    }

    private static void TryRestore(string path, byte[] original, Action<string, byte[]> writeBytes)
    {
        try
        {
            writeBytes(path, original);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
