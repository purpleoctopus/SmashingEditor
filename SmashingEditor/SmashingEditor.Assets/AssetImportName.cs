namespace SmashingEditor.Assets;

/// <summary>
/// Scene <c>asset</c> string: path relative to <c>assetRoot</c>, forward slashes, no extension.
/// </summary>
public static class AssetImportName
{
    public static string FromFile(string filePath, string assetRoot)
    {
        string full = Path.GetFullPath(filePath);
        string root = Path.GetFullPath(assetRoot);
        string relative = Path.GetRelativePath(root, full);
        string withoutExt = Path.Combine(
            Path.GetDirectoryName(relative) ?? string.Empty,
            Path.GetFileNameWithoutExtension(relative));
        return AssetPathSafety.ToForwardSlashes(withoutExt).Trim('/');
    }
}
