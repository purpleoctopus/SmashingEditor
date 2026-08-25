namespace SmashingEditor.Assets;

/// <summary>Lists and creates files under a profile <c>assetRoot</c>. Never walks above that root.</summary>
public static class AssetBrowser
{
    public static bool TryList(string? assetRoot, out AssetBrowserNode? root, out string message)
    {
        root = null;
        if (string.IsNullOrWhiteSpace(assetRoot))
        {
            message = "No project profile — open a world project to browse assets.";
            return false;
        }

        string full = Path.GetFullPath(assetRoot);
        if (!Directory.Exists(full))
        {
            message = "Asset folder is missing.";
            return false;
        }

        root = ReadDirectory(full, full, isRoot: true);
        message = string.Empty;
        return true;
    }

    /// <summary>
    /// Asset-root ids for files of <paramref name="kind"/> (extension stripped). Companion
    /// <c>.bin</c> buffers and other unclassified files are omitted.
    /// </summary>
    public static List<string> ListIds(string? assetRoot, ProjectProfile? profile, AssetKind kind)
    {
        List<string> ids = [];
        if (!TryList(assetRoot, out AssetBrowserNode? root, out _) || root is null)
        {
            return ids;
        }

        CollectIds(root, profile, kind, ids);
        ids.Sort(StringComparer.OrdinalIgnoreCase);
        return ids;
    }

    private static void CollectIds(
        AssetBrowserNode node,
        ProjectProfile? profile,
        AssetKind kind,
        List<string> ids)
    {
        foreach (AssetBrowserNode child in node.Children)
        {
            if (child.IsDirectory)
            {
                CollectIds(child, profile, kind, ids);
                continue;
            }

            if (AssetClassifier.Classify(child.RelativePath, profile) != kind)
            {
                continue;
            }

            string id = ToAssetName(child.RelativePath, isDirectory: false);
            if (id.Length == 0)
            {
                continue;
            }

            if (!ids.Exists(existing => string.Equals(existing, id, StringComparison.OrdinalIgnoreCase)))
            {
                ids.Add(id);
            }
        }
    }

    public static bool TryCreateFolder(
        string assetRoot,
        string? parentRelative,
        string name,
        out string relativePath,
        out string error)
    {
        relativePath = string.Empty;
        if (!TryResolveCreatePath(assetRoot, parentRelative, name, out string dest, out relativePath, out error))
        {
            return false;
        }

        if (File.Exists(dest) || Directory.Exists(dest))
        {
            error = $"new folder: already exists ({relativePath})";
            relativePath = string.Empty;
            return false;
        }

        Directory.CreateDirectory(dest);
        error = string.Empty;
        return true;
    }

    public static bool TryCreateEmptyFile(
        string assetRoot,
        string? parentRelative,
        string name,
        out string relativePath,
        out string error)
    {
        relativePath = string.Empty;
        if (!TryResolveCreatePath(assetRoot, parentRelative, name, out string dest, out relativePath, out error))
        {
            return false;
        }

        if (File.Exists(dest) || Directory.Exists(dest))
        {
            error = $"new file: already exists ({relativePath})";
            relativePath = string.Empty;
            return false;
        }

        string? directory = Path.GetDirectoryName(dest);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllBytes(dest, []);
        error = string.Empty;
        return true;
    }

    public static bool TryValidateNewName(string? name, out string trimmed, out string error)
    {
        trimmed = (name ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            error = "name is empty";
            return false;
        }

        if (trimmed is "." or "..")
        {
            error = "name must be a single path segment";
            return false;
        }

        if (trimmed.Contains('/') || trimmed.Contains('\\'))
        {
            error = "name must be a single path segment";
            return false;
        }

        foreach (char invalid in Path.GetInvalidFileNameChars())
        {
            if (trimmed.Contains(invalid))
            {
                error = "name must be a single path segment";
                return false;
            }
        }

        error = string.Empty;
        return true;
    }

