using System.Globalization;
using SmashingEditor.Assets;
using SmashingEditor.Core.Scenes;
using SmashingEditor.WorldCode;

namespace SmashingEditor.App;

internal static class WorldFileCommands
{
    public static string Execute(string[] parts, EditorSceneState scene)
    {
        string verb = parts[0];
        bool force = verb.EndsWith('!');
        string name = force ? verb[..^1] : verb;
        return Guard(() => ExecuteCore(parts, scene, name, force, verb));
    }

    public static bool IsWorldVerb(string verb)
    {
        string name = verb.EndsWith('!') ? verb[..^1] : verb;
        return name.Equals("open", StringComparison.OrdinalIgnoreCase)
               || name.Equals("save", StringComparison.OrdinalIgnoreCase)
               || name.Equals("saveall", StringComparison.OrdinalIgnoreCase)
               || name.Equals("saveas", StringComparison.OrdinalIgnoreCase)
               || name.Equals("new", StringComparison.OrdinalIgnoreCase)
               || name.Equals("newworld", StringComparison.OrdinalIgnoreCase)
               || name.Equals("world", StringComparison.OrdinalIgnoreCase)
               || name.Equals("worlds", StringComparison.OrdinalIgnoreCase)
               || name.Equals("export", StringComparison.OrdinalIgnoreCase);
    }

    public static bool NeedsProjectFolder(EditorSceneState scene) =>
        scene.FilePath is null || scene.SourceText is null || scene.Layout is null;

    public static string Save(EditorSceneState scene) => Guard(() =>
    {
        if (NeedsProjectFolder(scene))
        {
            return "no world file open; use saveas <folder>";
        }

        scene.SaveCurrent();
        return $"saved {scene.FilePath}";
    });

    public static string SaveAll(EditorSceneState scene) => Guard(() =>
    {
        IReadOnlyList<string> saved = scene.SaveAllDirty();
        if (saved.Count == 0)
        {
            return "nothing to save";
        }

        return saved.Count == 1
            ? $"saved {saved[0]}"
            : $"saved {saved.Count} worlds: {string.Join(", ", saved.Select(Path.GetFileName))}";
    });

    public static string SwitchToIndex(EditorSceneState scene, int index) => Guard(() =>
    {
        if (scene.Project is null)
        {
            return "no world project open; open a .csproj";
        }

        IReadOnlyList<string> files = scene.WorldFiles;
        if (index < 0 || index >= files.Count)
        {
            return $"world index {index + 1} is out of range";
        }

        return SwitchToPath(scene, files[index]);
    });

    public static string SwitchRelative(EditorSceneState scene, int delta) => Guard(() =>
    {
        if (scene.Project is null || scene.WorldFiles.Count == 0)
        {
            return "no world project open; open a .csproj";
        }

        IReadOnlyList<string> files = scene.WorldFiles;
        int current = scene.FilePath is string path ? scene.IndexOfWorld(path) : -1;
        int count = files.Count;
        int next = current < 0
            ? (delta >= 0 ? 0 : count - 1)
            : ((current + delta) % count + count) % count;
        return SwitchToPath(scene, files[next]);
    });

    private static string ExecuteCore(string[] parts, EditorSceneState scene, string name, bool force, string verb)
    {
        if (name.Equals("open", StringComparison.OrdinalIgnoreCase))
        {
            return Open(parts, scene, force);
        }

        if (name.Equals("save", StringComparison.OrdinalIgnoreCase))
        {
            return Save(scene);
        }

        if (name.Equals("saveall", StringComparison.OrdinalIgnoreCase))
        {
            return SaveAll(scene);
        }

        if (name.Equals("saveas", StringComparison.OrdinalIgnoreCase))
        {
            return SaveAs(parts, scene);
        }

        if (name.Equals("new", StringComparison.OrdinalIgnoreCase))
        {
            return NewWorld(parts, scene, force);
        }

        if (name.Equals("newworld", StringComparison.OrdinalIgnoreCase))
        {
            return NewWorldFile(parts, scene);
        }

        if (name.Equals("world", StringComparison.OrdinalIgnoreCase))
        {
            return SwitchWorld(parts, scene);
        }

        if (name.Equals("worlds", StringComparison.OrdinalIgnoreCase))
        {
            return ListWorlds(scene);
        }

        if (name.Equals("export", StringComparison.OrdinalIgnoreCase))
        {
            return Export(parts, scene);
        }

        return $"unknown command '{verb}'";
    }

