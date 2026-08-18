namespace SmashingEditor.Assets;

/// <summary>Default MGCB importer/processor names for MonoGame 3.8.5.1 DesktopGL.</summary>
public static class PipelineDefaults
{
    public const string TextureImporter = "TextureImporter";

    public const string TextureProcessor = "TextureProcessor";

    public const string ModelImporter = "OpenAssetImporter";

    public const string ModelProcessor = "ModelProcessor";

    public static bool TryGet(string extension, out string importer, out string processor)
    {
        string ext = Normalize(extension);
        switch (ext)
        {
            case ".png":
            case ".jpg":
            case ".jpeg":
                importer = TextureImporter;
                processor = TextureProcessor;
                return true;
            case ".gltf":
            case ".glb":
            case ".obj":
            case ".fbx":
                importer = ModelImporter;
                processor = ModelProcessor;
                return true;
            case ".fx":
                importer = "EffectImporter";
                processor = "EffectProcessor";
                return true;
            default:
                importer = string.Empty;
                processor = string.Empty;
                return false;
        }
    }

    public static (string Importer, string Processor)? Resolve(string extension, ProjectProfile? profile)
    {
        string ext = Normalize(extension);
        if (profile?.Pipeline is { Count: > 0 } pipeline)
        {
            foreach (PipelineMapping mapping in pipeline)
            {
                if (mapping.Extension is null)
                {
                    continue;
                }

                if (!string.Equals(Normalize(mapping.Extension), ext, StringComparison.Ordinal)
                    || string.IsNullOrWhiteSpace(mapping.Importer)
                    || string.IsNullOrWhiteSpace(mapping.Processor))
                {
                    continue;
                }

                return (mapping.Importer, mapping.Processor);
            }
        }

        return TryGet(ext, out string importer, out string processor) ? (importer, processor) : null;
    }

    public static string Normalize(string extension)
    {
        string ext = extension.Trim();
        if (ext.Length == 0)
        {
            return ext;
        }

        return ext.StartsWith('.') ? ext.ToLowerInvariant() : "." + ext.ToLowerInvariant();
    }
}