    public static string ParentDirectory(string? relativePath, bool isDirectory)
    {
        if (string.IsNullOrEmpty(relativePath))
        {
            return string.Empty;
        }

        string path = AssetPathSafety.ToForwardSlashes(relativePath).Trim('/');
        if (isDirectory)
        {
            return path;
        }

        int slash = path.LastIndexOf('/');
        return slash < 0 ? string.Empty : path[..slash];
    }

    /// <summary>
    /// Moves a file or folder to another directory under <paramref name="assetRoot"/>.
    /// Does not overwrite, escape the root, or move a folder into itself.
    /// </summary>
    public static bool TryMove(
        string assetRoot,
        string sourceRelative,
        string? destinationFolderRelative,
        out string destinationRelative,
        out string error)
    {
        destinationRelative = string.Empty;
        if (!TryResolveExisting(assetRoot, sourceRelative, out string sourceFull, out _, out bool isDirectory, out error))
        {
            return false;
        }

        string root = Path.GetFullPath(assetRoot);
        if (!TryResolveParent(root, destinationFolderRelative, out string parentFull, out string parentRel, out error))
        {
            return false;
        }

        string name = Path.GetFileName(sourceFull);
        string destFull = Path.GetFullPath(Path.Combine(parentFull, name));
        if (!AssetPathSafety.IsInsideRoot(destFull, root) || PathsEqual(destFull, root))
        {
            error = "move: destination escapes the asset root";
            return false;
        }

        destinationRelative = string.IsNullOrEmpty(parentRel) ? name : parentRel + "/" + name;
        if (PathsEqual(sourceFull, destFull))
        {
            error = string.Empty;
            return true;
        }

        if (isDirectory && IsIntoSelf(sourceFull, destFull))
        {
            error = "move: cannot move a folder into itself";
            destinationRelative = string.Empty;
            return false;
        }

        if (File.Exists(destFull) || Directory.Exists(destFull))
        {
            error = $"move: already exists ({destinationRelative})";
            destinationRelative = string.Empty;
            return false;
        }

        return TryRelocate(sourceFull, destFull, isDirectory, "move", ref destinationRelative, out error);
    }

    public static bool TryRename(
        string assetRoot,
        string sourceRelative,
        string newName,
        out string destinationRelative,
        out string error)
    {
        destinationRelative = string.Empty;
        if (!TryValidateNewName(newName, out string trimmed, out error))
        {
            return false;
        }

        if (!TryResolveExisting(assetRoot, sourceRelative, out string sourceFull, out _, out bool isDirectory, out error))
        {
            return false;
        }

        string root = Path.GetFullPath(assetRoot);
        string parentFull = Path.GetDirectoryName(sourceFull) ?? root;
        string destFull = Path.GetFullPath(Path.Combine(parentFull, trimmed));
        if (!AssetPathSafety.IsInsideRoot(destFull, root) || PathsEqual(destFull, root))
        {
            error = "rename: destination escapes the asset root";
            return false;
        }

        string parentRel = ContainingDirectory(sourceRelative);
        destinationRelative = string.IsNullOrEmpty(parentRel) ? trimmed : parentRel + "/" + trimmed;
        if (PathsEqual(sourceFull, destFull))
        {
            error = string.Empty;
            return true;
        }

        if (File.Exists(destFull) || Directory.Exists(destFull))
        {
            error = $"rename: already exists ({destinationRelative})";
            destinationRelative = string.Empty;
            return false;
        }

        return TryRelocate(sourceFull, destFull, isDirectory, "rename", ref destinationRelative, out error);
    }

