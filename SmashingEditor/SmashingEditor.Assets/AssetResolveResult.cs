namespace SmashingEditor.Assets;

public readonly struct AssetResolveResult
{
    public AssetResolveResult(bool found, string? path, string? reason)
    {
        Found = found;
        Path = path;
        Reason = reason;
    }

    public bool Found { get; }

    public string? Path { get; }

    public string? Reason { get; }

    public static AssetResolveResult Hit(string path) => new(true, path, null);

    public static AssetResolveResult Miss(string reason) => new(false, null, reason);
}
