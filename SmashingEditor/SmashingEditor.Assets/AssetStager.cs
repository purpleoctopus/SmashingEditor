namespace SmashingEditor.Assets;

public sealed class AssetStagePlan
{
    public required string SourcePath { get; init; }

    public required string DestinationPath { get; init; }

    public required bool AlreadyInRoot { get; init; }

    public required string AssetName { get; init; }

    public required AssetKind Kind { get; init; }

    public required IReadOnlyList<string> CopyFrom { get; init; }

    public required IReadOnlyList<string> CopyTo { get; init; }

    public required IReadOnlyList<string> MissingCompanions { get; init; }
}

/// <summary>Plans copy-or-reuse of an asset under the profile asset root. Does not write.</summary>
public static class AssetStager
{
    public static AssetStagePlan? TryPlan(
        string sourcePath,
        string? destinationDirectory,
        ProjectProfile profile,
        out string error)
    {
        error = string.Empty;
        if (!File.Exists(sourcePath))
        {
            error = $"import: file not found ({sourcePath})";
            return null;
        }

        AssetKind? kind = AssetClassifier.Classify(sourcePath, profile);
        if (kind is null)
        {
            error = $"import: unsupported extension '{Path.GetExtension(sourcePath)}'";
            return null;
        }

        string root = profile.ResolvedAssetRoot;
        Directory.CreateDirectory(root);
        string sourceFull = Path.GetFullPath(sourcePath);
        bool inRoot = AssetPathSafety.IsInsideRoot(sourceFull, root);
        string destMain;
        if (inRoot)
        {
            destMain = sourceFull;
        }
        else
        {
            if (string.IsNullOrWhiteSpace(destinationDirectory))
            {
                error = "import: choose a folder under the asset root";
                return null;
            }

            string destDir = Path.GetFullPath(destinationDirectory);
            if (!AssetPathSafety.IsInsideRoot(destDir, root))
            {
                error = "import: destination folder must be inside the asset root";
                return null;
            }

            destMain = Path.Combine(destDir, Path.GetFileName(sourceFull));
            if (File.Exists(destMain))
            {
                error = $"import: {destMain} already exists (not overwritten)";
                return null;
            }
        }

        List<string> companions = [];
        List<string> missing = [];
        if (kind == AssetKind.Model)
        {
            CompanionFiles.List(sourceFull, companions, missing);
        }

        List<string> copyFrom = [];
        List<string> copyTo = [];
        if (!inRoot)
        {
            copyFrom.Add(sourceFull);
            copyTo.Add(destMain);
            string sourceDir = Path.GetDirectoryName(sourceFull) ?? string.Empty;
            string destDir = Path.GetDirectoryName(destMain) ?? string.Empty;
            foreach (string companion in companions)
            {
                string relative = Path.GetRelativePath(sourceDir, companion);
                string dest = Path.GetFullPath(Path.Combine(destDir, relative));
                if (!AssetPathSafety.IsInsideRoot(dest, root))
                {
                    missing.Add(Path.GetFileName(companion) + " (would escape the asset root)");
                    continue;
                }

                if (File.Exists(dest))
                {
                    error = $"import: {dest} already exists (not overwritten)";
                    return null;
                }

                copyFrom.Add(companion);
                copyTo.Add(dest);
            }
        }

        return new AssetStagePlan
        {
            SourcePath = sourceFull,
            DestinationPath = destMain,
            AlreadyInRoot = inRoot,
            AssetName = AssetImportName.FromFile(destMain, root),
            Kind = kind.Value,
            CopyFrom = copyFrom,
            CopyTo = copyTo,
            MissingCompanions = missing
        };
    }

    public static void Execute(AssetStagePlan plan)
    {
        List<string> written = [];
        try
        {
            for (int i = 0; i < plan.CopyFrom.Count; i++)
            {
                string dest = plan.CopyTo[i];
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                File.Copy(plan.CopyFrom[i], dest);
                written.Add(dest);
            }
        }
        catch
        {
            for (int i = written.Count - 1; i >= 0; i--)
            {
                try
                {
                    File.Delete(written[i]);
                }
                catch (IOException)
                {
                }
            }

            throw;
        }
    }
}