    private static string Open(string[] parts, EditorSceneState scene, bool force)
    {
        if (parts.Length != 2)
        {
            return "usage: open <path.cs|.csproj>  (open! discards unsaved changes)";
        }

        if (scene.HasUnsavedChanges && !force)
        {
            return "unsaved changes; save / saveall, or use open! <path> to discard";
        }

        scene.LoadOpen(WorldPersistence.OpenTarget(parts[1]));
        return OpenedMessage(scene);
    }

    private static string SaveAs(string[] parts, EditorSceneState scene)
    {
        if (parts.Length != 2)
        {
            return "usage: saveas <folder|.csproj|.cs>";
        }

        string path = Path.GetFullPath(parts[1]);
        string namespaceName = scene.Layout?.NamespaceName ?? "World";
        if (path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
        {
            WorldReadResult created;
            if (File.Exists(path) && scene.Layout is not null && scene.SourceText is not null)
            {
                string text = WorldPersistence.Save(path, File.ReadAllText(path), scene.Peek(), scene.Layout);
                created = WorldCodeReader.Read(text, path);
            }
            else
            {
                created = WorldPersistence.CreateNew(path, namespaceName, scene.Peek());
            }

            scene.LoadWorld(created, path, WorldProject.TryFindNear(path));
            return $"saved {path}";
        }

        scene.LoadOpen(CreateProject(path, namespaceName, scene.Peek()));
        return OpenedMessage(scene, "created");
    }

    private static string NewWorld(string[] parts, EditorSceneState scene, bool force)
    {
        if (parts.Length is < 2 or > 3)
        {
            return "usage: new <folder|.csproj> [Namespace]  (new! discards unsaved changes)";
        }

        if (scene.HasUnsavedChanges && !force)
        {
            return "unsaved changes; save / saveall, or use new! <folder> [Namespace] to discard";
        }

        string path = Path.GetFullPath(parts[1]);
        string namespaceName = parts.Length == 3 ? parts[2] : string.Empty;
        if (path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
        {
            WorldReadResult created = WorldPersistence.CreateNew(
                path,
                string.IsNullOrEmpty(namespaceName) ? "World" : namespaceName);
            scene.LoadWorld(created, path, WorldProject.TryFindNear(path));
            return $"created {path}";
        }

        if (string.IsNullOrEmpty(namespaceName))
        {
            namespaceName = WorldScaffolder.ResolveProjectTarget(path, null).NamespaceName;
        }

        scene.LoadOpen(CreateProject(path, namespaceName));
        return OpenedMessage(scene, "created");
    }

    private static string NewWorldFile(string[] parts, EditorSceneState scene)
    {
        if (parts.Length != 2)
        {
            return "usage: newworld <Name>";
        }

        if (scene.Project is null)
        {
            return "no world project open; use new <folder> [Namespace] first";
        }

        string namespaceName = scene.Layout?.NamespaceName ?? "World";
        WorldOpenResult draft = WorldPersistence.DraftWorldFile(scene.Project.Directory, parts[1], namespaceName);
        if (scene.ContainsWorld(draft.FilePath))
        {
            return $"{Path.GetFileName(draft.FilePath)} is already in this project";
        }

        scene.AddDraftWorld(draft.Read, draft.FilePath);
        return OpenedMessage(scene, "drafted");
    }

    public static string RenameWorld(EditorSceneState scene, string path, string newName) => Guard(() =>
    {
        string name = scene.RenameWorld(path, newName);
        return $"renamed {name}";
    });

    public static string DeleteWorld(EditorSceneState scene, string path) => Guard(() =>
    {
        string name = scene.DeleteWorld(path);
        return $"deleted {name}";
    });

    private static string SwitchWorld(string[] parts, EditorSceneState scene)
    {
        if (parts.Length != 2)
        {
            return "usage: world <index|name>";
        }

        if (scene.Project is null)
        {
            return "no world project open; open a .csproj";
        }

        string? path = ResolveWorld(scene, parts[1]);
        if (path is null)
        {
            return $"no world '{parts[1]}' in this project";
        }

        return SwitchToPath(scene, path);
    }

    private static string SwitchToPath(EditorSceneState scene, string path)
    {
        if (scene.IsCurrentPath(path))
        {
            return $"already editing {Path.GetFileName(path)}";
        }

        scene.SwitchTo(path);
        return OpenedMessage(scene);
    }

    private static string ListWorlds(EditorSceneState scene)
    {
        if (scene.Project is null)
        {
            return "no world project open; open a .csproj";
        }

        IReadOnlyList<string> files = scene.WorldFiles;
        List<string> names = [];
        for (int i = 0; i < files.Count; i++)
        {
            string file = Path.GetFileNameWithoutExtension(files[i]);
            bool current = scene.IsCurrentPath(files[i]);
            bool dirty = scene.IsWorldDirty(files[i]);
            names.Add($"{i + 1}{(current ? "*" : "")}{(dirty ? "+" : "")} {file}");
        }

        return string.Join("  ", names);
    }

    private static string? ResolveWorld(EditorSceneState scene, string selector)
    {
        IReadOnlyList<string> files = scene.WorldFiles;
        if (int.TryParse(selector, NumberStyles.Integer, CultureInfo.InvariantCulture, out int index)
            && index >= 1
            && index <= files.Count)
        {
            return files[index - 1];
        }

        foreach (string file in files)
        {
            if (string.Equals(Path.GetFileNameWithoutExtension(file), selector, StringComparison.OrdinalIgnoreCase)
                || string.Equals(Path.GetFileName(file), selector, StringComparison.OrdinalIgnoreCase))
            {
                return file;
            }
        }

        return null;
    }

    private static WorldOpenResult CreateProject(string path, string namespaceName, SceneData? seed = null)
    {
        WorldOpenResult created = WorldPersistence.CreateProject(path, namespaceName, seed);
        if (created.Project is not null)
        {
            ProjectProfileStore.WriteScaffold(created.Project.Directory);
        }

        return created;
    }

    private static string OpenedMessage(EditorSceneState scene, string verb = "opened")
    {
        string file = scene.FilePath is null ? "?" : Path.GetFileName(scene.FilePath);
        if (scene.Project is null)
        {
            return $"{verb} {scene.FilePath} ({scene.Objects.Count} objects)";
        }

        return $"{verb} {scene.Project.DisplayName}/{file} ({scene.Objects.Count} objects, {scene.WorldFiles.Count} worlds)";
    }

    private static string Export(string[] parts, EditorSceneState scene)
    {
        if (parts.Length != 2)
        {
            return "usage: export <path.scene.json>";
        }

        string path = Path.GetFullPath(parts[1]);
        SceneData data = scene.Peek();
        string json = SceneSerializer.ToJson(data);
        AtomicTextFile.Write(path, json);
        return $"exported {path} (interchange only; world file remains the source of truth)";
    }

    private static string Guard(Func<string> action)
    {
        try
        {
            return action();
        }
        catch (WorldCodeFormatException exception)
        {
            return exception.Message;
        }
        catch (IOException exception)
        {
            return exception.Message;
        }
    }
}
