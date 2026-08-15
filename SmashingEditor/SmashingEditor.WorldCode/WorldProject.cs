namespace SmashingEditor.WorldCode;

/// <summary>
/// A game-owned class library that holds world files. Discovery reads <c>Compile</c> items
/// marked <c>Category=Scene</c> from the csproj — never MSBuild, never <c>Assembly.LoadFile</c>.
/// </summary>
public sealed class WorldProjectSession
{
    public required string ProjectPath { get; init; }

    public required string Directory { get; init; }

    public required IReadOnlyList<string> WorldFiles { get; init; }

    public string DisplayName => Path.GetFileNameWithoutExtension(ProjectPath);
}

public static class WorldProject
{
    public static WorldProjectSession Load(string projectPath)
    {
        string fullPath = Path.GetFullPath(projectPath);
        if (!File.Exists(fullPath))
        {
            throw new WorldCodeFormatException(fullPath, 0, "Project file not found.");
        }

        string directory = Path.GetDirectoryName(fullPath)
                           ?? throw new WorldCodeFormatException(fullPath, 0, "Project has no directory.");
        IReadOnlyList<string> worlds = ListWorldFiles(fullPath);
        if (worlds.Count == 0)
        {
            throw new WorldCodeFormatException(
                fullPath,
                0,
                "No world files found (Compile items with <Category>Scene</Category>).");
        }

        return new WorldProjectSession
        {
            ProjectPath = fullPath,
            Directory = directory,
            WorldFiles = worlds,
        };
    }

    public static WorldProjectSession? TryFindNear(string path)
    {
        string? projectPath = FindCsprojNear(path);
        if (projectPath is null)
        {
            return null;
        }

        try
        {
            return Load(projectPath);
        }
        catch (WorldCodeFormatException)
        {
            return null;
        }
    }

    public static IReadOnlyList<string> ListWorldFiles(string projectPathOrDirectory)
    {
        string full = Path.GetFullPath(projectPathOrDirectory);
        string? csproj = full.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)
            ? full
            : FindCsprojNear(full);

        if (csproj is not null && File.Exists(csproj))
        {
            IReadOnlyList<string> fromProject = WorldProjectFile.ReadSceneFiles(csproj);
            if (fromProject.Count > 0)
            {
                return fromProject;
            }

            string? directory = Path.GetDirectoryName(csproj);
            return directory is null ? [] : ListByGlob(directory);
        }

        return Directory.Exists(full) ? ListByGlob(full) : [];
    }

    private static IReadOnlyList<string> ListByGlob(string directory)
    {
        List<string> worlds = [];
        CollectWorldFiles(directory, worlds);
        worlds.Sort(StringComparer.OrdinalIgnoreCase);
        return worlds;
    }

    public static int IndexOf(WorldProjectSession project, string worldPath)
    {
        string full = Path.GetFullPath(worldPath);
        for (int i = 0; i < project.WorldFiles.Count; i++)
        {
            if (string.Equals(project.WorldFiles[i], full, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    public static string? FindCsprojNear(string path)
    {
        string full = Path.GetFullPath(path);
        if (full.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase) && File.Exists(full))
        {
            return full;
        }

        string? directory = Directory.Exists(full)
            ? full
            : Path.GetDirectoryName(full);

        for (int depth = 0; depth < 3 && directory is not null; depth++)
        {
            string[] projects = Directory.GetFiles(directory, "*.csproj");
            if (projects.Length == 1)
            {
                return projects[0];
            }

            if (projects.Length > 1)
            {
                string folderName = Path.GetFileName(directory);
                foreach (string project in projects)
                {
                    if (string.Equals(
                            Path.GetFileNameWithoutExtension(project),
                            folderName,
                            StringComparison.OrdinalIgnoreCase))
                    {
                        return project;
                    }
                }

                foreach (string project in projects)
                {
                    if (Path.GetFileName(project).Contains("World", StringComparison.OrdinalIgnoreCase))
                    {
                        return project;
                    }
                }

                Array.Sort(projects, StringComparer.OrdinalIgnoreCase);
                return projects[0];
            }

            directory = Path.GetDirectoryName(directory);
        }

        return null;
    }

    private static void CollectWorldFiles(string directory, List<string> worlds)
    {
        foreach (string file in Directory.EnumerateFiles(directory, "*.cs"))
        {
            if (WorldCodeReader.LooksLikeWorldFile(file))
            {
                worlds.Add(file);
            }
        }

        foreach (string child in Directory.EnumerateDirectories(directory))
        {
            string name = Path.GetFileName(child);
            if (name.Equals("bin", StringComparison.OrdinalIgnoreCase)
                || name.Equals("obj", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            // A nested .csproj is a different project (e.g. SampleWorld copied into a game repo).
            if (Directory.EnumerateFiles(child, "*.csproj").Any())
            {
                continue;
            }

            CollectWorldFiles(child, worlds);
        }
    }
}
