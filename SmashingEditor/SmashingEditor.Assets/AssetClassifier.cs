namespace SmashingEditor.Assets;

public static class AssetClassifier
{
    public static AssetKind? Classify(string path, ProjectProfile? profile)
    {
        string ext = PipelineDefaults.Normalize(Path.GetExtension(path));
        if (ext.Length == 0)
        {
            return null;
        }

        IReadOnlyList<string> sprites = profile?.ResolvedSpriteExtensions ?? [".png", ".jpg", ".jpeg"];
        IReadOnlyList<string> models = profile?.ResolvedModelExtensions ?? ProjectProfile.DefaultModelExtensions;
        if (ContainsExtension(sprites, ext))
        {
            return AssetKind.Sprite;
        }

        if (ContainsExtension(models, ext))
        {
            return AssetKind.Model;
        }

        IReadOnlyList<string> effects = profile?.ResolvedEffectExtensions ?? [".mgfxo", ".fx"];
        if (ContainsExtension(effects, ext))
        {
            return AssetKind.Effect;
        }

        return null;
    }

    private static bool ContainsExtension(IReadOnlyList<string> extensions, string ext)
    {
        for (int i = 0; i < extensions.Count; i++)
        {
            if (string.Equals(PipelineDefaults.Normalize(extensions[i]), ext, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
