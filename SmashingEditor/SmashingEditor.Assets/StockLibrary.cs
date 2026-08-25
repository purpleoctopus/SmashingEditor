namespace SmashingEditor.Assets;

/// <summary>
/// Stock files under <c>Library/</c> copied into a world's asset root on File → New.
/// Layout matches <c>assets/</c> (<c>effects/diffuse.fx</c>, …). Existing dest files are kept.
/// </summary>
public static class StockLibrary
{
    public const string FolderName = "Library";

    public static string? FindRoot()
    {
        foreach (string seed in Seeds())
        {
            string? found = Walk(seed);
            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }

    public static bool TryRead(string relative, out string contents)
    {
        contents = string.Empty;
        string? root = FindRoot();
        if (root is null)
        {
            return false;
        }

        string path = Path.GetFullPath(Path.Combine(root, relative));
        string escaped = Path.GetRelativePath(root, path);
        if (escaped.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(escaped) || !File.Exists(path))
        {
            return false;
        }

        try
        {
            contents = File.ReadAllText(path);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public static void CopyInto(string assetRoot)
    {
        string? root = FindRoot();
        if (root is null)
        {
            return;
        }

        string destRoot = Path.GetFullPath(assetRoot);
        Directory.CreateDirectory(destRoot);
        foreach (string source in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            string name = Path.GetFileName(source);
            if (name.StartsWith('.'))
            {
                continue;
            }

            string relative = Path.GetRelativePath(root, source);
            string dest = Path.Combine(destRoot, relative);
            if (File.Exists(dest))
            {
                continue;
            }

            string? parent = Path.GetDirectoryName(dest);
            if (!string.IsNullOrEmpty(parent))
            {
                Directory.CreateDirectory(parent);
            }

            File.Copy(source, dest);
        }
    }

    private static IEnumerable<string> Seeds()
    {
        yield return AppContext.BaseDirectory;
        yield return Directory.GetCurrentDirectory();
    }

    private static string? Walk(string start)
    {
        if (string.IsNullOrWhiteSpace(start))
        {
            return null;
        }

        string? dir = Path.GetFullPath(start);
        for (int i = 0; i < 10 && dir is not null; i++)
        {
            string candidate = Path.Combine(dir, FolderName);
            if (IsLibrary(candidate))
            {
                return candidate;
            }

            dir = Path.GetDirectoryName(dir);
        }

        return null;
    }

    private static bool IsLibrary(string path) =>
        Directory.Exists(path)
        && Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories).Any();
}
