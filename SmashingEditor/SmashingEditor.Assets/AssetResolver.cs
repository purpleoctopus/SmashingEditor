namespace SmashingEditor.Assets;

/// <summary>
/// Maps an opaque scene <c>asset</c> string to a file under the profile's asset root.
/// Negative results are cached. Paths that escape the root are refused.
/// </summary>
public sealed class AssetResolver
{
    private readonly Dictionary<string, AssetResolveResult> _cache = new(StringComparer.Ordinal);

    public AssetResolver(ProjectProfile? profile)
    {
        Profile = profile;
    }

    public ProjectProfile? Profile { get; }

    public AssetResolveResult Resolve(string? asset, AssetKind kind)
    {
        if (string.IsNullOrWhiteSpace(asset))
        {
            return AssetResolveResult.Miss("unassigned");
        }

        string key = kind + "\n" + asset;
        if (_cache.TryGetValue(key, out AssetResolveResult cached))
        {
            return cached;
        }

        AssetResolveResult result = ResolveUncached(asset.Trim(), kind);
        _cache[key] = result;
        return result;
    }

    public void Clear() => _cache.Clear();

    private AssetResolveResult ResolveUncached(string asset, AssetKind kind)
    {
        if (Profile is null)
        {
            return AssetResolveResult.Miss("no profile");
        }

        if (asset.Contains(':') || Path.IsPathRooted(asset))
        {
            return AssetResolveResult.Miss($"asset '{asset}' is not a content-relative path");
        }

        string root = Profile.ResolvedAssetRoot;
        if (!Directory.Exists(root))
        {
            return AssetResolveResult.Miss($"asset root missing: {root}");
        }

        string rootFull = WithTrailingSeparator(Path.GetFullPath(root));
        IReadOnlyList<string> extensions = kind switch
        {
            AssetKind.Sprite => Profile.ResolvedSpriteExtensions,
            AssetKind.Model => Profile.ResolvedModelExtensions,
            AssetKind.Effect => Profile.ResolvedEffectExtensions,
            _ => []
        };

        string? tried = null;
        foreach (string rawExt in extensions)
        {
            if (string.IsNullOrWhiteSpace(rawExt))
            {
                continue;
            }

            string ext = rawExt.StartsWith('.') ? rawExt : "." + rawExt;
            string combined = Path.GetFullPath(Path.Combine(root, asset.Replace('/', Path.DirectorySeparatorChar) + ext));
            tried = combined;
            if (!IsInsideRoot(combined, rootFull))
            {
                return AssetResolveResult.Miss($"asset '{asset}' escapes the asset root");
            }

            if (File.Exists(combined))
            {
                return AssetResolveResult.Hit(combined);
            }
        }

        return AssetResolveResult.Miss(
            tried is null
                ? $"no extensions configured for {kind}"
                : $"missing {asset} (tried {tried})");
    }

    private static bool IsInsideRoot(string fullPath, string rootWithSeparator)
    {
        string full = Path.GetFullPath(fullPath);
        return full.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase)
               || string.Equals(full, rootWithSeparator.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);
    }

    private static string WithTrailingSeparator(string path)
    {
        char sep = Path.DirectorySeparatorChar;
        return path.EndsWith(sep) ? path : path + sep;
    }
}