    public static bool TryDelete(string assetRoot, string relativePath, out string error)
    {
        if (!TryResolveExisting(assetRoot, relativePath, out string full, out _, out bool isDirectory, out error))
        {
            return false;
        }

        try
        {
            if (isDirectory)
            {
                Directory.Delete(full, recursive: true);
            }
            else
            {
                File.Delete(full);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            error = $"delete: {exception.Message}";
            return false;
        }

        error = string.Empty;
        return true;
    }

    public static string ContainingDirectory(string? relativePath)
    {
        if (string.IsNullOrEmpty(relativePath))
        {
            return string.Empty;
        }

        string path = AssetPathSafety.ToForwardSlashes(relativePath).Trim('/');
        int slash = path.LastIndexOf('/');
        return slash < 0 ? string.Empty : path[..slash];
    }

    /// <summary>
    /// Scene <c>asset</c> string for a browser path: folders keep their relative path; files drop the extension.
    /// </summary>
    public static string ToAssetName(string relativePath, bool isDirectory)
    {
        string path = AssetPathSafety.ToForwardSlashes(relativePath ?? string.Empty).Trim('/');
        if (path.Length == 0)
        {
            return string.Empty;
        }

        if (isDirectory)
        {
            return path;
        }

        string directory = ContainingDirectory(path);
        string stem = Path.GetFileNameWithoutExtension(path);
        return string.IsNullOrEmpty(directory) ? stem : directory + "/" + stem;
    }

    /// <summary>
    /// Rewrites a scene asset string after a file or folder under <c>assetRoot</c> moved or was renamed.
    /// Returns the original string when it does not refer to that path.
    /// </summary>
    public static string RewriteAsset(
        string asset,
        string sourceRelative,
        string destinationRelative,
        bool isDirectory)
    {
        if (string.IsNullOrWhiteSpace(asset))
        {
            return asset;
        }

        string current = AssetPathSafety.ToForwardSlashes(asset).Trim('/');
        string fromFile = AssetPathSafety.ToForwardSlashes(sourceRelative).Trim('/');
        string toFile = AssetPathSafety.ToForwardSlashes(destinationRelative).Trim('/');
        if (!isDirectory && string.Equals(current, fromFile, StringComparison.OrdinalIgnoreCase))
        {
            return toFile;
        }

        string from = ToAssetName(sourceRelative, isDirectory);
        string to = ToAssetName(destinationRelative, isDirectory);
        if (from.Length == 0)
        {
            return asset;
        }

        if (string.Equals(current, from, StringComparison.OrdinalIgnoreCase))
        {
            return to;
        }

        if (isDirectory && current.StartsWith(from + "/", StringComparison.OrdinalIgnoreCase))
        {
            return to + current[from.Length..];
        }

        return asset;
    }

    private static bool TryResolveCreatePath(
        string assetRoot,
        string? parentRelative,
        string name,
        out string destination,
        out string relativePath,
        out string error)
    {
        destination = string.Empty;
        relativePath = string.Empty;
        if (!TryValidateNewName(name, out string trimmed, out error))
        {
            return false;
        }

        string root = Path.GetFullPath(assetRoot);
        if (!TryResolveParent(root, parentRelative, out string parentFull, out string parentRel, out error))
        {
            return false;
        }

        destination = Path.GetFullPath(Path.Combine(parentFull, trimmed));
        if (!AssetPathSafety.IsInsideRoot(destination, root))
        {
            error = "path escapes the asset root";
            destination = string.Empty;
            return false;
        }

        relativePath = string.IsNullOrEmpty(parentRel)
            ? trimmed
            : parentRel + "/" + trimmed;
        error = string.Empty;
        return true;
    }

    private static bool TryResolveParent(
        string root,
        string? parentRelative,
        out string parentFull,
        out string parentRel,
        out string error)
    {
        parentFull = root;
        parentRel = string.Empty;
        error = string.Empty;
        if (!Directory.Exists(root))
        {
            error = "Asset folder is missing.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(parentRelative))
        {
            return true;
        }

        string combined = Path.GetFullPath(
            Path.Combine(root, parentRelative.Replace('/', Path.DirectorySeparatorChar)));
        if (File.Exists(combined) && !Directory.Exists(combined))
        {
            combined = Path.GetDirectoryName(combined) ?? root;
        }

        if (!AssetPathSafety.IsInsideRoot(combined, root))
        {
            error = "parent escapes the asset root";
            return false;
        }

        if (!Directory.Exists(combined))
        {
            error = "parent folder is missing";
            return false;
        }

        parentFull = combined;
        parentRel = PathsEqual(combined, root)
            ? string.Empty
            : AssetPathSafety.ToForwardSlashes(Path.GetRelativePath(root, combined)).Trim('/');
        return true;
    }

    private static bool TryResolveExisting(
        string assetRoot,
        string? relativePath,
        out string fullPath,
        out string relative,
        out bool isDirectory,
        out string error)
    {
        fullPath = string.Empty;
        relative = string.Empty;
        isDirectory = false;
        string root = Path.GetFullPath(assetRoot);
        relative = AssetPathSafety.ToForwardSlashes(relativePath ?? string.Empty).Trim('/');
        if (relative.Length == 0)
        {
            error = "cannot modify the asset root";
            return false;
        }

        fullPath = Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
        if (!AssetPathSafety.IsInsideRoot(fullPath, root) || PathsEqual(fullPath, root))
        {
            error = "path escapes the asset root";
            fullPath = string.Empty;
            relative = string.Empty;
            return false;
        }

        isDirectory = Directory.Exists(fullPath);
        if (!isDirectory && !File.Exists(fullPath))
        {
            error = "path is missing";
            fullPath = string.Empty;
            relative = string.Empty;
            return false;
        }

        error = string.Empty;
        return true;
    }

    private static bool IsIntoSelf(string sourceFull, string destFull)
    {
        string sourcePrefix = AssetPathSafety.WithTrailingSeparator(sourceFull);
        return AssetPathSafety.WithTrailingSeparator(destFull).StartsWith(sourcePrefix, StringComparison.OrdinalIgnoreCase)
               || AssetPathSafety.IsInsideRoot(destFull, sourceFull);
    }

    private static bool TryRelocate(
        string sourceFull,
        string destFull,
        bool isDirectory,
        string verb,
        ref string destinationRelative,
        out string error)
    {
        try
        {
            if (isDirectory)
            {
                Directory.Move(sourceFull, destFull);
            }
            else
            {
                File.Move(sourceFull, destFull);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            error = $"{verb}: {exception.Message}";
            destinationRelative = string.Empty;
            return false;
        }

        error = string.Empty;
        return true;
    }

    private static AssetBrowserNode ReadDirectory(string fullPath, string root, bool isRoot)
    {
        string relative = isRoot
            ? string.Empty
            : AssetPathSafety.ToForwardSlashes(Path.GetRelativePath(root, fullPath)).Trim('/');
        List<AssetBrowserNode> children = [];

        foreach (string directory in Directory.GetDirectories(fullPath).OrderBy(path => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase))
        {
            string name = Path.GetFileName(directory);
            if (ShouldSkip(name) || !AssetPathSafety.IsInsideRoot(directory, root))
            {
                continue;
            }

            children.Add(ReadDirectory(directory, root, isRoot: false));
        }

        foreach (string file in Directory.GetFiles(fullPath).OrderBy(path => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase))
        {
            string name = Path.GetFileName(file);
            if (ShouldSkip(name) || !AssetPathSafety.IsInsideRoot(file, root))
            {
                continue;
            }

            children.Add(new AssetBrowserNode
            {
                Name = name,
                RelativePath = AssetPathSafety.ToForwardSlashes(Path.GetRelativePath(root, file)).Trim('/'),
                IsDirectory = false
            });
        }

        return new AssetBrowserNode
        {
            Name = isRoot ? new DirectoryInfo(fullPath).Name : Path.GetFileName(fullPath),
            RelativePath = relative,
            IsDirectory = true,
            Children = children
        };
    }

    private static bool ShouldSkip(string name)
    {
        if (name.Length == 0 || name[0] == '.')
        {
            return true;
        }

        if (name.Equals("bin", StringComparison.OrdinalIgnoreCase)
            || name.Equals("obj", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return name.EndsWith(".mgcb", StringComparison.OrdinalIgnoreCase);
    }

    private static bool PathsEqual(string left, string right) =>
        string.Equals(Path.GetFullPath(left), Path.GetFullPath(right), StringComparison.OrdinalIgnoreCase);
}

public sealed class AssetBrowserNode
{
    public required string Name { get; init; }

    public required string RelativePath { get; init; }

    public required bool IsDirectory { get; init; }

    public IReadOnlyList<AssetBrowserNode> Children { get; init; } = [];
}
