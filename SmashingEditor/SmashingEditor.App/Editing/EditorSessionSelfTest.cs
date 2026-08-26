using System.Diagnostics;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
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
            string noProfileDir = Path.Combine(tempDir, "NoProfile");
            Directory.CreateDirectory(noProfileDir);
            string noProfileWorld = Path.Combine(noProfileDir, "World.cs");
            File.WriteAllText(noProfileWorld, "//");
            using (AssetPreviewSession preview = new())
            {
                preview.Bind(noProfileWorld, null);
                AssetResolver first = preview.Resolver;
                preview.Bind(noProfileWorld, null);
                Check(
                    ReferenceEquals(first, preview.Resolver),
                    "opening a world without a profile does not rebind every frame");
            }

            {
                ProcessStartInfo wineEnv = new() { FileName = "dotnet" };
                wineEnv.Environment["DISPLAY"] = ":0";
                wineEnv.Environment["WAYLAND_DISPLAY"] = "wayland-0";
                wineEnv.Environment["LD_LIBRARY_PATH"] = "/opt/gl";
                EffectCompiler.ApplyWineEnvironment(wineEnv);
                Check(!wineEnv.Environment.ContainsKey("DISPLAY"), "MGCB env drops DISPLAY");
                Check(!wineEnv.Environment.ContainsKey("WAYLAND_DISPLAY"), "MGCB env drops WAYLAND_DISPLAY");
                Check(!wineEnv.Environment.ContainsKey("LD_LIBRARY_PATH"), "MGCB env drops LD_LIBRARY_PATH");
                Check(wineEnv.Environment.ContainsKey("MGFXC_WINE_PATH"), "MGCB env keeps Wine prefix");
            }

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
            Check(
                File.Exists(Path.Combine(projectDir, "Runtime", "Fresh.World.Runtime.csproj")),
                "new project writes Runtime helpers");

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
            Check(scene.Objects.Count == 2, $"draft objects survived saveall (got {scene.Objects.Count})");
            SceneObject? placed = null;
            for (int i = 0; i < scene.Objects.Count; i++)
            {
                if (scene.Objects[i].Kind == SceneObjectKind.Mesh)
                {
                    placed = scene.Objects[i];
                    break;
                }
            }

            Check(
                placed?.Transform.Position is { X: 3f, Z: 1f },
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
            Check(scene.TrySetSelectedFilter(SpriteFilter.Linear), "inspector can set filter");
            Check(scene.SelectedObject?.Render.Filter == SpriteFilter.Linear, "filter stored");
            Check(scene.TrySetSelectedTags(["spawn", "breakable"]), "inspector can set tags");
            Check(scene.SelectedObject?.Tags is ["spawn", "breakable"], "tags stored");

            TestUndo(scene, Check);
            TestSphereRoundTrip(scene, arenaPath, Check);
            TestFilterRoundTrip(scene, Check);
            TestPreviewDoesNotAffectSave(scene, projectDir, Check);
            TestSpriteSizing(Check);
            TestImport(scene, projectDir, Check);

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
            TestShadowProjection(Check);
            TestEditorKeyboard(Check);
            TestSpotLightMarker(Check);
            TestAssetRetarget(scene, projectDir, worldPath, arenaPath, Check);
            TestWorldRenameDelete(scene, projectDir, worldPath, arenaPath, Check);
            TestAuthoringSpeed(scene, projectDir, Check);
            TestEulerRoundTrip(Check);
            TestParenting(scene, Check);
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
            Console.WriteLine("PASS: in-memory worlds, save, saveall, profile scaffold, manifest, settings, selection bounds, undo, preview isolation, import, asset retarget, world rename/delete, authoring speed, euler round-trip, parenting, shadow projection, keyboard scancodes, spot cone.");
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

    private static void TestFilterRoundTrip(EditorSceneState scene, Action<bool, string> check)
    {
        WorldFileCommands.Execute(["world", "World"], scene);
        scene.Place(SceneObjectKind.Sprite, new Vector3Data(-2f, 0f, 0f));
        check(scene.SelectedObject?.Render.Filter == SpriteFilter.Point, "placed sprite defaults to point filter");
        check(scene.TrySetSelectedFilter(SpriteFilter.Linear), "inspector can set linear filter");
        WorldFileCommands.Save(scene);
        WorldReadResult reread = WorldCodeReader.ReadFile(scene.FilePath!);
        check(
            reread.Scene.Objects.Exists(obj => obj.Render.Filter == SpriteFilter.Linear),
            "linear filter survives world-file save");
        check(
            !File.ReadAllText(scene.FilePath!).Contains("WorldTextureFilter.Point", StringComparison.Ordinal),
            "default point filter is not written to the world file");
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

        scene.TrySetSelectedEffect("effects/missing");
        WorldFileCommands.Save(scene);
        string withMissingEffect = File.ReadAllText(scene.FilePath!);
        WorldFileCommands.Save(scene);
        check(File.ReadAllText(scene.FilePath!) == withMissingEffect, "save is byte-identical when an effect file is absent");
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

        SceneObject billboard = SceneObject.CreateSprite("spin", Vector3Data.Zero);
        Vector3 camera = new(0f, 1f, 10f);
        Vector3[] facing = ObjectTransform.WorldCorners(billboard, camera);
        Vector3 front = Vector3.Transform(new Vector3(0f, 0.5f, -0.1f), ObjectTransform.WorldMatrix(billboard, camera));
        Vector3 back = Vector3.Transform(new Vector3(0f, 0.5f, 0.1f), ObjectTransform.WorldMatrix(billboard, camera));
        check(
            Vector3.DistanceSquared(front, camera) < Vector3.DistanceSquared(back, camera),
            "billboard front (−Z) faces the camera");

        Vector3 right = Vector3.Transform(new Vector3(0.5f, 0.5f, 0f), ObjectTransform.WorldMatrix(billboard, camera));
        check(right.X > 0f, "billboard +X is world right (not mirrored)");

        billboard.Transform.Rotation = new Vector3Data(0f, 0f, 90f);
        Vector3[] spun = ObjectTransform.WorldCorners(billboard, camera);
        check(
            MathF.Abs(spun[0].X - facing[0].X) > 0.2f || MathF.Abs(spun[0].Y - facing[0].Y) > 0.2f,
            "billboard Z rotation changes the sprite");
    }

    private static void TestImport(EditorSceneState scene, string projectDir, Action<bool, string> check)
    {
        WorldFileCommands.Execute(["world", "World"], scene);
        ProjectProfile? profile = ProjectProfileStore.LoadBeside(scene.FilePath, scene.Project?.ProjectPath, out string profileMessage);
        check(profile is not null, $"import test profile ({profileMessage})");
        if (profile is null)
        {
            return;
        }

        string crate = Path.Combine(profile.ResolvedAssetRoot, "props", "crate.glb");
        Directory.CreateDirectory(Path.GetDirectoryName(crate)!);
        GltfSampleWriter.WriteCubeGlbFile(crate);
        int before = scene.Objects.Count;
        AssetStagePlan? plan = AssetStager.TryPlan(crate, null, profile, out string planError);
        check(plan is not null, $"in-root import plan ({planError})");
        AssetImportOutcome placed = AssetImportCommands.Execute(
            plan!,
            scene,
            new Vector3Data(1f, 0f, 2f),
            profile,
            writeContentProject: false);
        check(placed.Placed && scene.Objects.Count == before + 1, $"import places an object ({placed.Message})");
        check(scene.SelectedObject is { Asset: "props/crate", Kind: SceneObjectKind.Mesh }, "imported asset string is props/crate");
        check(scene.Undo.Undo(scene) && scene.Objects.Count == before, "undo import is one step");
        check(File.Exists(crate), "undo does not delete staged files");
        scene.Undo.Redo(scene);

        string mgcbDir = Path.Combine(projectDir, "Content");
        Directory.CreateDirectory(mgcbDir);
        string mgcb = Path.Combine(mgcbDir, "Content.mgcb");
        File.WriteAllText(
            mgcb,
            """

            /outputDir:bin
            /intermediateDir:obj
            /platform:DesktopGL
            /config:
            /profile:Reach
            /compress:False

            #---------------------------------- Content ---------------------------------#

            """.ReplaceLineEndings("\n"));
        File.WriteAllText(
            Path.Combine(projectDir, ProjectProfile.FileName),
            """{"assetRoot":"assets","contentProject":"Content/Content.mgcb","modelExtensions":[".glb",".gltf"]}""");
        ProjectProfile? withMgcb = ProjectProfileStore.LoadBeside(scene.FilePath, scene.Project?.ProjectPath, out _);
        check(withMgcb?.ResolvedContentProject is not null, "profile contentProject resolves");

        string outside = Path.Combine(projectDir, "from-elsewhere");
        Directory.CreateDirectory(outside);
        string outsideGlb = Path.Combine(outside, "box.glb");
        GltfSampleWriter.WriteCubeGlbFile(outsideGlb);
        string dest = profile.ResolvedAssetRoot;
        AssetStagePlan? copyPlan = AssetStager.TryPlan(outsideGlb, destinationDirectory: null, withMgcb!, out string copyError);
        check(copyPlan is not null, $"outside copy plan ({copyError})");
        int count = scene.Objects.Count;
        AssetImportOutcome copied = AssetImportCommands.Execute(
            copyPlan!,
            scene,
            new Vector3Data(0f, 0f, 0f),
            withMgcb!,
            writeContentProject: true);
        check(copied.Placed && scene.Objects.Count == count + 1, $"copy+register places ({copied.Message})");
        check(scene.SelectedObject?.Asset == "box", "copied asset name");
        check(File.Exists(Path.Combine(dest, "box.glb")), "file copied under assetRoot");
        string mgcbText = File.ReadAllText(mgcb);
        check(mgcbText.Contains("#begin ../assets/box.glb", StringComparison.Ordinal), "mgcb begin path is relative to the content project");
        check(copied.Message.Contains("registered", StringComparison.Ordinal), "registration reported");

        WorldFileCommands.Save(scene);
        string worldText = File.ReadAllText(scene.FilePath!);
        check(worldText.Contains("\"box\"", StringComparison.Ordinal) || worldText.Contains("= \"box\"", StringComparison.Ordinal), "world file stores the asset string");

        File.WriteAllText(Path.Combine(projectDir, "notes.mgcb"), "not a content project");
        File.WriteAllText(
            Path.Combine(projectDir, ProjectProfile.FileName),
            """{"assetRoot":"assets","contentProject":"notes.mgcb","modelExtensions":[".glb"]}""");
        ProjectProfile? badMgcb = ProjectProfileStore.LoadBeside(scene.FilePath, scene.Project?.ProjectPath, out _)!;
        string other = Path.Combine(outside, "other.glb");
        GltfSampleWriter.WriteCubeGlbFile(other);
        AssetStagePlan? skipPlan = AssetStager.TryPlan(other, Path.Combine(profile.ResolvedAssetRoot, "extra"), badMgcb, out _)!;
        int still = scene.Objects.Count;
        AssetImportOutcome skipped = AssetImportCommands.Execute(
            skipPlan,
            scene,
            new Vector3Data(4f, 0f, 0f),
            badMgcb,
            writeContentProject: true);
        check(skipped.Placed && scene.Objects.Count == still + 1, $"unwritable mgcb still places ({skipped.Message})");
        check(skipped.Message.Contains("unrecognised", StringComparison.Ordinal), "unwritable mgcb is reported");

        if (ContentBuildCommands.FindMgcbDll() is not null)
        {
            ContentBuildResult built = ContentBuildCommands.RunAsync(mgcb).GetAwaiter().GetResult();
            check(built.ExitCode == 0, $"MGCB builds the appended file ({built.Summary})");
        }
        else
        {
            check(ContentBuildCommands.MissingToolMessage(mgcb) is not null, "missing MGCB is reported as a tool restore");
        }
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

    private static void TestShadowProjection(Action<bool, string> check)
    {
        BoundingSphere scene = new(Vector3.Zero, 2f);
        bool along = ShadowProjection.TryDirectional(new Vector3(0f, 0f, -1f), scene, out Matrix view, out Matrix projection);
        Matrix vp = view * projection;
        float occluder = ShadowProjection.ClipDepth(new Vector3(0f, 0.5f, 0f), vp);
        float receiver = ShadowProjection.ClipDepth(new Vector3(0f, 0.5f, -2f), vp);
        check(along && receiver > occluder, "a cube further along the sun is behind the nearer cube in the shadow map");

        SceneObject sunA = SceneObject.CreateLight("sun_a", SceneLightKind.Directional, new Vector3Data(0f, 4f, 0f));
        SceneObject sunB = SceneObject.CreateLight("sun_b", SceneLightKind.Directional, new Vector3Data(20f, 4f, 8f));
        bool sameMap = ShadowProjection.TryFromLight(sunA, scene, out ShadowCamera a)
            && ShadowProjection.TryFromLight(sunB, scene, out ShadowCamera b)
            && MathF.Abs(ShadowProjection.ClipDepth(Vector3.Zero, a.ViewProjection) - ShadowProjection.ClipDepth(Vector3.Zero, b.ViewProjection)) < 1e-4f
            && Near(a.Travel, b.Travel);
        check(sameMap, "directional shadow camera ignores light position (fitted to the scene)");

        SceneObject lamp = SceneObject.CreateLight("lamp", SceneLightKind.Point, new Vector3Data(0f, 3f, 0f));
        lamp.Light!.Range = 12f;
        check(ShadowProjection.TryFromLight(lamp, scene, out _), "point light builds a perspective shadow camera from its origin");

        ShadowProjection.PerspectiveClipPlanes(
            new Vector3(0f, 0f, 10f),
            Vector3.Forward,
            20f,
            scene,
            out float clipNear,
            out float clipFar);
        check(clipNear > 1f, "a distant perspective light pulls near toward the scene");
        check(clipFar > clipNear && clipFar <= 20f, "fitted far stays within range");

        BoundingBox floorAndCube = new(new Vector3(-1f, 0f, -1f), new Vector3(1f, 1f, 1f));
        Matrix lampView = Matrix.CreateLookAt(new Vector3(0f, 8f, 0f), Vector3.Zero, Vector3.Backward);
        ShadowProjection.ClipFromViewBox(lampView, floorAndCube, 20f, new Vector3(0f, 8f, 0f), out float boxNear, out _);
        check(boxNear > 4f, "AABB clip pulls near to the closest caster, not 0.2");

        BoundingBox aroundLamp = new(new Vector3(-2f, 0f, -2f), new Vector3(2f, 5f, 2f));
        Vector3 insideLamp = new(0f, 4f, 0f);
        Matrix insideView = Matrix.CreateLookAt(insideLamp, insideLamp + Vector3.Down, Vector3.Backward);
        ShadowProjection.ClipFromViewBox(insideView, aroundLamp, 12f, insideLamp, out float insideNear, out _);
        check(insideNear < 0.5f, "near stays small when the lamp sits inside the scene AABB");
        check(ShadowProjection.IsThinCaster(new BoundingBox(new Vector3(-2f, 2f, -3f), new Vector3(2f, 2.5f, 3f))), "a floor slab is a thin caster (front-cull)");
        check(!ShadowProjection.IsThinCaster(new BoundingBox(new Vector3(-0.5f, 0f, -0.5f), new Vector3(0.5f, 1f, 0.5f))), "a unit cube is a closed caster (both faces)");
        check(SceneShadows.ClosedCasterInset(512) > SceneShadows.ClosedCasterInset(2048), "low-res closed casters inset more to hide acne");
        check(SceneShadows.ClampResolution(512) == 1024, "legacy 512 maps to the new Low step");
        check(SceneShadows.Resolutions[^1] == 8192, "Very High is 8192");

        BoundingBox slab = new(new Vector3(-2f, 0f, -4f), new Vector3(2f, 1f, 2f));
        BoundingSphere slabSphere = BoundingSphere.CreateFromBoundingBox(slab);
        Vector3 slabLamp = new(0f, 2f, 1.5f);
        Vector3 alongLook = ShadowProjection.PickPointLook(slabLamp, Vector3.Down, slabSphere, slab);
        check(Near(alongLook, Vector3.Down), "point look aims down at the ground under the lamp");
        check(
            ShadowProjection.TryPoint(slabLamp, 12f, slabSphere, slab, Vector3.Down, out Matrix slabView, out Matrix slabProj)
            && InShadowClip(slabView, slabProj, new Vector3(0f, 0f, 1.5f))
            && PerspectiveFov(slabProj) <= MathHelper.ToRadians(ShadowProjection.PointMapFovDegrees + 0.01f),
            "a downward point map covers the floor under the lamp and caps FOV at 90");

        BoundingBox saved = new(new Vector3(-1.042f, 1.970f, -3.256f), new Vector3(3.056f, 3.607f, 2.601f));
        BoundingSphere savedSphere = BoundingSphere.CreateFromBoundingBox(saved);
        Vector3 savedLamp = new(1.059f, 4.020f, 2.448f);
        Vector3 underLamp = new(savedLamp.X, saved.Min.Y, savedLamp.Z);
        Vector3 nudgedLamp = savedLamp + new Vector3(0f, 0f, 0.02f);
        check(
            ShadowProjection.TryPoint(savedLamp, 12f, savedSphere, saved, Vector3.Down, out Matrix savedView, out Matrix savedProj)
            && InShadowClip(savedView, savedProj, underLamp),
            "the saved EmptyWorld lamp covers the floor under the lamp");
        check(
            ShadowProjection.TryPoint(nudgedLamp, 12f, savedSphere, saved, Vector3.Down, out Matrix nudgedView, out Matrix nudgedProj)
            && InShadowClip(nudgedView, nudgedProj, new Vector3(nudgedLamp.X, saved.Min.Y, nudgedLamp.Z)),
            "moving that lamp 0.02 still covers the floor under the lamp");
        check(
            Vector3.Dot(
                ShadowProjection.PickPointLook(savedLamp, Vector3.Down, savedSphere, saved),
                ShadowProjection.PickPointLook(nudgedLamp, Vector3.Down, savedSphere, saved)) > 0.999f,
            "point look does not flip when the lamp moves 0.02");
        BoundingBox hallway = new(new Vector3(-150f, 0f, -2f), new Vector3(150f, 1f, 2f));
        BoundingBox hallwayFocus = ShadowProjection.ClampToRange(hallway, new Vector3(0f, 2f, 0f), 12f);
        check(hallwayFocus.Max.X - hallwayFocus.Min.X < 28f, "point map fits range, not a 300-unit floor");
        check(
            Near(
                ShadowProjection.PickPointLook(slabLamp, Vector3.Down, slabSphere, slab),
                ShadowProjection.PickPointLook(slabLamp, Vector3.Up, slabSphere, slab)),
            "point look ignores gizmo rotation");

        BoundingSphere hallwaySphere = BoundingSphere.CreateFromBoundingBox(hallway);
        Vector3 raisedLamp = new(0f, 8f, 0f);
        Vector3 cubeOnFloor = new(0f, 0.5f, 0f);
        check(
            ShadowProjection.TryPoint(raisedLamp, 12f, hallwaySphere, hallway, Vector3.Down, out Matrix raisedView, out Matrix raisedProj)
            && InShadowClip(raisedView, raisedProj, cubeOnFloor),
            "raising a point lamp over a long floor still covers the cube");

        BoundingBox cube = new(new Vector3(-0.5f, 0f, -0.5f), new Vector3(0.5f, 1f, 0.5f));
        BoundingBox floor = new(new Vector3(-20f, 0f, -2f), new Vector3(20f, 0.2f, 2f));
        BoundingSphere floorSphere = BoundingSphere.CreateFromBoundingBox(floor);
        Vector3 sideLamp = new(-2f, 0.4f, 0f);
        Vector3 cubeCenter = new(0f, 0.5f, 0f);
        Vector3 floorBehind = new(2.5f, 0.05f, 0f);
        Vector3 lookAtCube = ShadowProjection.PickPointLook(sideLamp, Vector3.Down, floorSphere, floor, cube);
        check(
            Vector3.Dot(lookAtCube, Vector3.Normalize(cubeCenter - sideLamp)) > 0.9f,
            "a lamp beside a cube aims the map at the cube, not down at the floor");
        check(
            ShadowProjection.TryPoint(sideLamp, 12f, floorSphere, floor, cube, Vector3.Down, out Matrix sideView, out Matrix sideProj)
            && InShadowClip(sideView, sideProj, cubeCenter)
            && InShadowClip(sideView, sideProj, floorBehind),
            "a lamp beside a cube covers the cube and the floor behind it");
        Vector3 fartherLamp = new(-6f, 1.2f, 0f);
        check(
            ShadowProjection.TryPoint(fartherLamp, 12f, floorSphere, floor, cube, Vector3.Down, out Matrix farView, out Matrix farProj)
            && InShadowClip(farView, farProj, cubeCenter)
            && InShadowClip(farView, farProj, new Vector3(4f, 0.05f, 0f)),
            "moving the lamp farther from the cube still covers a longer umbra");
    }

    private static float PerspectiveFov(Matrix projection) =>
        2f * MathF.Atan(1f / projection.M22);

    private static bool InShadowClip(Matrix view, Matrix projection, Vector3 world)
    {
        Vector4 clip = Vector4.Transform(new Vector4(world, 1f), view * projection);
        if (!float.IsFinite(clip.W) || clip.W <= 1e-5f)
        {
            return false;
        }

        float x = clip.X / clip.W;
        float y = clip.Y / clip.W;
        float z = clip.Z / clip.W;
        return x is >= -1.05f and <= 1.05f && y is >= -1.05f and <= 1.05f && z is >= -0.05f and <= 1.05f;
    }

    private static void TestEditorKeyboard(Action<bool, string> check)
    {
        check(EditorKeyboard.KeyFromScancode(4) == Keys.A, "SDL scancode A is Keys.A");
        check(EditorKeyboard.KeyFromScancode(22) == Keys.S, "SDL scancode S is Keys.S");
        check(EditorKeyboard.KeyFromScancode(26) == Keys.W, "SDL scancode W is Keys.W");
        check(EditorKeyboard.KeyFromScancode(47) == Keys.OemOpenBrackets, "SDL left bracket is OemOpenBrackets");
        check(EditorKeyboard.KeyFromScancode(224) == Keys.LeftControl, "SDL LCTRL is LeftControl");
        check(EditorKeyboard.KeyFromScancode(0) == Keys.None, "unknown scancode is None");
    }

    private static void TestSpotLightMarker(Action<bool, string> check)
    {
        check(
            MathF.Abs(SpotLightMarker.Radius(10f, 30f) - (10f * MathF.Tan(MathHelper.ToRadians(30f)))) < 1e-5f,
            "spot outer radius is range × tan(outer)");
        check(SpotLightMarker.Radius(10f, 20f) < SpotLightMarker.Radius(10f, 30f), "inner cone is tighter than outer");
        check(SpotLightMarker.Radius(4f, 30f) < SpotLightMarker.Radius(10f, 30f), "a shorter range shrinks the cone");

        Vector3 rim = SpotLightMarker.RingPoint(
            Vector3.Zero,
            Vector3.Down,
            Vector3.Right,
            Vector3.Forward,
            10f,
            30f,
            0,
            SpotLightMarker.RingSegments);
        check(MathF.Abs(rim.Y + 10f) < 1e-4f, "spot far ring sits at range along the travel axis");
        Vector3 fromOrigin = Vector3.Normalize(rim);
        float angle = MathHelper.ToDegrees(MathF.Acos(Math.Clamp(Vector3.Dot(fromOrigin, Vector3.Down), -1f, 1f)));
        check(MathF.Abs(angle - 30f) < 0.05f, "spot rim is at the outer cone angle");
    }

    private static bool Near(Vector3 left, Vector3 right, float epsilon = 1e-4f) =>
        MathF.Abs(left.X - right.X) < epsilon
        && MathF.Abs(left.Y - right.Y) < epsilon
        && MathF.Abs(left.Z - right.Z) < epsilon;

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

    private static void TestAssetRetarget(
        EditorSceneState scene,
        string projectDir,
        string worldPath,
        string arenaPath,
        Action<bool, string> check)
    {
        string assets = Path.Combine(projectDir, ProjectProfile.DefaultAssetRoot);
        Directory.CreateDirectory(Path.Combine(assets, "decals"));
        File.WriteAllText(Path.Combine(assets, "decals", "poster.png"), "png");

        WorldFileCommands.Execute(["world", "World"], scene);
        scene.Place(SceneObjectKind.Sprite, new Vector3Data(11f, 0f, 11f));
        check(scene.TrySetSelectedAsset("decals/poster"), "world sprite can reference poster");

        WorldFileCommands.Execute(["world", "Arena"], scene);
        scene.Place(SceneObjectKind.Sprite, new Vector3Data(12f, 0f, 12f));
        check(scene.TrySetSelectedAsset("decals/poster"), "arena sprite can reference poster");

        WorldFileCommands.SaveAll(scene);
        string opened = WorldFileCommands.Execute(["open", worldPath], scene);
        check(scene.IsCurrentPath(worldPath), $"re-open World.cs only ({opened})");

        check(
            AssetBrowser.TryRename(assets, "decals/poster.png", "hero.png", out string renamed, out string renameError)
            && renamed == "decals/hero.png",
            $"rename poster ({renameError})");
        int renamedRefs = scene.RetargetAssets("decals/poster.png", renamed, isDirectory: false);
        check(renamedRefs == 2, $"rename retargets both worlds (got {renamedRefs})");
        check(CountWithAsset(scene, "decals/hero") == 1, "active world uses renamed asset");

        WorldFileCommands.Execute(["world", "Arena"], scene);
        check(CountWithAsset(scene, "decals/hero") == 1, "unvisited world was loaded and retargeted");
        check(scene.IsWorldDirty(worldPath) && scene.IsWorldDirty(arenaPath), "retarget marks both worlds dirty");

        check(
            AssetBrowser.TryRename(assets, "decals", "posters", out string folder, out string folderError)
            && folder == "posters",
            $"rename folder ({folderError})");
        int folderRefs = scene.RetargetAssets("decals", folder, isDirectory: true);
        check(folderRefs == 2, $"folder rename retargets both worlds (got {folderRefs})");
        check(CountWithAsset(scene, "posters/hero") == 1, "folder prefix applied on Arena");
        WorldFileCommands.Execute(["world", "World"], scene);
        check(CountWithAsset(scene, "posters/hero") == 1, "folder prefix applied on World");
    }

    private static int CountWithAsset(EditorSceneState scene, string asset)
    {
        int count = 0;
        foreach (SceneObject obj in scene.Objects)
        {
            if (string.Equals(obj.Asset, asset, StringComparison.Ordinal))
            {
                count++;
            }
        }

        return count;
    }

    private static void TestWorldRenameDelete(
        EditorSceneState scene,
        string projectDir,
        string worldPath,
        string arenaPath,
        Action<bool, string> check)
    {
        WorldFileCommands.Execute(["newworld", "RenameMe"], scene);
        string source = Path.Combine(projectDir, "RenameMe.cs");
        string destination = Path.Combine(projectDir, "RenamedWorld.cs");
        string renamed = WorldFileCommands.RenameWorld(scene, source, "RenamedWorld");
        check(renamed.Contains("renamed RenamedWorld", StringComparison.Ordinal), $"rename draft ({renamed})");
        check(scene.IsCurrentPath(destination), "rename switches the draft path");
        check(!File.Exists(source), "rename of a draft does not leave the old path");

        WorldFileCommands.SaveAll(scene);
        check(File.Exists(destination), "saveall writes the renamed world");
        check(
            File.ReadAllText(destination).Contains("class RenamedWorld", StringComparison.Ordinal),
            "renamed class is written");
        string csproj = File.ReadAllText(scene.Project!.ProjectPath);
        check(csproj.Contains("RenamedWorld.cs", StringComparison.Ordinal), "csproj lists the new name");
        check(!csproj.Contains("RenameMe.cs", StringComparison.Ordinal), "csproj drops the old name");

        string deleted = WorldFileCommands.DeleteWorld(scene, destination);
        check(deleted.Contains("deleted RenamedWorld", StringComparison.Ordinal), $"delete world ({deleted})");
        check(!File.Exists(destination), "delete removes the world file");
        check(!File.ReadAllText(scene.Project.ProjectPath).Contains("RenamedWorld.cs", StringComparison.Ordinal), "delete unregisters the Scene compile");
        check(scene.IsCurrentPath(worldPath) || scene.IsCurrentPath(arenaPath), "delete switches away from the removed world");

        string refused = WorldFileCommands.RenameWorld(scene, worldPath, "a/b");
        check(refused.Contains("identifier", StringComparison.Ordinal), $"refuse invalid world name ({refused})");
    }

    private static void TestEditorSettings(string tempDir, Action<bool, string> check)
    {
        string path = Path.Combine(tempDir, "editor.settings.json");
        EditorSettings missing = EditorSettingsStore.Load(Path.Combine(tempDir, "absent.settings.json"), out string? missingWarning);
        check(missingWarning is null && missing.GridCellSize == EditorSettings.DefaultGridCellSize && missing.RenderLights, "missing settings use defaults silently");

        File.WriteAllText(path, "{ not json");
        EditorSettings corrupt = EditorSettingsStore.Load(path, out string? corruptWarning);
        check(corruptWarning is not null && corrupt.GridCellSize == EditorSettings.DefaultGridCellSize, "corrupt settings warn and use defaults");

        EditorSettings original = new()
        {
            GridCellSize = 2.5f,
            CameraOrbitSpeed = 0.01f,
            LastOpenedFolder = tempDir,
            ShowInspector = false,
            ShowAssets = true,
            ShowWorlds = false,
            ShowObjects = false,
            RenderLights = false,
            ShadowResolution = 1024,
            ShadowStrength = 0.5f
        };
        EditorSettingsStore.Save(path, original);
        EditorSettings reloaded = EditorSettingsStore.Load(path, out string? warning);
        check(
            warning is null
            && reloaded.GridCellSize == 2.5f
            && reloaded.CameraOrbitSpeed == 0.01f
            && reloaded.LastOpenedFolder == tempDir
            && !reloaded.ShowInspector
            && reloaded.ShowAssets
            && !reloaded.ShowWorlds
            && !reloaded.ShowObjects
            && !reloaded.RenderLights
            && reloaded.ShadowResolution == 1024
            && reloaded.ShadowStrength == 0.5f,
            "settings round-trip through source-generated JSON");

        File.WriteAllText(path, "{ \"gridCellSize\": 2 }");
        EditorSettings partial = EditorSettingsStore.Load(path, out string? partialWarning);
        check(partialWarning is null && partial.RenderLights && partial.ShadowResolution == SceneShadows.DefaultMapSize && partial.ShadowStrength == 1f, "older settings files default renderLights on");
    }

    private static void TestAuthoringSpeed(EditorSceneState scene, string projectDir, Action<bool, string> check)
    {
        WorldFileCommands.Execute(["world", "World"], scene);
        int before = scene.Objects.Count;
        SceneObject first = scene.Place(SceneObjectKind.Mesh, new Vector3Data(0f, 0f, 0f));
        first.Asset = "props/post";
        SceneObject second = scene.Place(SceneObjectKind.Sprite, new Vector3Data(2f, 0f, 0f));
        scene.Select(first.Id);
        scene.AddToSelection(second.Id);
        check(scene.SelectionCount == 2 && scene.IsSelected(first.Id) && scene.IsSelected(second.Id), "multi-select holds two ids");

        int duplicated = scene.DuplicateSelected();
        check(duplicated == 2 && scene.Objects.Count == before + 4, "duplicate clones the selection");
        bool copyKeptAsset = false;
        foreach (SceneObject obj in scene.Objects)
        {
            if (scene.IsSelected(obj.Id) && obj.Asset == "props/post")
            {
                copyKeptAsset = true;
                break;
            }
        }

        check(scene.SelectionCount == 2 && copyKeptAsset, "duplicate selects copies and keeps the asset string");
        check(scene.Undo.Undo(scene) && scene.Objects.Count == before + 2 && scene.SelectionCount == 2, "undo after duplicate restores count and selection");

        scene.CopySelected();
        int pasted = scene.PasteClipboard();
        check(pasted == 2 && scene.Objects.Count == before + 4, "paste clones from the clipboard");
        check(scene.Undo.Undo(scene) && scene.Objects.Count == before + 2, "undo after paste restores count");

        scene.SelectAll();
        int selected = scene.SelectionCount;
        check(selected == scene.Objects.Count && selected > 0, "select all covers the world");
        check(scene.RemoveSelected() && scene.Objects.Count == 1 && SceneCameras.FindMain(scene.Objects) is not null, "delete keeps Main Camera");
        check(scene.Undo.Undo(scene) && scene.Objects.Count == selected, "undo after multi-delete restores objects");

        scene.Select(scene.Objects[0].Id);
        check(scene.TryRenameObject(scene.SelectedId!, "lamp_01") && scene.SelectedId == "lamp_01", "rename updates the selected id");
        check(!scene.TryRenameObject("lamp_01", "lamp 01"), "rename refuses whitespace");
        check(!scene.TryRenameObject("lamp_01", ""), "rename refuses an empty id");

        SceneObject leftoverSpot = scene.PlaceLight(SceneLightKind.Spot, new Vector3Data(1f, 2f, 1f));
        leftoverSpot.Light!.InnerConeDegrees = 11f;
        leftoverSpot.Light.OuterConeDegrees = 44f;
        leftoverSpot.Light.Range = 30f;
        scene.Select(leftoverSpot.Id);
        check(
            scene.TrySetSelectedLightKind(SceneLightKind.Point)
            && leftoverSpot.Light.Kind == SceneLightKind.Point
            && leftoverSpot.Light.InnerConeDegrees == 20f
            && leftoverSpot.Light.OuterConeDegrees == 30f
            && leftoverSpot.Light.Range == 30f,
            "switching a spot to a point drops unused cones");
        check(
            scene.TrySetSelectedLightKind(SceneLightKind.Directional)
            && leftoverSpot.Light.Range == 10f,
            "switching to directional drops unused range");
        scene.RemoveSelected();

        string assets = Path.Combine(projectDir, "assets");
        string glb = Path.Combine(assets, "props", "banner.glb");
        Directory.CreateDirectory(Path.GetDirectoryName(glb)!);
        GltfSampleWriter.WriteCubeGlbFile(glb);
        string asset = AssetImportName.FromFile(glb, assets);
        check(asset == "props/banner", "existing file maps to an asset string without extension");
        scene.PlaceImported(SceneObjectKind.Mesh, new Vector3Data(5f, 0f, 0f), asset);
        check(scene.SelectedObject is { Kind: SceneObjectKind.Mesh, Asset: "props/banner" }, "place from an existing asset stores the string");

        AssetKind? unknown = AssetClassifier.Classify("notes.txt", null);
        check(unknown is null, "unknown extension is not a placeable asset");
        check(AssetClassifier.Classify("prop.obj", null) == AssetKind.Model, "obj classifies as a mesh");
    }

    private static void TestEulerRoundTrip(Action<bool, string> check)
    {
        Vector3[] samples =
        [
            new(3f, 0f, 0f),
            new(-3f, 0f, 0f),
            new(0f, 3f, 0f),
            new(0f, 0f, 3f),
            new(12f, 40f, -8f),
            new(-25f, 80f, 15f)
        ];
        foreach (Vector3 euler in samples)
        {
            Quaternion quaternion = Quaternion.CreateFromYawPitchRoll(
                MathHelper.ToRadians(euler.Y),
                MathHelper.ToRadians(euler.X),
                MathHelper.ToRadians(euler.Z));
            Vector3 back = ObjectTransform.ToEulerDegrees(quaternion);
            check(
                MathF.Abs(back.X - euler.X) < 0.05f
                && MathF.Abs(back.Y - euler.Y) < 0.05f
                && MathF.Abs(back.Z - euler.Z) < 0.05f,
                $"euler round-trip ({euler.X},{euler.Y},{euler.Z}) -> ({back.X},{back.Y},{back.Z})");
        }
    }

    private static void TestParenting(EditorSceneState scene, Action<bool, string> check)
    {
        WorldFileCommands.Execute(["world", "World"], scene);
        SceneObject parent = scene.Place(SceneObjectKind.Mesh, new Vector3Data(0f, 0f, 0f));
        SceneObject child = scene.Place(SceneObjectKind.Mesh, new Vector3Data(2f, 0f, 0f));
        string parentId = parent.Id;
        string childId = child.Id;
        check(scene.TrySetObjectParent(childId, parentId) && child.Parent == parentId, "child can parent to another object");
        Vector3 childWorld = ObjectTransform.WorldTranslation(child, scene.Objects);
        check(MathF.Abs(childWorld.X - 2f) < 1e-3f, $"reparent keeps world position (x={childWorld.X})");
        check(MathF.Abs(child.Transform.Position.X - 2f) < 1e-3f, "child local stays the offset from parent");

        check(scene.TrySetObjectRotation(childId, new Vector3Data(3f, 0f, 0f)), "set child pitch");
        Matrix sameWorld = ObjectTransform.AuthoredWorldMatrix(child, scene.Objects);
        check(ObjectTransform.TryWriteLocalFromWorld(child, scene.Objects, sameWorld), "rewrite child from its world");
        check(
            MathF.Abs(child.Transform.Rotation.X - 3f) < 0.05f,
            $"world rewrite keeps child pitch (x={child.Transform.Rotation.X})");
        sameWorld.Translation += new Vector3(0.25f, 0f, 0f);
        check(ObjectTransform.TryWriteLocalPositionFromWorld(child, scene.Objects, sameWorld), "translate child in world");
        check(MathF.Abs(child.Transform.Rotation.X - 3f) < 1e-4f, "translate keeps child pitch");
        check(scene.TrySetObjectRotation(childId, Vector3Data.Zero), "reset child pitch");
        child.Transform.Position = new Vector3Data(2f, 0f, 0f);

        scene.Select(parentId);
        check(scene.TrySetSelectedPosition(new Vector3Data(5f, 0f, 0f)), "move parent");
        Vector3 followed = ObjectTransform.WorldTranslation(child, scene.Objects);
        check(
            MathF.Abs(followed.X - 7f) < 1e-3f && MathF.Abs(child.Transform.Position.X - 2f) < 1e-3f,
            $"parent move follows in world (x={followed.X}), local unchanged");

        SceneObject grandchild = scene.Place(SceneObjectKind.Mesh, new Vector3Data(8f, 0f, 0f));
        string grandchildId = grandchild.Id;
        check(
            scene.TrySetObjectParent(grandchildId, childId) && grandchild.Parent == childId,
            "grandchild can parent to child");
        Vector3 nested = ObjectTransform.WorldTranslation(grandchild, scene.Objects);
        check(MathF.Abs(nested.X - 8f) < 1e-3f, $"reparent nested keeps world (x={nested.X})");

        check(scene.TrySetObjectScale(parentId, new Vector3Data(2f, 2f, 2f)), "scale parent");
        Vector3 scaledChild = ObjectTransform.WorldTranslation(child, scene.Objects);
        Vector3 scaledGrand = ObjectTransform.WorldTranslation(grandchild, scene.Objects);
        check(MathF.Abs(scaledChild.X - 9f) < 1e-3f, $"parent scale follows child (x={scaledChild.X})");
        check(MathF.Abs(scaledGrand.X - 11f) < 1e-3f, $"parent scale follows grandchild (x={scaledGrand.X})");
        check(scene.TrySetObjectScale(parentId, Vector3Data.One), "reset parent scale");

        check(scene.TrySetObjectRotation(parentId, new Vector3Data(0f, 90f, 0f)), "rotate parent");
        Vector3 orbited = ObjectTransform.WorldTranslation(child, scene.Objects);
        Vector3 deepOrbit = ObjectTransform.WorldTranslation(grandchild, scene.Objects);
        check(
            MathF.Abs(orbited.X - 5f) < 1e-2f && MathF.Abs(orbited.Z + 2f) < 1e-2f,
            $"parent yaw orbits child (x={orbited.X}, z={orbited.Z})");
        check(
            MathF.Abs(deepOrbit.X - 5f) < 1e-2f && MathF.Abs(deepOrbit.Z + 3f) < 1e-2f,
            $"parent yaw orbits grandchild (x={deepOrbit.X}, z={deepOrbit.Z})");
        check(scene.TrySetObjectRotation(parentId, Vector3Data.Zero), "reset parent rotation");

        check(!scene.TrySetObjectParent(parentId, childId), "refuses a parent cycle");
        check(!scene.TrySetObjectParent(parentId, grandchildId), "refuses a parent cycle through grandchild");

        int count = scene.Objects.Count;
        scene.Select(parentId);
        check(scene.RemoveSelected() && scene.Objects.Count == count - 3, "deleting parent deletes descendants");
        check(SceneHierarchy.Find(scene.Objects, childId) is null, "child is gone with parent");
        check(scene.Undo.Undo(scene), "undo restores hierarchy");

        SceneObject? restoredChild = SceneHierarchy.Find(scene.Objects, childId);
        check(restoredChild?.Parent == parentId, "undo restores parent id");

        scene.Select(parentId);
        scene.AddToSelection(childId);
        int duplicated = scene.DuplicateSelected();
        check(duplicated == 2, "duplicate parent and child");
        HashSet<string> copyIds = new(StringComparer.Ordinal);
        SceneObject? copyChild = null;
        foreach (SceneObject obj in scene.Objects)
        {
            if (!scene.IsSelected(obj.Id))
            {
                continue;
            }

            copyIds.Add(obj.Id);
            if (obj.Parent is not null)
            {
                copyChild = obj;
            }
        }

        check(copyIds.Count == duplicated, "duplicated objects get unique ids");

        check(
            copyChild is not null && copyChild.Parent != parentId && SceneHierarchy.Find(scene.Objects, copyChild.Parent) is not null,
            "duplicated child remaps parent to the copy");

        check(scene.TryRenameObject(parentId, "group_01"), "rename parent");
        SceneObject? renamedChild = SceneHierarchy.Find(scene.Objects, childId);
        check(renamedChild?.Parent == "group_01", "rename rewrites child parent ids");

        if (scene.FilePath is string path)
        {
            string saved = WorldFileCommands.Save(scene);
            WorldReadResult reread = WorldCodeReader.ReadFile(path);
            check(
                saved.StartsWith("saved", StringComparison.Ordinal)
                    && reread.Scene.Objects.Exists(obj => obj.Parent == "group_01"),
                $"parent survives world-file save ({saved})");
        }
    }
}
