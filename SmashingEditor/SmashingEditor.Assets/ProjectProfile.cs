using System.Text.Json.Serialization;

namespace SmashingEditor.Assets;

/// <summary>
/// Optional JSON beside a world file. Every field is optional; a missing file means placeholders.
/// Paths are relative to the profile file itself.
/// </summary>
public sealed class ProjectProfile
{
    public const string FileName = "editor.profile.json";

    public const string DefaultAssetRoot = "assets";

    public const float DefaultPixelsPerUnit = 100f;

    public static readonly string[] DefaultModelExtensions = [".gltf", ".glb", ".obj"];

    public string? AssetRoot { get; set; }

    public string? ContentProject { get; set; }

    public string? BuiltContentRoot { get; set; }

    public List<string>? SpriteExtensions { get; set; }

    public List<string>? ModelExtensions { get; set; }

    public List<string>? EffectExtensions { get; set; }

    public List<PipelineMapping>? Pipeline { get; set; }

    public float? PixelsPerUnit { get; set; }

    public bool? PreferBuiltContent { get; set; }

    /// <summary>Directory containing the profile file. Not serialized.</summary>
    [JsonIgnore]
    public string ProfileDirectory { get; set; } = string.Empty;

    public float ResolvedPixelsPerUnit =>
        PixelsPerUnit is float value && float.IsFinite(value) && value > 0f
            ? value
            : DefaultPixelsPerUnit;

    public IReadOnlyList<string> ResolvedSpriteExtensions =>
        HasExtensions(SpriteExtensions) ? SpriteExtensions! : [".png", ".jpg", ".jpeg"];

    public IReadOnlyList<string> ResolvedModelExtensions =>
        HasExtensions(ModelExtensions) ? ModelExtensions! : DefaultModelExtensions;

    public IReadOnlyList<string> ResolvedEffectExtensions =>
        HasExtensions(EffectExtensions) ? EffectExtensions! : [".mgfxo", ".fx"];

    public string ResolvedAssetRoot
    {
        get
        {
            string root = string.IsNullOrWhiteSpace(AssetRoot) ? DefaultAssetRoot : AssetRoot.Trim();
            return Path.GetFullPath(Path.Combine(ProfileDirectory, root));
        }
    }

    public string? ResolvedContentProject
    {
        get
        {
            if (string.IsNullOrWhiteSpace(ContentProject))
            {
                return null;
            }

            return Path.GetFullPath(Path.Combine(ProfileDirectory, ContentProject.Trim()));
        }
    }

    private static bool HasExtensions(List<string>? extensions)
    {
        if (extensions is null || extensions.Count == 0)
        {
            return false;
        }

        foreach (string extension in extensions)
        {
            if (!string.IsNullOrWhiteSpace(extension))
            {
                return true;
            }
        }

        return false;
    }
}
