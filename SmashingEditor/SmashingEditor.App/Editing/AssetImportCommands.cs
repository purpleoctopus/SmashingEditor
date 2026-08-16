using SmashingEditor.Assets;
using SmashingEditor.Core.Scenes;
using SmashingEditor.WorldCode;

namespace SmashingEditor.App;

internal readonly record struct AssetImportOutcome(
    bool Placed,
    string Message,
    string? MgcbPreview,
    string? MgcbPath,
    AssetStagePlan? Plan);

/// <summary>Classify, copy, optionally register, then place — copy/classify failures leave no object.</summary>
internal static class AssetImportCommands
{
    public static ProjectProfile? TryLoadProfile(EditorSceneState scene, out string message)
    {
        if (WorldFileCommands.NeedsProjectFolder(scene))
        {
            message = "import: save the project first";
            return null;
        }

        ProjectProfile? profile = ProjectProfileStore.LoadBeside(
            scene.FilePath,
            scene.Project?.ProjectPath,
            out message);
        if (profile is null)
        {
            return null;
        }

        return profile;
    }

    public static AssetImportOutcome Plan(
        string sourcePath,
        string? destinationDirectory,
        AssetKind expectedKind,
        ProjectProfile profile)
    {
        AssetKind? kind = AssetClassifier.Classify(sourcePath, profile);
        if (kind is null)
        {
            return Fail($"import: unsupported extension '{Path.GetExtension(sourcePath)}'");
        }

        if (kind != expectedKind)
        {
            string want = expectedKind == AssetKind.Model ? "mesh" : "sprite";
            string got = kind == AssetKind.Model ? "mesh" : "sprite";
            return Fail($"import: that file is a {got}; use Import {(want == "mesh" ? "Sprite" : "Mesh")}");
        }

        AssetStagePlan? plan = AssetStager.TryPlan(sourcePath, destinationDirectory, profile, out string error);
        if (plan is null)
        {
            return Fail(error);
        }

        return new AssetImportOutcome(false, string.Empty, null, null, plan);
    }

    public static bool NeedsDestination(string sourcePath, ProjectProfile profile)
    {
        if (!File.Exists(sourcePath))
        {
            return false;
        }

        return !AssetPathSafety.IsInsideRoot(Path.GetFullPath(sourcePath), profile.ResolvedAssetRoot);
    }

    public static string DefaultDestination(ProjectProfile profile, AssetKind kind)
    {
        string root = profile.ResolvedAssetRoot;
        Directory.CreateDirectory(root);
        string folder = kind == AssetKind.Model ? "models" : "sprites";
        string preferred = Path.Combine(root, folder);
        return Directory.Exists(preferred) ? preferred : root;
    }

    public static AssetImportOutcome Execute(
        AssetStagePlan plan,
        EditorSceneState scene,
        Vector3Data position,
        ProjectProfile profile,
        bool writeContentProject)
    {
        try
        {
            AssetStager.Execute(plan);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return Fail($"import: copy failed ({exception.Message})");
        }

        SceneObjectKind objectKind = plan.Kind == AssetKind.Sprite
            ? SceneObjectKind.Sprite
            : SceneObjectKind.Mesh;
        SceneObject obj = scene.PlaceImported(objectKind, position, plan.AssetName);

        string message = $"imported {obj.Id} asset {plan.AssetName}";
        if (plan.MissingCompanions.Count > 0)
        {
            message += "; missing " + string.Join(", ", plan.MissingCompanions);
        }

        if (!writeContentProject)
        {
            return new AssetImportOutcome(true, message, null, null, plan);
        }

        string? mgcbPath = profile.ResolvedContentProject;
        if (mgcbPath is null)
        {
            return new AssetImportOutcome(true, message, null, null, plan);
        }

        ContentProjectDocument? document = ContentProjectFile.TryLoad(mgcbPath, out string loadError);
        if (document is null)
        {
            return new AssetImportOutcome(true, message + $"; {loadError}", null, null, plan);
        }

        if (!document.Writable)
        {
            return new AssetImportOutcome(
                true,
                message + "; " + (document.UnwritableReason ?? "content project not writable"),
                null,
                null,
                plan);
        }

        string beginPath = ContentProjectFile.BeginPathFor(document.Path, plan.DestinationPath);
        if (ContentProjectFile.Contains(document, beginPath))
        {
            return new AssetImportOutcome(true, message + $"; already registered: {beginPath}", null, null, plan);
        }

        (string Importer, string Processor)? mapping = PipelineDefaults.Resolve(
            Path.GetExtension(plan.DestinationPath),
            profile);
        if (mapping is null)
        {
            return new AssetImportOutcome(true, message + "; no MGCB importer for this extension", null, null, plan);
        }

        string registered = ContentProjectFile.Append(
            document,
            beginPath,
            mapping.Value.Importer,
            mapping.Value.Processor,
            ContentProjectFile.DefaultParameters(plan.Kind),
            AtomicTextFile.WriteBytes);
        return new AssetImportOutcome(true, message + "; " + registered, null, null, plan);
    }

    public static string PreviewMgcbBlock(AssetStagePlan plan, ProjectProfile profile, out string? mgcbPath)
    {
        mgcbPath = profile.ResolvedContentProject;
        if (mgcbPath is null)
        {
            return string.Empty;
        }

        (string Importer, string Processor)? mapping = PipelineDefaults.Resolve(
            Path.GetExtension(plan.DestinationPath),
            profile);
        if (mapping is null)
        {
            return string.Empty;
        }

        string beginPath = ContentProjectFile.BeginPathFor(mgcbPath, plan.DestinationPath);
        return ContentProjectFile.BuildEntry(
            beginPath,
            mapping.Value.Importer,
            mapping.Value.Processor,
            ContentProjectFile.DefaultParameters(plan.Kind),
            "\n");
    }

    public static bool NeedsMgcbConfirm(AssetStagePlan plan, ProjectProfile profile, ISet<string> confirmed)
    {
        string? mgcbPath = profile.ResolvedContentProject;
        if (mgcbPath is null || confirmed.Contains(Path.GetFullPath(mgcbPath)))
        {
            return false;
        }

        ContentProjectDocument? document = ContentProjectFile.TryLoad(mgcbPath, out _);
        if (document is null || !document.Writable)
        {
            return false;
        }

        string beginPath = ContentProjectFile.BeginPathFor(document.Path, plan.DestinationPath);
        return !ContentProjectFile.Contains(document, beginPath);
    }

    public static string Filter(ProjectProfile profile, AssetKind kind)
    {
        IReadOnlyList<string> extensions = kind == AssetKind.Model
            ? profile.ResolvedModelExtensions
            : profile.ResolvedSpriteExtensions;
        string patterns = string.Join(' ', extensions.Select(ext => "*" + PipelineDefaults.Normalize(ext)));
        string label = kind == AssetKind.Model ? "Meshes" : "Sprites";
        return $"{label} | {patterns}";
    }

    private static AssetImportOutcome Fail(string message) =>
        new(false, message, null, null, null);
}
