using SmashingEditor.Core.Scenes;

namespace SmashingEditor.WorldCode;

public readonly struct WorldOpenResult
{
    public required WorldReadResult Read { get; init; }

    public required string FilePath { get; init; }

    public WorldProjectSession? Project { get; init; }
}

/// <summary>Open / save / new world files with validate-then-atomic-write.</summary>
public static class WorldPersistence
{
    public static WorldReadResult Open(string path)
    {
        string fullPath = Path.GetFullPath(path);
        if (!File.Exists(fullPath))
        {
            throw new WorldCodeFormatException(fullPath, 0, "File not found.");
        }

        return WorldCodeReader.ReadFile(fullPath);
    }

    public static WorldOpenResult OpenTarget(string path)
    {
        string fullPath = Path.GetFullPath(path);
        if (fullPath.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
        {
            WorldProjectSession project = WorldProject.Load(fullPath);
            string worldPath = project.WorldFiles[0];
            return new WorldOpenResult
            {
                Read = Open(worldPath),
                FilePath = worldPath,
                Project = project,
            };
        }

        WorldReadResult read = Open(fullPath);
        return new WorldOpenResult
        {
            Read = read,
            FilePath = fullPath,
            Project = WorldProject.TryFindNear(fullPath),
        };
    }

    public static string Save(string path, string originalText, SceneData scene, WorldFileLayout layout)
    {
        IReadOnlyList<string> errors = SceneValidator.Validate(scene);
        if (errors.Count > 0)
        {
            throw new WorldCodeFormatException(path, 0, "Scene is invalid: " + string.Join(" ", errors));
        }

        string fullPath = Path.GetFullPath(path);
        string proposed = WorldCodeWriter.Apply(originalText, scene, layout, fullPath);
        WorldReadResult verified = WorldCodeReader.Read(proposed, fullPath);
        if (!SceneEquivalence.AreEquivalent(scene, verified.Scene, out string mismatch))
        {
            throw new WorldCodeFormatException(fullPath, 0, "Save verification failed: " + mismatch);
        }

        AtomicTextFile.Write(fullPath, proposed);
        return proposed;
    }

    public static WorldReadResult CreateNew(string path, string namespaceName, SceneData? seed = null)
    {
        string fullPath = Path.GetFullPath(path);
        string className = WorldScaffolder.ToTypeName(Path.GetFileNameWithoutExtension(fullPath));
        string newLine = "\n";
        string text = WorldScaffolder.WorldFile(namespaceName, className, newLine);
        WorldReadResult read = WorldCodeReader.Read(text, fullPath);
        if (seed is not null && seed.Objects.Count > 0)
        {
            text = WorldCodeWriter.Apply(text, seed, read.Layout, fullPath);
            read = WorldCodeReader.Read(text, fullPath);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        string typesPath = WorldScaffolder.TypesPath(fullPath);
        if (!File.Exists(typesPath))
        {
            AtomicTextFile.Write(typesPath, WorldScaffolder.TypesFile(namespaceName, newLine));
        }

        AtomicTextFile.Write(fullPath, read.Text);
        return new WorldReadResult { Scene = read.Scene, Layout = read.Layout, Text = read.Text };
    }

    public static WorldOpenResult CreateProject(string path, string namespaceName, SceneData? seed = null)
    {
        WorldProjectTarget target = WorldScaffolder.ResolveProjectTarget(path, namespaceName);
        if (File.Exists(target.ProjectPath))
        {
            throw new WorldCodeFormatException(
                target.ProjectPath,
                0,
                "Project already exists; open the existing project.");
        }

        if (File.Exists(target.FirstWorldPath))
        {
            throw new WorldCodeFormatException(
                target.FirstWorldPath,
                0,
                "World file already exists; open the existing project.");
        }

        Directory.CreateDirectory(target.Directory);
        AtomicTextFile.Write(
            target.ProjectPath,
            WorldScaffolder.ProjectFile(
                target.AssemblyName,
                target.NamespaceName,
                Path.GetFileName(target.FirstWorldPath)));
        WorldReadResult created = CreateNew(target.FirstWorldPath, target.NamespaceName, seed);
        WorldRuntimeScaffolder.Ensure(
            target.Directory,
            target.NamespaceName,
            Path.GetFileName(target.ProjectPath));
        return new WorldOpenResult
        {
            Read = created,
            FilePath = target.FirstWorldPath,
            Project = WorldProject.Load(target.ProjectPath),
        };
    }

    /// <summary>
    /// Builds a world file in memory. Nothing is written until <see cref="Save"/>; the csproj is
    /// updated when the editor registers the new Scene compile after that save.
    /// </summary>
    public static WorldOpenResult DraftWorldFile(string projectDirectory, string className, string namespaceName)
    {
        string identifier = WorldScaffolder.ToTypeName(className);
        string fullPath = Path.Combine(Path.GetFullPath(projectDirectory), identifier + ".cs");
        if (File.Exists(fullPath))
        {
            throw new WorldCodeFormatException(fullPath, 0, "World file already exists.");
        }

        string text = WorldScaffolder.WorldFile(namespaceName, identifier);
        WorldReadResult read = WorldCodeReader.Read(text, fullPath);
        string? csproj = WorldProject.FindCsprojNear(projectDirectory);
        return new WorldOpenResult
        {
            Read = read,
            FilePath = fullPath,
            Project = csproj is null ? null : WorldProject.Load(csproj),
        };
    }

    public static WorldOpenResult AddWorldFile(string projectDirectory, string className, string namespaceName)
    {
        WorldOpenResult draft = DraftWorldFile(projectDirectory, className, namespaceName);
        Save(draft.FilePath, draft.Read.Text, draft.Read.Scene, draft.Read.Layout);
        string? csproj = WorldProject.FindCsprojNear(projectDirectory);
        if (csproj is not null)
        {
            WorldProjectFile.AddSceneCompile(csproj, Path.GetFileName(draft.FilePath));
        }

        return new WorldOpenResult
        {
            Read = WorldCodeReader.ReadFile(draft.FilePath),
            FilePath = draft.FilePath,
            Project = csproj is null ? null : WorldProject.Load(csproj),
        };
    }
}
