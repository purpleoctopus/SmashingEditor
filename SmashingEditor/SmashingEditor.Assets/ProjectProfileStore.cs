using System.Text.Json;

namespace SmashingEditor.Assets;

/// <summary>
/// Loads <c>editor.profile.json</c> from beside a world file or its project. Malformed JSON
/// becomes placeholders plus a warning — never a thrown exception.
/// </summary>
public static class ProjectProfileStore
{
    /// <summary>
    /// Writes a default profile and <c>assets/</c> folder for a newly created world
    /// project, copying stock files from <c>Library/</c> when missing. Does not overwrite
    /// an existing profile. File → Save never calls this.
    /// </summary>
    public static string WriteScaffold(string projectDirectory)
    {
        string directory = Path.GetFullPath(projectDirectory);
        Directory.CreateDirectory(directory);
        string profilePath = Path.Combine(directory, ProjectProfile.FileName);
        if (!File.Exists(profilePath))
        {
            ProjectProfile profile = new()
            {
                AssetRoot = ProjectProfile.DefaultAssetRoot,
                SpriteExtensions = [".png", ".jpg", ".jpeg"],
                ModelExtensions = [.. ProjectProfile.DefaultModelExtensions],
                PixelsPerUnit = ProjectProfile.DefaultPixelsPerUnit,
            };
            string json = JsonSerializer.Serialize(profile, AssetJsonContext.Default.ProjectProfile);
            File.WriteAllText(profilePath, json);
            Directory.CreateDirectory(Path.Combine(directory, ProjectProfile.DefaultAssetRoot));
        }

        CopyLibrary(directory);
        return profilePath;
    }

    public static string AttachContentProject(string? worldPath, string? projectPath, string mgcbPath)
    {
        string full = Path.GetFullPath(mgcbPath);
        if (!File.Exists(full))
        {
            return $"attach mgcb: file not found ({full})";
        }

        if (!full.EndsWith(".mgcb", StringComparison.OrdinalIgnoreCase))
        {
            return "attach mgcb: pick a .mgcb file";
        }

        if (!TryProfilePath(worldPath, projectPath, out string profilePath, out string error))
        {
            return error;
        }

        ProjectProfile profile = LoadBeside(worldPath, projectPath, out _)
                                 ?? LoadOrCreate(profilePath);
        string relative = ToProfileRelative(profile.ProfileDirectory, full);
        profile.ContentProject = relative;
        Save(profilePath, profile);

        ContentProjectDocument? document = ContentProjectFile.TryLoad(full, out string loadError);
        if (document is null)
        {
            return $"attached {relative} ({loadError})";
        }

        if (!document.Writable)
        {
            return $"attached {relative} ({document.UnwritableReason})";
        }

        return $"attached {relative}";
    }

    public static string DetachContentProject(string? worldPath, string? projectPath)
    {
        string? profilePath = FindProfilePath(worldPath, projectPath);
        if (profilePath is null)
        {
            return "detach mgcb: no editor.profile.json beside the world";
        }

        ProjectProfile? profile = LoadBeside(worldPath, projectPath, out string message);
        if (profile is null)
        {
            return message;
        }

        if (string.IsNullOrWhiteSpace(profile.ContentProject))
        {
            return "no content project attached";
        }

        profile.ContentProject = null;
        Save(profilePath, profile);
        return "detached content project";
    }

    public static void Save(string profilePath, ProjectProfile profile)
    {
        string full = Path.GetFullPath(profilePath);
        profile.ProfileDirectory = Path.GetDirectoryName(full) ?? string.Empty;
        string json = JsonSerializer.Serialize(profile, AssetJsonContext.Default.ProjectProfile);
        File.WriteAllText(full, json);
    }

    public static string ToProfileRelative(string profileDirectory, string absolutePath)
    {
        string relative = Path.GetRelativePath(Path.GetFullPath(profileDirectory), Path.GetFullPath(absolutePath));
        return relative.Replace('\\', '/');
    }

