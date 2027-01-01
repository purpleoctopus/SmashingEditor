using System.Diagnostics;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using SmashingEditor.Assets;
using SmashingEditor.Core.Scenes;
using SmashingEditor.World;
using SmashingEditor.World.Runtime;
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
                File.Exists(WorldRuntimeScaffolder.WorldAssemblyPath(projectDir))
                && File.Exists(WorldRuntimeScaffolder.RuntimeAssemblyPath(projectDir)),
                "new project copies shared world assemblies");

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
                if (scene.Objects[i].Mesh is not null)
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
            Check(scene.TryRemoveComponent(AddableComponent.Mesh), "can remove mesh component");
            Check(scene.TryAddComponent(AddableComponent.Sprite), "can add sprite component");
            Check(scene.SelectedObject is { Sprite: not null, Mesh: null, Render.Billboard: true }, "sprite defaults billboard on");
            Check(scene.TrySetSelectedFilter(SpriteFilter.Linear), "inspector can set filter");
            Check(scene.SelectedObject?.Render.Filter == SpriteFilter.Linear, "filter stored");
            Check(scene.TryRemoveComponent(AddableComponent.Sprite), "can remove sprite component");
            Check(scene.TryAddComponent(AddableComponent.Mesh), "can add mesh component");
            Check(scene.TrySetSelectedShape(MeshShape.Sphere), "inspector can set mesh shape");
            Check(scene.SelectedObject?.Shape == MeshShape.Sphere, "mesh shape stored");
            Check(scene.TrySetSelectedTags(["spawn", "breakable"]), "inspector can set tags");
            Check(scene.SelectedObject?.Tags is ["spawn", "breakable"], "tags stored");

            TestUndo(scene, Check);
            TestStackedComponents(scene, Check);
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
            TestColliderGizmos(Check);
            TestCollisionEventChanges(Check);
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

    private static void TestStackedComponents(EditorSceneState scene, Action<bool, string> check)
    {
        WorldFileCommands.Execute(["world", "World"], scene);
        scene.Place(SceneObjectKind.Mesh, new Vector3Data(5f, 0f, 0f));
        check(scene.TryAddComponent(AddableComponent.Light), "can add a light component to a mesh");
        check(
            scene.SelectedObject is { Mesh: not null, Light: not null },
            "adding a light keeps the mesh component");
        check(scene.TrySetSelectedLightEnabled(false), "can disable the light component");
        check(
            scene.SelectedObject is { Light.Enabled: false, Render.Visible: true },
            "object stays active when the light component is off");
        check(scene.TrySetSelectedRendererEnabled(false), "can disable the mesh component");
        check(
            scene.SelectedObject is { Render.Enabled: false, Render.Visible: true },
            "object stays active when the mesh component is off");
        check(scene.TryAddComponent(AddableComponent.Camera), "can add a camera beside the light");
        check(
            scene.SelectedObject is { Camera: not null, Light: not null, Mesh: not null }
            && scene.SelectedObject.Components is [MeshData, LightData, CameraData],
            "camera stacks on the mesh with the light");
        check(scene.TryRemoveComponent(AddableComponent.Camera), "can remove camera component");
        check(scene.SelectedObject is { Camera: null, Light: not null, Mesh: not null }, "removing camera leaves mesh and light");
        check(scene.TryRemoveComponent(AddableComponent.Light), "can remove light component");
        check(scene.SelectedObject?.Light is null, "light component is gone");
        check(scene.TryAddComponent(AddableComponent.Collider), "can add a collider");
        check(scene.SelectedObject is { Collider: not null, Mesh: not null }, "collider stacks on the mesh");
        check(scene.TrySetSelectedColliderIsTrigger(true), "can mark the collider as a trigger");
        check(scene.SelectedObject is { Collider.IsTrigger: true }, "trigger flag sticks");
        check(scene.TrySetColliderEdit(ColliderEditTarget.Collider), "can enter collider gizmo edit");
        check(scene.ColliderEdit == ColliderEditTarget.Collider, "gizmo follows the 3D collider");
        check(scene.TrySetSelectedColliderCenter(new Vector3Data(2f, 0f, 0f)), "can offset the collider center");
        check(
            scene.SelectedObject is { } selectedCollider
            && scene.TryGetGizmoOrigin(out Vector3Data gizmoOrigin)
            && Near(
                ObjectTransform.ToXna(gizmoOrigin),
                ColliderGizmos.WorldCenter(selectedCollider, selectedCollider.Collider!.Center, scene.Objects)),
            "collider gizmo sits on the collider world center");
        check(scene.TryAddComponent(AddableComponent.Collider2D), "can add a 2D collider");
        check(scene.SelectedObject is { Collider2D: not null, Collider: not null }, "3D and 2D colliders can stack");
        check(scene.TrySetColliderEdit(ColliderEditTarget.Collider2D), "Edit Collider 2D is exclusive");
        check(scene.ColliderEdit == ColliderEditTarget.Collider2D, "gizmo follows the 2D collider");
        check(scene.TryRemoveComponent(AddableComponent.Collider2D), "can remove Collider 2D");
        check(scene.ColliderEdit == ColliderEditTarget.None, "removing the edited collider leaves object gizmos");
        check(scene.TryRemoveComponent(AddableComponent.Collider), "can remove Collider");
        check(scene.SelectedObject is { Collider: null, Collider2D: null, Mesh: not null }, "removing colliders leaves the mesh");
        scene.Select("main");
        check(!scene.TryRemoveComponent(AddableComponent.Camera), "cannot remove Camera from Main Camera");
        check(scene.SelectedObject?.Camera is not null, "Main Camera still has Camera");
        WorldFileCommands.Execute(["world", "Arena"], scene);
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
        Vector3 front = Vector3.Transform(new Vector3(0f, 0f, -0.1f), ObjectTransform.WorldMatrix(billboard, camera));
        Vector3 back = Vector3.Transform(new Vector3(0f, 0f, 0.1f), ObjectTransform.WorldMatrix(billboard, camera));
        check(
            Vector3.DistanceSquared(front, camera) < Vector3.DistanceSquared(back, camera),
            "billboard front (−Z) faces the camera");

        Vector3 right = Vector3.Transform(new Vector3(0.5f, 0f, 0f), ObjectTransform.WorldMatrix(billboard, camera));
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
        check(scene.SelectedObject is { Asset: "props/crate", Mesh: not null }, "imported asset string is props/crate");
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
        check(Extents(corners, c => c.Y, -1.5f, 1.5f), "selection box Y is centered on the transform");
        check(Extents(corners, c => c.Z, 18f, 22f), "selection box Z follows non-uniform scale");
        check(
            Near(ObjectTransform.WorldTranslation(scaled, [scaled]), new Vector3(10f, 0f, 20f)),
            "gizmo origin is the geometric center");

        EditorSceneState snap = EditorSceneState.CreateUntitled();
        SceneObject lifted = snap.Place(SceneObjectKind.Mesh, new Vector3Data(0f, 4f, 0f));
        check(
            snap.TrySnapSelectedY(0f)
            && Near(ObjectTransform.ToXna(lifted.Transform.Position), new Vector3(0f, 0.5f, 0f)),
            "ground snap rests a centered cube on y = 0");

        SceneObject rotated = SceneObject.CreateMesh("turn", Vector3Data.Zero);
        rotated.Transform.Scale = new Vector3Data(2f, 1f, 1f);
        rotated.Transform.Rotation = new Vector3Data(0f, 90f, 0f);
        Vector3[] spun = ObjectTransform.WorldCorners(rotated, Vector3.Zero);
        check(Extents(spun, c => c.X, -0.5f, 0.5f), "selection box X follows yaw + non-uniform scale");
        check(Extents(spun, c => c.Z, -1f, 1f), "selection box Z follows yaw + non-uniform scale");
    }

    private static void TestColliderGizmos(Action<bool, string> check)
    {
        SceneObject scaled = SceneObject.CreateMesh("col", Vector3Data.Zero);
        scaled.Transform.Scale = new Vector3Data(2f, 3f, 4f);
        scaled.Collider = new ColliderData { Size = Vector3Data.One };
        Vector3[] corners = ColliderGizmos.BoxCorners(
            scaled,
            scaled.Collider.Center,
            scaled.Collider.Size,
            [scaled]);
        check(Extents(corners, c => c.X, -1f, 1f), "collider box X follows non-uniform scale");
        check(Extents(corners, c => c.Y, -1.5f, 1.5f), "collider box Y is centered on the pivot");
        check(Extents(corners, c => c.Z, -2f, 2f), "collider box Z follows non-uniform scale");

        scaled.Collider.Center = new Vector3Data(1f, 0f, 0f);
        check(
            Near(ColliderGizmos.WorldCenter(scaled, scaled.Collider.Center, [scaled]), new Vector3(2f, 0f, 0f)),
            "collider center follows object scale");

        SceneObject plane = SceneObject.CreateMesh("foot", Vector3Data.Zero);
        plane.Transform.Scale = new Vector3Data(2f, 9f, 3f);
        plane.Collider2D = new Collider2DData { Size = Vector3Data.One };
        Vector3[] footprint = ColliderGizmos.BoxCorners(
            plane,
            plane.Collider2D.Center,
            new Vector3Data(plane.Collider2D.Size.X, 0f, plane.Collider2D.Size.Z),
            [plane]);
        check(Extents(footprint, c => c.X, -1f, 1f), "2D collider box X follows object scale");
        check(Extents(footprint, c => c.Y, 0f, 0f), "2D collider box ignores Y size");
        check(Extents(footprint, c => c.Z, -1.5f, 1.5f), "2D collider box Z follows object scale");
    }

    private static void TestCollisionEventChanges(Action<bool, string> check)
    {
        WorldObject lamp = new() { Id = "lamp", HasLight = true, LightEnabled = false };
        WorldObject zone = new() { Id = "zone", HasCollider = true, ColliderIsTrigger = true };
        WorldObject player = new() { Id = "player", HasCollider = true };
        LightComponent light = lamp.GetComponent<LightComponent>()!;
        ColliderComponent trigger = zone.GetComponent<ColliderComponent>()!;
        trigger.OnTriggerEnter += _ => light.Enabled = true;
        trigger.OnTriggerExit += _ => light.Enabled = false;

        LoadedWorld world = new("events", new WorldSettings(), [lamp, zone, player]);
        WorldSpawn[] spawns = [];
        PackedLight[] lights = [];
        void Sync() => WorldPlayback.Sync(world, ref spawns, ref lights, out _);

        Sync();
        Sync();
        check(lights.Length == 1, "light enabled by a trigger on the first sync turns on next frame");

        player.Transform.Position = new System.Numerics.Vector3(10f, 0f, 0f);
        Sync();
        Sync();
        check(lights.Length == 0, "light disabled by a trigger exit turns off next frame");

        player.Transform.Position = System.Numerics.Vector3.Zero;
        Sync();
        Sync();
        check(lights.Length == 1, "light enabled by a trigger after a move turns on next frame");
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
        check(!ShadowProjection.IsThinCaster(new BoundingBox(new Vector3(-0.5f, -0.5f, -0.5f), new Vector3(0.5f, 0.5f, 0.5f))), "a unit cube is a closed caster (both faces)");
        check(SceneShadows.ClosedCasterInset(512) > SceneShadows.ClosedCasterInset(2048), "low-res closed casters inset more to hide acne");
        check(SceneShadows.ClampResolution(512) == 1024, "legacy 512 maps to the new Low step");
        check(SceneShadows.Resolutions[^1] == 8192, "Very High is 8192");

        Vector3 slabLamp = new(0f, 2f, 1.5f);
        check(
            ShadowProjection.TryPointFace(slabLamp, 12f, ShadowProjection.PointFaceNegY, out Matrix downView, out Matrix downProj)
            && InShadowClip(downView, downProj, new Vector3(0f, 0f, 1.5f))
            && InShadowClip(downView, downProj, new Vector3(0.6f, 0f, 1.5f))
            && PerspectiveFov(downProj) <= MathHelper.ToRadians(ShadowProjection.PointFaceFovDegrees + 0.01f),
            "the -Y cubemap face covers the floor under an overhead lamp");

        BoundingBox saved = new(new Vector3(-1.042f, 1.970f, -3.256f), new Vector3(3.056f, 3.607f, 2.601f));
        Vector3 savedLamp = new(1.059f, 4.020f, 2.448f);
        Vector3 underLamp = new(savedLamp.X, saved.Min.Y, savedLamp.Z);
        Vector3 nudgedLamp = savedLamp + new Vector3(0f, 0f, 0.02f);
        check(
            ShadowProjection.TryPointFace(savedLamp, 12f, ShadowProjection.PointFaceNegY, out Matrix savedView, out Matrix savedProj)
            && InShadowClip(savedView, savedProj, underLamp),
            "the saved EmptyWorld lamp's down face covers the floor under the lamp");
        check(
            ShadowProjection.TryPointFace(nudgedLamp, 12f, ShadowProjection.PointFaceNegY, out Matrix nudgedView, out Matrix nudgedProj)
            && InShadowClip(nudgedView, nudgedProj, new Vector3(nudgedLamp.X, saved.Min.Y, nudgedLamp.Z)),
            "moving that lamp 0.02 still covers the floor under the lamp");
        SceneObject spunLamp = SceneObject.CreateLight("spun", SceneLightKind.Point, new Vector3Data(0f, 2f, 1.5f));
        spunLamp.Light!.Range = 12f;
        spunLamp.Transform.Rotation = new Vector3Data(40f, 90f, 10f);
        SceneObject unspunLamp = SceneObject.CreateLight("unspun", SceneLightKind.Point, new Vector3Data(0f, 2f, 1.5f));
        unspunLamp.Light!.Range = 12f;
        check(
            ShadowProjection.TryFromLight(spunLamp, scene, out ShadowCamera spunCam)
            && ShadowProjection.TryFromLight(unspunLamp, scene, out ShadowCamera unspunCam)
            && MathF.Abs(ShadowProjection.ClipDepth(Vector3.Zero, spunCam.ViewProjection)
                - ShadowProjection.ClipDepth(Vector3.Zero, unspunCam.ViewProjection)) < 1e-4f,
            "point cubemap faces ignore gizmo rotation");

        Vector3 raisedLamp = new(0f, 8f, 0f);
        Vector3 cubeOnFloor = new(0f, 0.5f, 0f);
        check(
            ShadowProjection.TryPointFace(raisedLamp, 12f, ShadowProjection.PointFaceNegY, out Matrix raisedView, out Matrix raisedProj)
            && InShadowClip(raisedView, raisedProj, cubeOnFloor)
            && InShadowClip(raisedView, raisedProj, new Vector3(1f, 0f, 0f)),
            "raising a point lamp still covers the cube and floor on the down face");

        Vector3 sideLamp = new(-2f, 0.4f, 0f);
        Vector3 cubeCenter = new(0f, 0.5f, 0f);
        Vector3 floorBehind = new(2.5f, 0.05f, 0f);
        check(
            ShadowProjection.PointFaceFromDirection(cubeCenter - sideLamp) == ShadowProjection.PointFacePosX,
            "a lamp west of a cube samples the +X face");
        check(
            ShadowProjection.TryPointFace(sideLamp, 12f, ShadowProjection.PointFacePosX, out Matrix sideView, out Matrix sideProj)
            && InShadowClip(sideView, sideProj, cubeCenter)
            && InShadowClip(sideView, sideProj, floorBehind),
            "the +X cubemap face covers the cube and the floor behind it");
        Vector3 fartherLamp = new(-6f, 1.2f, 0f);
        check(
            ShadowProjection.TryPointFace(fartherLamp, 12f, ShadowProjection.PointFacePosX, out Matrix farView, out Matrix farProj)
            && InShadowClip(farView, farProj, cubeCenter)
            && InShadowClip(farView, farProj, new Vector3(4f, 0.05f, 0f)),
            "moving the lamp farther from the cube still covers a longer umbra on +X");

        Vector3 lampA = new(0f, 2f, 0f);
        Vector3 lampB = new(8f, 2f, 0f);
        check(
            ShadowProjection.TryPointFace(lampA, 12f, ShadowProjection.PointFaceNegY, out Matrix lookA, out _)
            && ShadowProjection.TryPointFace(lampB, 12f, ShadowProjection.PointFaceNegY, out Matrix lookB, out _)
            && Vector3.Distance(lookA.Translation, lookB.Translation) > 1f,
            "each point light's cubemap is from its own origin, not a shared caster AABB");
        ShadowProjection.CubeFaceRect(4096, ShadowProjection.PointFaceNegY, out int faceX, out int faceY, out int faceSize);
        check(faceSize == 1024 && faceX == 3072 && faceY == 0, "six faces pack into a 4×2 atlas at mapSize/4");
        check(SceneShadows.PointAtlasSize(1024) == 1024, "Low atlas is 1024");
        check(SceneShadows.PointAtlasSize(2048) == 2048, "Medium atlas is 2048");
        check(SceneShadows.PointAtlasSize(4096) == 4096, "High atlas is 4096");
        check(SceneShadows.PointAtlasSize(8192) == 8192, "Very High atlas is 8192");
        check(
            SceneShadows.PointAtlasSize(1024) < SceneShadows.PointAtlasSize(2048)
            && SceneShadows.PointAtlasSize(2048) < SceneShadows.PointAtlasSize(4096)
            && SceneShadows.PointAtlasSize(4096) < SceneShadows.PointAtlasSize(8192),
            "each shadow-quality step doubles the atlas");
        SceneObject sun = SceneObject.CreateLight("sun", SceneLightKind.Directional, new Vector3Data(0f, 10f, 0f));
        SceneObject[] lamps = new SceneObject[5];
        for (int i = 0; i < lamps.Length; i++)
        {
            lamps[i] = SceneObject.CreateLight("lamp_" + i, SceneLightKind.Point, new Vector3Data(i * 2f, 2f, 0f));
            lamps[i].Light!.Range = 20f;
        }

        SceneObject[] five = [sun, .. lamps];
        SceneObject[] visible = new SceneObject[SceneLighting.MaxVisibleLights];
        int visibleCount = SceneLighting.CollectVisibleLights(five, visible);
        SceneObject[] shadow = new SceneObject[SceneLighting.MaxAtlasLights];
        int shadowCount = SceneLighting.SelectShadowCasters(visible.AsSpan(0, visibleCount), shadow);
        check(visibleCount == 6, "visible lights are not capped at 3");
        check(shadowCount == 6 && shadow[0].Id == "sun", "atlas candidates take the directional first, then remaining");
        SceneObject[] extra = new SceneObject[SceneLighting.MaxAdditionalLights];
        int extraCount = SceneLighting.FillAdditionalLights(
            visible.AsSpan(0, visibleCount),
            shadow.AsSpan(0, shadowCount),
            five,
            new Vector3(0f, 1f, 0f),
            extra);
        check(extraCount == 3, "lights past the 3 shader slots fill additional (and can still sample the atlas)");
        Rectangle[] tiles = new Rectangle[8];
        bool[] fourSpots = [false, false, false, false];
        int packedSpots = ShadowAtlas.Pack(fourSpots, 8192, tiles, out int spotTile);
        check(packedSpots == 4 && spotTile == 4096, "four spots share one 8192 atlas at 4096 tiles");
        bool[] oneDir = [false];
        int packedSun = ShadowAtlas.Pack(oneDir, 4096, tiles, out int sunTile);
        check(packedSun == 1 && sunTile == 4096, "one directional can fill a High atlas");
        int[] want1024 = [1024];
        int packedRequest = ShadowAtlas.Pack(oneDir, 4096, tiles, out int requestTile, want1024);
        check(packedRequest == 1 && requestTile == 1024, "per-light resolution can request a smaller tile than the atlas");
        SceneObject noShadow = SceneObject.CreateLight("off", SceneLightKind.Point, new Vector3Data(0f, 2f, 0f));
        noShadow.Light!.ShadowType = LightShadowType.None;
        SceneObject[] mixed = [sun, noShadow];
        int mixedVisible = SceneLighting.CollectVisibleLights(mixed, visible);
        int mixedShadow = SceneLighting.SelectShadowCasters(visible.AsSpan(0, mixedVisible), shadow);
        check(mixedVisible == 2 && mixedShadow == 1 && shadow[0].Id == "sun", "Shadow Type None is skipped by the atlas packer");
        SceneObject disabled = SceneObject.CreateLight("disabled", SceneLightKind.Point, new Vector3Data(0f, 2f, 0f));
        disabled.Light!.Enabled = false;
        int disabledCount = SceneLighting.CollectVisibleLights([sun, disabled], visible);
        check(disabledCount == 1 && visible[0].Id == "sun", "disabled light component is not a preview light");
        SceneObject crateLamp = SceneObject.CreateMesh("crate_lamp", new Vector3Data(1f, 0f, 0f));
        crateLamp.Light = new LightData { Kind = SceneLightKind.Point, Intensity = 1f };
        int stackedCount = SceneLighting.CollectVisibleLights([crateLamp], visible);
        check(stackedCount == 1 && visible[0].Id == "crate_lamp", "a mesh with a light component still lights the scene");
        crateLamp.Render.Enabled = false;
        int meshOff = SceneLighting.CollectVisibleLights([crateLamp], visible);
        check(meshOff == 1, "disabling the mesh leaves the light on");
        crateLamp.Light.Enabled = false;
        int bothOff = SceneLighting.CollectVisibleLights([crateLamp], visible);
        check(bothOff == 0, "disabling the light component stops contribution");
        bool[] twoPoints = [true, true];
        int packedPoints = ShadowAtlas.Pack(twoPoints, 8192, tiles, out int pointTile);
        check(packedPoints == 2 && pointTile == 2048, "two point lights keep 2048 faces in one 8192 atlas");
        bool[] fourPoints = [true, true, true, true];
        int packedFour = ShadowAtlas.Pack(fourPoints, 8192, tiles, out int fourTile);
        check(packedFour == 4 && fourTile == 1024, "four point lights drop to 1024 faces rather than allocating a fourth map");
        Rectangle pointBlock = new(0, 0, 8192, 4096);
        Vector4 blockUv = ShadowAtlas.ToUv(pointBlock, 8192);
        Vector4 posZ = ShadowAtlas.FaceUv(blockUv, ShadowProjection.PointFacePosZ);
        Viewport posZVp = ShadowAtlas.FaceViewport(pointBlock, ShadowProjection.PointFacePosZ);
        check(
            MathF.Abs(posZ.Y - posZVp.Y / 8192f) < 1e-5f
            && MathF.Abs(posZ.W - posZVp.Height / 8192f) < 1e-5f
            && MathF.Abs(posZ.W - 0.5f * blockUv.W) < 1e-5f,
            "point face +Z is row 1 of a 4×2 block (half the rect height, not 0.25)");
        check(
            MathF.Abs(0.25f * blockUv.W - posZVp.Height / 8192f) > 0.02f,
            "0.25×block height would miss the drawn face (the shared-atlas umbra bug)");
        check(SceneLighting.MaxVisibleLights == 256 && SceneLighting.MaxPerObjectLights == 9, "URP Forward-style caps");
        check(SceneLighting.MaxAtlasLights == 8 && SceneLighting.MaxShaderShadowSlots == 3, "one atlas, three shader shadow slots");
        check(SceneLighting.AdditionalTextureWidth == 72, "additional buffer stores atlas rect and VP rows");
        string lightingXnb = Path.Combine(AppContext.BaseDirectory, "Content", "Lighting.xnb");
        check(
            File.Exists(lightingXnb)
            && CompiledEffectFile.TryExtractFromXnb(File.ReadAllBytes(lightingXnb), out byte[] lightingMgfx)
            && !CompiledEffectFile.HasDesktopGlPixelPackOverflow(lightingMgfx),
            "Lighting.xnb pixel pack stays loadable");
        SceneObject[] fourLamps = [lamps[0], lamps[1], lamps[2], lamps[3]];
        int fourVisible = SceneLighting.CollectVisibleLights(fourLamps, visible);
        int fourShadow = SceneLighting.SelectShadowCasters(visible.AsSpan(0, fourVisible), shadow);
        Vector3 floorOrigin = new(0f, 2f, -50f);
        int farExtra = SceneLighting.FillAdditionalLights(
            visible.AsSpan(0, fourVisible),
            shadow.AsSpan(0, fourShadow),
            fourLamps,
            floorOrigin,
            extra);
        check(fourShadow == 4 && farExtra == 0, "origin-only range drops a 4th lamp past a long floor's pivot");
        int floorExtra = SceneLighting.FillAdditionalLights(
            visible.AsSpan(0, fourVisible),
            shadow.AsSpan(0, fourShadow),
            fourLamps,
            floorOrigin,
            extra,
            objectRadius: 40f);
        check(floorExtra == 1 && extra[0].Id == "lamp_3", "mesh radius keeps a 4th lamp that still overlaps the floor");
        check(SceneShadows.ClosedCasterInset(1024) > SceneShadows.ClosedCasterInset(4096), "point faces inset for the atlas cell, not the full map");
        Vector3 savedTop = new(1.238593f, 5.133394f, 87.41737f);
        Vector3 savedPointLamp = new(1.15374f, 12.43457f, 87.40891f);
        check(
            ShadowProjection.TryPointFace(savedPointLamp, 30f, ShadowProjection.PointFaceNegY, out Matrix discView, out Matrix discProj)
            && InShadowClip(discView, discProj, savedTop),
            "EmptyWorld cube top stays in the -Y face at the saved lamp height");
        Vector3 probe = new(1f, -2f, 0.5f);
        check(
            ShadowProjection.TryPointFace(slabLamp, 12f, ShadowProjection.PointFaceNegY, out Matrix hlslView, out Matrix hlslProj)
            && MathF.Abs(
                ShadowProjection.ClipDepth(probe, hlslView * hlslProj)
                - ShadowProjection.ClipDepth(probe, PointFaceViewProjectionHlsl(slabLamp, 12f, ShadowProjection.PointFaceNegY))) < 1e-5f,
            "HLSL look-at × 94° projection matches CreateLookAt for the down face");

        bool facesMatch = true;
        Vector3[] faceProbes =
        [
            new(3f, 0.4f, 0.2f),
            new(-3f, 0.4f, -0.2f),
            new(0.2f, 3f, 0.4f),
            new(0.2f, -3f, 0.4f),
            new(0.2f, 0.4f, 3f),
            new(-0.2f, 0.4f, -3f)
        ];
        for (int face = 0; face < ShadowProjection.CubeFaceCount; face++)
        {
            Vector3 world = slabLamp + faceProbes[face];
            if (!ShadowProjection.TryPointFace(slabLamp, 12f, face, out Matrix faceView, out Matrix faceProj)
                || !ShadowProjection.TryPointFaceUvDepth(world - slabLamp, face, 12f, out Vector2 local, out float depth))
            {
                facesMatch = false;
                break;
            }

            Vector4 clip = Vector4.Transform(new Vector4(world, 1f), faceView * faceProj);
            float ndcX = clip.X / clip.W;
            float ndcY = clip.Y / clip.W;
            float clipDepth = clip.Z / clip.W;
            float expectU = ndcX * 0.5f + 0.5f;
            float expectV = 1f - (ndcY * 0.5f + 0.5f);
            if (MathF.Abs(local.X - expectU) > 1e-5f
                || MathF.Abs(local.Y - expectV) > 1e-5f
                || MathF.Abs(depth - clipDepth) > 1e-5f)
            {
                facesMatch = false;
                break;
            }
        }

        check(facesMatch, "scalar cubemap UV and depth match CreateLookAt on all six faces");
        Vector3 yzSeam = slabLamp + new Vector3(0.2f, -2f, 2f);
        check(
            ShadowProjection.TryPointFaceUvDepth(yzSeam - slabLamp, ShadowProjection.PointFaceNegY, 12f, out Vector2 seamDown, out _)
            && ShadowProjection.TryPointFaceUvDepth(yzSeam - slabLamp, ShadowProjection.PointFacePosZ, 12f, out Vector2 seamBack, out _)
            && seamDown.Y is > 0.02f and < 0.98f
            && seamBack.Y is > 0.02f and < 0.98f
            && MathF.Abs(seamDown.X - seamBack.X) < 1e-5f,
            "45° cube edge sits inside both faces (Unity guard FOV, not the clip plane)");

        Vector3 savedSideLamp = new(-0.1103162f, 4.191536f, 49.26256f);
        Vector3 savedCube = new(1.238593f, 3.597129f, 49.11085f);
        Vector3 savedFloorBehind = new(6f, 2.514f, 49.11085f);
        check(
            ShadowProjection.PointFaceFromDirection(savedFloorBehind - savedSideLamp) == ShadowProjection.PointFacePosX,
            "saved side lamp samples the floor behind the cube on +X, not -Y");
        check(
            ShadowProjection.TryPointFace(savedSideLamp, 30f, ShadowProjection.PointFacePosX, out Matrix savedSideView, out Matrix savedSideProj)
            && InShadowClip(savedSideView, savedSideProj, savedCube)
            && InShadowClip(savedSideView, savedSideProj, savedFloorBehind)
            && ShadowProjection.TryPointFaceUvDepth(savedFloorBehind - savedSideLamp, ShadowProjection.PointFacePosX, 30f, out _, out float savedDepth)
            && MathF.Abs(savedDepth - ShadowProjection.ClipDepth(savedFloorBehind, savedSideView * savedSideProj)) < 1e-5f,
            "saved side lamp +X face covers the cube and the long floor umbra");

        Vector3 farLamp = new(0.03331405f, 6.922969f, 56.3144f);
        Vector3 cubeTowardLamp = new(1.238593f, 3.038164f, 49.61085f);
        Vector3 floorAtContact = new(1.238593f, 2.514f, 48.61085f);
        check(
            ShadowProjection.PointFaceFromDirection(floorAtContact - farLamp) == ShadowProjection.PointFaceNegZ,
            "a distant side lamp hits the floor contact on -Z");
        ShadowProjection.TryPointFace(farLamp, 30f, ShadowProjection.PointFaceNegZ, out Matrix contactView, out Matrix contactProj);
        float cubeClip = ShadowProjection.ClipDepth(cubeTowardLamp, contactView * contactProj);
        float floorClip = ShadowProjection.ClipDepth(floorAtContact, contactView * contactProj);
        float ndcDelta = MathF.Abs(floorClip - cubeClip);
        float linearDelta = MathF.Abs(
            ShadowProjection.LinearFromClipDepth(floorClip, 30f)
            - ShadowProjection.LinearFromClipDepth(cubeClip, 30f));
        check(ndcDelta < 0.006f, "clip z/w at 8 units is already packed near 1");
        check(linearDelta > 0.8f, "look-axis distance still separates the cube from floor contact");
        check(
            0.001f + 8f / 2048f > ndcDelta,
            "High-res NDC texel bias is larger than that packed delta (would drop the umbra)");
        check(
            MathF.Abs(ShadowProjection.LinearFromClipDepth(cubeClip, 30f) - (farLamp.Z - cubeTowardLamp.Z)) < 0.05f,
            "linear invert of stored z/w recovers look-axis distance to the cube");

        Vector3 closeLamp = new(1.278849f, 4.169838f, 49.21774f);
        Vector3 closeCube = new(1.238593f, 2.538164f, 49.11085f);
        check(
            ShadowProjection.TryPointFace(closeLamp, 30f, ShadowProjection.PointFaceNegY, out _, out _),
            "saved close overhead lamp builds a -Y face");
        Matrix closeWorld = Matrix.CreateTranslation(closeCube);
        check(
            DepthFacing(new Vector3(0f, 1f, 0f), Vector3.Up, closeWorld, closeLamp) > 0f,
            "cube top faces the close overhead lamp (keep in the depth map)");
        check(
            DepthFacing(new Vector3(0.5f, 0.5f, 0f), Vector3.Right, closeWorld, closeLamp) < 0f,
            "cube sides face away from a centered overhead lamp (discard; they stamp corner teeth)");
        Matrix wallWorld = Matrix.Identity;
        check(
            DepthFacing(new Vector3(-0.5f, 0.5f, 0f), Vector3.Left, wallWorld, sideLamp) > 0f,
            "a lamp west of a cube keeps the -X wall in the depth map");
        check(
            DepthFacing(new Vector3(0.5f, 0.5f, 0f), Vector3.Right, wallWorld, sideLamp) < 0f,
            "that lamp still discards the far +X wall");
    }

    private static Matrix PointFaceViewProjectionHlsl(Vector3 eye, float range, int face)
    {
        ShadowProjection.PointFaceLook(face, out Vector3 look, out Vector3 up);
        Vector3 zaxis = Vector3.Normalize(-look);
        Vector3 xaxis = Vector3.Normalize(Vector3.Cross(up, zaxis));
        Vector3 yaxis = Vector3.Cross(zaxis, xaxis);
        Matrix view = new()
        {
            M11 = xaxis.X,
            M12 = yaxis.X,
            M13 = zaxis.X,
            M14 = 0f,
            M21 = xaxis.Y,
            M22 = yaxis.Y,
            M23 = zaxis.Y,
            M24 = 0f,
            M31 = xaxis.Z,
            M32 = yaxis.Z,
            M33 = zaxis.Z,
            M34 = 0f,
            M41 = -Vector3.Dot(xaxis, eye),
            M42 = -Vector3.Dot(yaxis, eye),
            M43 = -Vector3.Dot(zaxis, eye),
            M44 = 1f
        };
        float n = ShadowProjection.PointFaceNear;
        float f = MathF.Max(range, n + 1f);
        float tanHalf = ShadowProjection.PointFaceTanHalf;
        Matrix proj = new()
        {
            M11 = 1f / tanHalf,
            M22 = 1f / tanHalf,
            M33 = f / (n - f),
            M34 = -1f,
            M43 = n * f / (n - f)
        };
        return view * proj;
    }

    private static float PerspectiveFov(Matrix projection) =>
        2f * MathF.Atan(1f / projection.M22);

    private static float DepthFacing(Vector3 position, Vector3 normal, Matrix world, Vector3 lightPosition)
    {
        Vector3 worldPos = Vector3.Transform(position, world);
        Vector3 worldNormal = Vector3.TransformNormal(normal, world);
        return Vector3.Dot(worldNormal, lightPosition - worldPos);
    }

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
        check(scene.SelectedObject is { Mesh: not null, Asset: "props/banner" }, "place from an existing asset stores the string");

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
