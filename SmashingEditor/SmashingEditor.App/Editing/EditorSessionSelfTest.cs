using SmashingEditor.Core.Scenes;
using SmashingEditor.WorldCode;

namespace SmashingEditor.App;

internal static class EditorSessionSelfTest
{
    public static int Run()
    {
        int failures = 0;
        void Check(bool passed, string label)
        {
            Console.WriteLine($"  {(passed ? "ok  " : "FAIL")}  {label}");
            if (!passed)
            {
                failures++;
            }
        }

        Console.WriteLine("editor session self-test");
        string tempDir = Path.Combine(Path.GetTempPath(), "smashing-session-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            string projectDir = Path.Combine(tempDir, "Fresh.World");
            WorldOpenResult opened = WorldPersistence.CreateProject(projectDir, "Fresh.World");
            EditorSceneState scene = EditorSceneState.CreateUntitled();
            scene.LoadOpen(opened);

            string drafted = WorldFileCommands.Execute(["newworld", "Arena"], scene);
            string arenaPath = Path.Combine(projectDir, "Arena.cs");
            string worldPath = Path.Combine(projectDir, WorldScaffolder.DefaultWorldFileName);
            string csprojPath = opened.Project!.ProjectPath;

            Check(drafted.Contains("drafted", StringComparison.Ordinal), $"newworld drafts ({drafted})");
            Check(!File.Exists(arenaPath), "newworld does not write a .cs file");
            Check(
                !File.ReadAllText(csprojPath).Contains("Arena.cs", StringComparison.Ordinal),
                "newworld does not register a Scene compile");
            Check(scene.WorldFiles.Count == 2, $"draft appears in the world list (got {scene.WorldFiles.Count})");
            Check(scene.IsCurrentPath(arenaPath), "newworld switches to the draft");

            scene.Place(SceneObjectKind.Mesh, new Vector3Data(3f, 0f, 1f));
            Check(scene.IsDirty, "placing in the draft marks it dirty");

            string switched = WorldFileCommands.Execute(["world", "World"], scene);
            Check(
                !switched.Contains("unsaved", StringComparison.Ordinal),
                $"switch does not refuse dirty worlds ({switched})");
            Check(scene.IsCurrentPath(worldPath), "switched back to World.cs");
            Check(scene.IsWorldDirty(arenaPath), "draft edits stay in memory after switch");
            Check(!scene.IsDirty, "World.cs is still clean");
            Check(scene.HasUnsavedChanges, "project still has unsaved work");

            scene.Place(SceneObjectKind.Sprite, new Vector3Data(0f, 0f, 2f));
            WorldFileCommands.Save(scene);
            Check(File.Exists(worldPath), "save writes the current world");
            Check(!File.Exists(arenaPath), "save does not write other worlds");
            Check(scene.IsWorldDirty(arenaPath), "unsaved draft stays dirty after save");
            Check(!scene.IsDirty, "current world is clean after save");

            string saveAll = WorldFileCommands.SaveAll(scene);
            Check(File.Exists(arenaPath), "saveall writes the draft file");
            Check(
                File.ReadAllText(csprojPath).Contains("Arena.cs", StringComparison.Ordinal),
                "saveall registers the draft in the csproj");
            Check(!scene.HasUnsavedChanges, $"saveall clears dirty flags ({saveAll})");

            WorldFileCommands.Execute(["world", "Arena"], scene);
            Check(scene.Objects.Count == 1, $"draft objects survived saveall (got {scene.Objects.Count})");
            Check(
                scene.Objects[0].Transform.Position is { X: 3f, Z: 1f },
                "draft object position survived the round-trip");
        }
        finally
        {
            try
            {
                Directory.Delete(tempDir, recursive: true);
            }
            catch (IOException)
            {
            }
        }

        Console.WriteLine();
        if (failures == 0)
        {
            Console.WriteLine("PASS: in-memory worlds, save, and saveall.");
            return 0;
        }

        Console.WriteLine($"FAIL: {failures} session check(s) failed.");
        return 1;
    }
}