    private static bool TryProfilePath(string? worldPath, string? projectPath, out string profilePath, out string error)
    {
        error = string.Empty;
        string? existing = FindProfilePath(worldPath, projectPath);
        if (existing is not null)
        {
            profilePath = existing;
            return true;
        }

        string? directory = projectPath is not null
            ? Path.GetDirectoryName(Path.GetFullPath(projectPath))
            : worldPath is not null
                ? Path.GetDirectoryName(Path.GetFullPath(worldPath))
                : null;
        if (string.IsNullOrEmpty(directory))
        {
            profilePath = string.Empty;
            error = "attach mgcb: save the project first";
            return false;
        }

        profilePath = WriteScaffold(directory);
        return true;
    }

    private static ProjectProfile LoadOrCreate(string profilePath)
    {
        return new ProjectProfile
        {
            AssetRoot = ProjectProfile.DefaultAssetRoot,
            SpriteExtensions = [".png", ".jpg", ".jpeg"],
            ModelExtensions = [.. ProjectProfile.DefaultModelExtensions],
            PixelsPerUnit = ProjectProfile.DefaultPixelsPerUnit,
            ProfileDirectory = Path.GetDirectoryName(Path.GetFullPath(profilePath)) ?? string.Empty
        };
    }

    public static ProjectProfile? LoadBeside(string? worldPath, string? projectPath, out string message)
    {
        string? profilePath = FindProfilePath(worldPath, projectPath);
        if (profilePath is null)
        {
            message =
                "no editor.profile.json beside the world; placeholders only. Add one next to the world file to preview assets.";
            return null;
        }

        try
        {
            string json = File.ReadAllText(profilePath);
            ProjectProfile? profile = JsonSerializer.Deserialize(json, AssetJsonContext.Default.ProjectProfile);
            if (profile is null)
            {
                message = $"profile {profilePath} was empty; using placeholders";
                return null;
            }

            profile.ProfileDirectory = Path.GetDirectoryName(Path.GetFullPath(profilePath)) ?? string.Empty;
            if (profile.PixelsPerUnit is float ppu && (!float.IsFinite(ppu) || ppu <= 0f))
            {
                profile.PixelsPerUnit = ProjectProfile.DefaultPixelsPerUnit;
                message = $"profile {profilePath} loaded (invalid pixelsPerUnit reset to {ProjectProfile.DefaultPixelsPerUnit})";
                return profile;
            }

            message = $"profile {profilePath}";
            return profile;
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            message = $"profile {profilePath} could not be read ({exception.Message}); using placeholders";
            return null;
        }
    }

    public static string? FindProfilePath(string? worldPath, string? projectPath)
    {
        string? besideWorld = ProfileInDirectory(worldPath is null ? null : Path.GetDirectoryName(Path.GetFullPath(worldPath)));
        if (besideWorld is not null)
        {
            return besideWorld;
        }

        return ProfileInDirectory(projectPath is null ? null : Path.GetDirectoryName(Path.GetFullPath(projectPath)));
    }

    private static string? ProfileInDirectory(string? directory)
    {
        if (string.IsNullOrEmpty(directory))
        {
            return null;
        }

        string path = Path.Combine(directory, ProjectProfile.FileName);
        return File.Exists(path) ? path : null;
    }

    private static void CopyLibrary(string projectDirectory)
    {
        string assetRoot = ProjectProfile.DefaultAssetRoot;
        string profilePath = Path.Combine(projectDirectory, ProjectProfile.FileName);
        if (File.Exists(profilePath))
        {
            try
            {
                string json = File.ReadAllText(profilePath);
                ProjectProfile? profile = JsonSerializer.Deserialize(json, AssetJsonContext.Default.ProjectProfile);
                if (profile is not null && !string.IsNullOrWhiteSpace(profile.AssetRoot))
                {
                    assetRoot = profile.AssetRoot.Trim();
                }
            }
            catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
            {
            }
        }

        StockLibrary.CopyInto(Path.Combine(projectDirectory, assetRoot));
    }
}
