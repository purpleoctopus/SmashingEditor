namespace SmashingEditor.Assets;

public static class AssetPathSafety
{
    public static bool IsInsideRoot(string fullPath, string root)
    {
        string rootFull = WithTrailingSeparator(Path.GetFullPath(root));
        string full = Path.GetFullPath(fullPath);
        return full.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase)
               || string.Equals(full, rootFull.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);
    }

    public static string WithTrailingSeparator(string path)
    {
        char sep = Path.DirectorySeparatorChar;
        return path.EndsWith(sep) ? path : path + sep;
    }

    public static string ToForwardSlashes(string path) => path.Replace('\\', '/');
}
