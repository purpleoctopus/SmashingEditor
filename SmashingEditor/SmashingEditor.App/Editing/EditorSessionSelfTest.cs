using Microsoft.Xna.Framework;
using SmashingEditor.Assets;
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
            EditorSceneState scene = EditorSceneState.CreateUntitled();
            Check(WorldFileCommands.NeedsProjectFolder(scene), "untitled save needs a project folder");
            string created = WorldFileCommands.Execute(["new", projectDir, "Fresh.World"], scene);
            Check(!WorldFileCommands.NeedsProjectFolder(scene), "open project save writes in place");
            string arenaPath = Path.Combine(projectDir, "Arena.cs");
            string worldPath = Path.Combine(projectDir, WorldScaffolder.DefaultWorldFileName);
            string csprojPath = scene.Project!.ProjectPath;
            string profilePath = Path.Combine(projectDir, ProjectProfile.FileName);

            Check(created.Contains("created", StringComparison.Ordinal), $"new project ({created})");
            Check(File.Exists(profilePath), "new project writes editor.profile.json");
            Check(
                Directory.Exists(Path.Combine(projectDir, ProjectProfile.DefaultAssetRoot)),
                "new project creates assets/");

            string drafted = WorldFileCommands.Execute(["newworld", "Arena"], scene);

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
            Check(File.Exists(profilePath), "save does not remove the scaffolded profile");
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

            Check(scene.TrySetSelectedAsset("props/crate"), "picker can set asset on the selection");
            Check(scene.SelectedObject?.Asset == "props/crate", "asset string stored on the object");
            Check(scene.TrySetSelectedRotation(new Vector3Data(0f, 45f, 0f)), "inspector can set rotation");
            Check(scene.SelectedObject?.Transform.Rotation.Y == 45f, "rotation stored");
            Check(scene.TrySetSelectedScale(new Vector3Data(2f, 1f, 1f)), "inspector can set scale");
            Check(!scene.TrySetSelectedScale(new Vector3Data(0f, 1f, 1f)), "zero scale is refused");
            Check(scene.TrySetSelectedVisible(false), "inspector can set visible");
            Check(scene.SelectedObject?.Render.Visible == false, "visible stored");
            Check(scene.TrySetSelectedKind(SceneObjectKind.Sprite), "inspector can change kind");
            Check(scene.SelectedObject is { Kind: SceneObjectKind.Sprite, Render.Billboard: true }, "sprite kind defaults billboard on");
            Check(scene.TrySetSelectedTags(["spawn", "breakable"]), "inspector can set tags");
            Check(scene.SelectedObject?.Tags is ["spawn", "breakable"], "tags stored");

            TestUndo(scene, Check);
            TestSphereRoundTrip(scene, arenaPath, Check);
            TestPreviewDoesNotAffectSave(scene, projectDir, Check);
            TestSpriteSizing(Check);

            ManifestSession manifest = new();
            EditorSettings settings = new();
            EditorCamera camera = new();
            string manifestPath = Path.Combine(tempDir, "assets.json");
            File.WriteAllText(
                manifestPath,
                """
                [
                  { "id": "props/crate", "label": "Crate" },
                  { "id": "decals/poster" }
                ]
                """);
            string loaded = AuthoringCommands.Execute(
                ["manifest", manifestPath],
                scene,
                camera,
                manifest,
                settings,
                null);
            Check(loaded.Contains("2 assets", StringComparison.Ordinal), $"manifest load ({loaded})");
            Check(manifest.Entries.Count == 2 && manifest.Entries[0].Label == "Crate", "manifest entries listed");

            string missing = AuthoringCommands.Execute(
                ["manifest", Path.Combine(tempDir, "no-such.json")],
                scene,
                camera,
                manifest,
                settings,
                null);
            Check(missing.StartsWith("manifest:", StringComparison.Ordinal), $"missing manifest warns ({missing})");
            Check(manifest.Entries.Count == 2, "bad path keeps the previous manifest");

            File.WriteAllText(manifestPath, "{");
            string corruptManifest = AuthoringCommands.Execute(
                ["manifest", manifestPath],
                scene,
                camera,
                manifest,
                settings,
                null);
            Check(
                corruptManifest.StartsWith("manifest:", StringComparison.Ordinal),
                $"corrupt manifest warns ({corruptManifest})");
            Check(manifest.Entries.Count == 2, "corrupt reload keeps the previous manifest");

            bool gridRebuilt = false;
            string grid = AuthoringCommands.Execute(
                ["grid", "2.5"],
                scene,
                camera,
                manifest,
                settings,
                () => gridRebuilt = true);
            Check(grid.Contains("2.5", StringComparison.Ordinal) && gridRebuilt && settings.GridCellSize == 2.5f, $"grid command ({grid})");

            string speed = AuthoringCommands.Execute(
                ["camspeed", "0.02"],
                scene,
                camera,
                manifest,
                settings,
                null);
            Check(settings.CameraOrbitSpeed == 0.02f, $"camspeed command ({speed})");

            TestSelectionBounds(Check);
            TestEditorSettings(tempDir, Check);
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
            Console.WriteLine("PASS: in-memory worlds, save, saveall, profile scaffold, manifest, settings, selection bounds, undo, preview isolation.");
            return 0;
        }

        Console.WriteLine($"FAIL: {failures} session check(s) failed.");
        return 1;
    }

    private static void TestUndo(EditorSceneState scene, Action<bool, string> check)
    {
        int before = scene.Objects.Count;
        scene.Place(SceneObjectKind.Mesh, new Vector3Data(1f, 0f, 1f));
        check(scene.Objects.Count == before + 1 && scene.Undo.CanUndo, "place records undo");
        check(scene.Undo.Undo(scene) && scene.Objects.Count == before, "undo removes the placed object");
        check(scene.Undo.Redo(scene) && scene.Objects.Count == before + 1, "redo restores the placed object");
        check(scene.Undo.Undo(scene), "undo again after redo");
    }

    private static void TestSphereRoundTrip(EditorSceneState scene, string arenaPath, Action<bool, string> check)
    {
        WorldFileCommands.Execute(["world", "World"], scene);
        check(!scene.Undo.CanUndo, "switching worlds clears undo");
        WorldFileCommands.Execute(["world", "Arena"], scene);
        scene.Place(SceneObjectKind.Mesh, new Vector3Data(4f, 0f, 0f), MeshShape.Sphere);
        check(scene.SelectedObject?.Shape == MeshShape.Sphere, "placed sphere stores shape");
        WorldFileCommands.Save(scene);
        WorldReadResult reread = WorldCodeReader.ReadFile(arenaPath);
        check(
            reread.Scene.Objects.Exists(obj => obj.Shape == MeshShape.Sphere),
            "sphere shape survives world-file save");
        check(
            !File.ReadAllText(arenaPath).Contains("WorldMeshShape.Cube", StringComparison.Ordinal),
            "default cube is not written to the world file");
    }

    private static void TestPreviewDoesNotAffectSave(EditorSceneState scene, string projectDir, Action<bool, string> check)
    {
        string assets = Path.Combine(projectDir, "assets", "props");
        Directory.CreateDirectory(assets);
        GltfSampleWriter.WriteCubeGlbFile(Path.Combine(assets, "crate.glb"));
        File.WriteAllText(
            Path.Combine(projectDir, ProjectProfile.FileName),
            """{"assetRoot":"assets","modelExtensions":[".glb"]}""");
        WorldFileCommands.Execute(["world", "World"], scene);
        scene.Place(SceneObjectKind.Mesh, new Vector3Data(0f, 0f, 0f));
        scene.TrySetSelectedAsset("props/crate");
        WorldFileCommands.Save(scene);
        string withAssets = File.ReadAllText(scene.FilePath!);
        string hidden = assets + ".hidden";
        Directory.Move(assets, hidden);
        WorldFileCommands.Save(scene);
        string withoutAssets = File.ReadAllText(scene.FilePath!);
        Directory.Move(hidden, assets);
        check(withAssets == withoutAssets, "save is byte-identical when the asset root is missing");
    }

    private static void TestSpriteSizing(Action<bool, string> check)
    {
        SceneObject sprite = SceneObject.CreateSprite("poster", Vector3Data.Zero);
        Vector3 sized = ObjectTransform.VisualScale(sprite, new Vector2(200f, 100f), 100f);
        check(sized.X == 2f && sized.Y == 1f, "200x100 at ppu 100 is 2x1 world units");
        sprite.Transform.Scale = new Vector3Data(0.5f, 1f, 1f);
        Vector3 half = ObjectTransform.VisualScale(sprite, new Vector2(200f, 100f), 100f);
        check(half.X == 1f && half.Y == 1f, "scale multiplies pixel size");
        Vector3 placeholder = ObjectTransform.VisualScale(sprite, null, 100f);
        check(placeholder.X == 0.5f && placeholder.Y == 1f, "missing texture uses authored scale only");
    }

    private static void TestSelectionBounds(Action<bool, string> check)
    {
        SceneObject scaled = SceneObject.CreateMesh("box", new Vector3Data(10f, 0f, 20f));
        scaled.Transform.Scale = new Vector3Data(2f, 3f, 4f);
        Vector3[] corners = ObjectTransform.WorldCorners(scaled, Vector3.Zero);
        check(Extents(corners, c => c.X, 9f, 11f), "selection box X follows non-uniform scale");
        check(Extents(corners, c => c.Y, 0f, 3f), "selection box Y follows non-uniform scale");
        check(Extents(corners, c => c.Z, 18f, 22f), "selection box Z follows non-uniform scale");

        SceneObject rotated = SceneObject.CreateMesh("turn", Vector3Data.Zero);
        rotated.Transform.Scale = new Vector3Data(2f, 1f, 1f);
        rotated.Transform.Rotation = new Vector3Data(0f, 90f, 0f);
        Vector3[] spun = ObjectTransform.WorldCorners(rotated, Vector3.Zero);
        check(Extents(spun, c => c.X, -0.5f, 0.5f), "selection box X follows yaw + non-uniform scale");
        check(Extents(spun, c => c.Z, -1f, 1f), "selection box Z follows yaw + non-uniform scale");
    }

    private static bool Extents(Vector3[] corners, Func<Vector3, float> axis, float expectedMin, float expectedMax)
    {
        float min = axis(corners[0]);
        float max = min;
        for (int i = 1; i < corners.Length; i++)
        {
            float value = axis(corners[i]);
            min = MathF.Min(min, value);
            max = MathF.Max(max, value);
        }

        return MathF.Abs(min - expectedMin) < 1e-4f && MathF.Abs(max - expectedMax) < 1e-4f;
    }

    private static void TestEditorSettings(string tempDir, Action<bool, string> check)
    {
        string path = Path.Combine(tempDir, "editor.settings.json");
        EditorSettings missing = EditorSettingsStore.Load(Path.Combine(tempDir, "absent.settings.json"), out string? missingWarning);
        check(missingWarning is null && missing.GridCellSize == EditorSettings.DefaultGridCellSize, "missing settings use defaults silently");

        File.WriteAllText(path, "{ not json");
        EditorSettings corrupt = EditorSettingsStore.Load(path, out string? corruptWarning);
        check(corruptWarning is not null && corrupt.GridCellSize == EditorSettings.DefaultGridCellSize, "corrupt settings warn and use defaults");

        EditorSettings original = new()
        {
            GridCellSize = 2.5f,
            CameraOrbitSpeed = 0.01f,
            LastOpenedFolder = tempDir
        };
        EditorSettingsStore.Save(path, original);
        EditorSettings reloaded = EditorSettingsStore.Load(path, out string? warning);
        check(
            warning is null
            && reloaded.GridCellSize == 2.5f
            && reloaded.CameraOrbitSpeed == 0.01f
            && reloaded.LastOpenedFolder == tempDir,
            "settings round-trip through source-generated JSON");
    }
}
