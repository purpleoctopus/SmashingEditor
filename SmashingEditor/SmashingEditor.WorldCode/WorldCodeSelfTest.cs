using SmashingEditor.Core.Scenes;

namespace SmashingEditor.WorldCode;

public static class WorldCodeSelfTest
{
    public static int Run(string sampleWorldPath)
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

        Console.WriteLine("world code self-test");
        string original = File.ReadAllText(sampleWorldPath);
        WorldReadResult read = WorldCodeReader.Read(original, sampleWorldPath);
        Check(read.Scene.Objects.Count == 6, $"sample has 6 objects (got {read.Scene.Objects.Count})");
        Check(read.Scene.Objects[0] is { Id: "main", Kind: SceneObjectKind.Camera }, "sample has Main Camera");
        Check(read.Scene.Objects[0].Camera is { Main: true }, "sample Main Camera is marked Main");
        Vector3Data expectedLook = SceneCameras.LookRotation(SceneCameras.DefaultPosition, Vector3Data.Zero);
        Check(
            MathF.Abs(read.Scene.Objects[0].Transform.Rotation.X - expectedLook.X) <= 1e-4f
            && MathF.Abs(read.Scene.Objects[0].Transform.Rotation.Y - expectedLook.Y) <= 1e-4f,
            "sample Main Camera pitches toward the origin");
        Check(
            read.Scene.Objects[1].Transform.Position is { X: 2f, Y: 0f, Z: -3f },
            "crate position includes a negative Z");
        Check(read.Scene.Objects[2].Render.Billboard, "poster is billboarded");
        Check(read.Scene.Objects[2].Render.Filter == SpriteFilter.Point, "poster defaults to point filter");
        Check(read.Scene.Settings.Lights is null, "sample lights live on objects, not Settings");
        Check(read.Scene.Objects[3] is { Id: "sun", Kind: SceneObjectKind.Light }, "sample sun is a light object");
        Check(read.Scene.Objects[3].Light?.Kind == SceneLightKind.Directional, "sample sun is directional");
        Check(read.Scene.Objects[4] is { Id: "lamp", Kind: SceneObjectKind.Light }, "sample lamp is a light object");
        Check(read.Scene.Objects[4].Light?.Kind == SceneLightKind.Point, "sample lamp is a point light");
        Check(read.Scene.Objects[5] is { Id: "spot", Kind: SceneObjectKind.Light }, "sample spot is a light object");
        Check(read.Scene.Objects[5].Light?.Kind == SceneLightKind.Spot, "sample spot is a spot light");

        Vector3Data identityDir = LightOrientation.DirectionFromRotation(Vector3Data.Zero);
        Check(
            MathF.Abs(identityDir.X) <= 1e-4f
            && MathF.Abs(identityDir.Y + 1f) <= 1e-4f
            && MathF.Abs(identityDir.Z) <= 1e-4f,
            "identity rotation aims a light down");
        Vector3Data sunDir = new(-0.35f, -1f, -0.2f);
        Vector3Data roundTrip = LightOrientation.DirectionFromRotation(LightOrientation.RotationFromDirection(sunDir));
        float sunLen = MathF.Sqrt((sunDir.X * sunDir.X) + (sunDir.Y * sunDir.Y) + (sunDir.Z * sunDir.Z));
        Check(
            MathF.Abs((sunDir.X / sunLen) - roundTrip.X) <= 1e-4f
            && MathF.Abs((sunDir.Y / sunLen) - roundTrip.Y) <= 1e-4f
            && MathF.Abs((sunDir.Z / sunLen) - roundTrip.Z) <= 1e-4f,
            "light direction round-trips through rotation");

        string unchanged = WorldCodeWriter.Apply(original, read.Scene, read.Layout, sampleWorldPath);
        Check(unchanged == original, "no-op rewrite is byte-identical");

        string legacyLights = """
            using System.Numerics;
            namespace T;
            public static class LegacyLightsWorld
            {
                public static WorldSettings Settings { get; } = new()
                {
                    GroundY = 0f,
                    Lights =
                    [
                        new WorldLight
                        {
                            Id = "old_sun",
                            Kind = WorldLightKind.Directional,
                            Direction = new Vector3(-0.35f, -1f, -0.2f),
                        },
                    ],
                };
                public static WorldObject[] Objects { get; } =
                [
                    new WorldObject
                    {
                        Id = "main",
                        Kind = WorldObjectKind.Camera,
                        Position = new Vector3(0f, 5f, 10f),
                        Main = true,
                    },
                ];
            }
            """;
        WorldReadResult legacyRead = WorldCodeReader.Read(legacyLights, "legacy-lights.cs");
        Check(legacyRead.Scene.Settings.Lights is null, "legacy Settings.Lights is promoted off Settings");
        Check(
            legacyRead.Scene.Objects is [_, { Id: "old_sun", Kind: SceneObjectKind.Light }],
            "legacy Settings.Lights becomes a light object");
        Check(legacyRead.Scene.Objects[1].Light?.Kind == SceneLightKind.Directional, "promoted sun stays directional");
        string migrated = WorldCodeWriter.Apply(legacyLights, legacyRead.Scene, legacyRead.Layout, "legacy-lights.cs");
        Check(!migrated.Contains("Lights =", StringComparison.Ordinal), "save drops Settings.Lights after promote");
        Check(migrated.Contains("Id = \"old_sun\"", StringComparison.Ordinal), "save writes the promoted light object");

        string oldLookAt = """
            using System.Numerics;
            namespace T;
            public static class OldLookAtWorld
            {
                public static WorldSettings Settings { get; } = new() { GroundY = 0f };
                public static WorldObject[] Objects { get; } =
                [
                    new WorldObject
                    {
                        Id = "main",
                        Kind = WorldObjectKind.Camera,
                        Position = new Vector3(0f, 5f, 10f),
                        Target = new Vector3(0f, 1f, 0f),
                        Main = true,
                    },
                ];
            }
            """;
        WorldReadResult oldCam = WorldCodeReader.Read(oldLookAt, "old-lookat.cs");
        Vector3Data migratedRot = SceneCameras.LookRotation(new Vector3Data(0f, 5f, 10f), new Vector3Data(0f, 1f, 0f));
        Check(
            MathF.Abs(oldCam.Scene.Objects[0].Transform.Rotation.X - migratedRot.X) <= 1e-4f
            && MathF.Abs(oldCam.Scene.Objects[0].Transform.Rotation.Y - migratedRot.Y) <= 1e-4f,
            "omitted Rotation migrates from Target");
        string savedCam = WorldCodeWriter.Apply(oldLookAt, oldCam.Scene, oldCam.Layout, "old-lookat.cs");
        Check(!savedCam.Contains("Target =", StringComparison.Ordinal), "save drops camera Target");
        Check(savedCam.Contains("Rotation =", StringComparison.Ordinal), "save writes camera Rotation");

        read.Scene.Settings.Camera = new CameraSettings
        {
            Position = new Vector3Data(0f, 5f, 10f),
            Target = Vector3Data.Zero,
            FovDegrees = 50f
        };
        string withCamera = WorldCodeWriter.Apply(original, read.Scene, read.Layout, sampleWorldPath);
        WorldReadResult cameraRead = WorldCodeReader.Read(withCamera, sampleWorldPath);
        Check(cameraRead.Scene.Settings.Camera?.FovDegrees == 50f, "camera preset round-trips in world file");
        read.Scene.Settings.Camera = null;

        SceneObject crate = read.Scene.Objects[1];
        crate.Transform.Position = new Vector3Data(10f, 0f, 10f);
        string moved = WorldCodeWriter.Apply(original, read.Scene, read.Layout, sampleWorldPath);
        Check(moved != original, "moving an object changes the file");
        Check(moved.Contains("new Vector3(10f, 0f, 10f)", StringComparison.Ordinal), "new position written");
        Check(moved.Contains("poster_01", StringComparison.Ordinal), "other object still present");
        Check(
            moved.Contains("// The crate the player spawns behind.", StringComparison.Ordinal),
            "inline comment preserved");

        string[] before = original.ReplaceLineEndings("\n").Split('\n');
        string[] after = moved.ReplaceLineEndings("\n").Split('\n');
        int changedLines = before.Length == after.Length
            ? before.Where((line, i) => line != after[i]).Count()
            : -1;
        Check(changedLines == 1, $"exactly one line differs (changed: {changedLines})");

        WorldReadResult movedRead = WorldCodeReader.Read(moved, sampleWorldPath);
        Check(
            SceneEquivalence.AreEquivalent(read.Scene, movedRead.Scene, out string mismatch),
            string.IsNullOrEmpty(mismatch) ? "moved scene round-trips" : mismatch);

        crate.Transform.Position = new Vector3Data(2f, 0f, -3f);

        SceneObject poster = read.Scene.Objects[2];
        poster.Render.Filter = SpriteFilter.Linear;
        string withFilter = WorldCodeWriter.Apply(original, read.Scene, read.Layout, sampleWorldPath);
        Check(
            withFilter.Contains("WorldTextureFilter.Linear", StringComparison.Ordinal),
            "linear filter written");
        Check(
            !original.Contains("Filter =", StringComparison.Ordinal),
            "default point filter is omitted from the sample");
        WorldReadResult filterRead = WorldCodeReader.Read(withFilter, sampleWorldPath);
        Check(
            filterRead.Scene.Objects[2].Render.Filter == SpriteFilter.Linear,
            "linear filter round-trips in world file");
        poster.Render.Filter = SpriteFilter.Point;

        crate.Render.Effect = "effects/tint";
        crate.Render.Maps = [new EffectMapBinding { Parameter = "MaskTexture", Asset = "decals/poster" }];
        crate.Render.Params = [new EffectParamBinding { Name = "TintColor", Value = [1.15f, 0.95f, 0.75f] }];
        string withEffect = WorldCodeWriter.Apply(original, read.Scene, read.Layout, sampleWorldPath);
        Check(withEffect.Contains("Effect = \"effects/tint\"", StringComparison.Ordinal), "effect path written");
        WorldReadResult effectRead = WorldCodeReader.Read(withEffect, sampleWorldPath);
        Check(effectRead.Scene.Objects[1].Render.Effect == "effects/tint", "effect path round-trips");
        Check(
            effectRead.Scene.Objects[1].Render.Maps is [{ Parameter: "MaskTexture", Asset: "decals/poster" }],
            "effect map round-trips");
        Check(
            effectRead.Scene.Objects[1].Render.Params is [{ Name: "TintColor", Value: [1.15f, 0.95f, 0.75f] }],
            "effect params round-trip");
        crate.Render.Effect = null;
        crate.Render.Maps = null;
        crate.Render.Params = null;

        SceneObject lamp = read.Scene.Objects[4];
        float lampInner = lamp.Light!.InnerConeDegrees;
        float lampOuter = lamp.Light.OuterConeDegrees;
        lamp.Light.InnerConeDegrees = 11f;
        lamp.Light.OuterConeDegrees = 44f;
        string pointCones = WorldCodeWriter.Apply(original, read.Scene, read.Layout, sampleWorldPath);
        WorldReadResult pointConesRead = WorldCodeReader.Read(pointCones, sampleWorldPath);
        Check(
            SceneEquivalence.AreEquivalent(read.Scene, pointConesRead.Scene, out string pointConesMismatch),
            string.IsNullOrEmpty(pointConesMismatch)
                ? "point light save ignores unused spot cones"
                : pointConesMismatch);
        lamp.Light.InnerConeDegrees = lampInner;
        lamp.Light.OuterConeDegrees = lampOuter;

        SceneObject sun = read.Scene.Objects[3];
        float sunRange = sun.Light!.Range;
        sun.Light.Range = 30f;
        string directionalRange = WorldCodeWriter.Apply(original, read.Scene, read.Layout, sampleWorldPath);
        WorldReadResult directionalRangeRead = WorldCodeReader.Read(directionalRange, sampleWorldPath);
        Check(
            SceneEquivalence.AreEquivalent(read.Scene, directionalRangeRead.Scene, out string directionalRangeMismatch),
            string.IsNullOrEmpty(directionalRangeMismatch)
                ? "directional save ignores unused range"
                : directionalRangeMismatch);
        sun.Light.Range = sunRange;

        LightShadowType sunShadow = sun.Light.ShadowType;
        sun.Light.ShadowType = LightShadowType.Hard;
        sun.Light.ShadowStrength = 0.6f;
        sun.Light.ShadowResolution = 2048;
        string shadowFields = WorldCodeWriter.Apply(original, read.Scene, read.Layout, sampleWorldPath);
        Check(shadowFields.Contains("ShadowType = WorldShadowType.Hard", StringComparison.Ordinal), "non-default shadow type written");
        WorldReadResult shadowRead = WorldCodeReader.Read(shadowFields, sampleWorldPath);
        Check(
            shadowRead.Scene.Objects[3].Light is { ShadowType: LightShadowType.Hard, ShadowStrength: 0.6f, ShadowResolution: 2048 },
            "per-light shadow fields round-trip");
        sun.Light.ShadowType = sunShadow;
        sun.Light.ShadowStrength = 1f;
        sun.Light.ShadowResolution = LightData.DefaultShadowResolution;

        crate.Parent = "main";
        string withParent = WorldCodeWriter.Apply(original, read.Scene, read.Layout, sampleWorldPath);
        Check(withParent.Contains("Parent = \"main\"", StringComparison.Ordinal), "parent id written");
        WorldReadResult parentRead = WorldCodeReader.Read(withParent, sampleWorldPath);
        Check(parentRead.Scene.Objects[1].Parent == "main", "parent id round-trips");
        crate.Parent = null;

        string previousId = crate.Id;
        crate.Id = "crate_renamed";
        string withRename = WorldCodeWriter.Apply(original, read.Scene, read.Layout, sampleWorldPath);
        Check(withRename.Contains("Id = \"crate_renamed\"", StringComparison.Ordinal), "renamed id written");
        Check(!withRename.Contains("Id = \"crate_01\"", StringComparison.Ordinal), "old id is not left behind");
        WorldReadResult renamedRead = WorldCodeReader.Read(withRename, sampleWorldPath);
        Check(renamedRead.Scene.Objects[1].Id == "crate_renamed", "rename keeps object order");
        Check(
            SceneEquivalence.AreEquivalent(read.Scene, renamedRead.Scene, out string renameMismatch),
            string.IsNullOrEmpty(renameMismatch) ? "renamed scene round-trips" : renameMismatch);
        crate.Id = previousId;

        string procedural = """
            using System.Numerics;
            namespace T;
            public static class TWorld
            {
                public static WorldSettings Settings { get; } = new() { GroundY = 0f };
                public static WorldObject[] Objects { get; } =
                [
                    new WorldObject
                    {
                        Id = "bad",
                        Kind = WorldObjectKind.Mesh,
                        Position = new Vector3(MathF.Sin(1f), 0f, 0f),
                    },
                ];
            }
            """;

        bool refused = false;
        try
        {
            WorldCodeReader.Read(procedural, "bad.cs");
        }
        catch (WorldCodeFormatException exception)
        {
            refused = exception.Message.Contains("Position", StringComparison.Ordinal);
            Check(exception.Line > 0, $"refusal names a line (line {exception.Line})");
        }

        Check(refused, "computed Position is refused");

        string tempDir = Path.Combine(Path.GetTempPath(), "smashing-e4-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            string newPath = Path.Combine(tempDir, "FreshWorld.cs");
            WorldReadResult created = WorldPersistence.CreateNew(newPath, "Temp.World");
            Check(File.Exists(newPath), "new world file written");
            Check(File.Exists(WorldScaffolder.TypesPath(newPath)), "types file scaffolded");
            Check(created.Scene.Objects is [{ Id: "main", Kind: SceneObjectKind.Camera }], "new world has Main Camera");
            Check(
                MathF.Abs(created.Scene.Objects[0].Transform.Rotation.X - expectedLook.X) <= 1e-4f,
                "new world Main Camera pitches toward the origin");
            string typesBefore = File.ReadAllText(WorldScaffolder.TypesPath(newPath));
            WorldPersistence.CreateNew(Path.Combine(tempDir, "OtherWorld.cs"), "Temp.World");
            Check(
                File.ReadAllText(WorldScaffolder.TypesPath(newPath)) == typesBefore,
                "re-scaffold does not overwrite types");

            string projectDir = Path.Combine(tempDir, "Fresh.World");
            WorldOpenResult project = WorldPersistence.CreateProject(projectDir, "Fresh.World");
            Check(File.Exists(project.Project!.ProjectPath), "new project writes a csproj");
            Check(
                File.ReadAllText(project.Project.ProjectPath).Contains("Microsoft.NET.Sdk", StringComparison.Ordinal),
                "csproj is SDK-style");
            Check(project.Project.WorldFiles.Count == 1, "new project has one world file");
            Check(
                Path.GetFileName(project.FilePath) == WorldScaffolder.DefaultWorldFileName,
                "first world file is World.cs");
            Check(
                File.ReadAllText(project.Project.ProjectPath)
                    .Contains("EnableDefaultCompileItems", StringComparison.Ordinal),
                "csproj disables default compile items");
            Check(
                File.ReadAllText(project.Project.ProjectPath)
                    .Contains($"<Category>{WorldProjectFile.SceneCategory}</Category>", StringComparison.Ordinal),
                "first world is a Scene compile item");
            Check(
                File.Exists(Path.Combine(projectDir, WorldRuntimeScaffolder.FolderName, "Fresh.World.Runtime.csproj")),
                "new project writes a Runtime csproj");
            Check(
                File.Exists(Path.Combine(projectDir, WorldRuntimeScaffolder.FolderName, "WorldCamera.cs")),
                "new project writes WorldCamera.cs");
            Check(
                File.Exists(Path.Combine(projectDir, WorldRuntimeScaffolder.FolderName, "WorldShadows.cs")),
                "new project writes WorldShadows.cs");
            Check(
                File.Exists(Path.Combine(projectDir, WorldRuntimeScaffolder.FolderName, "WorldShadowAtlas.cs")),
                "new project writes WorldShadowAtlas.cs");
            Check(
                File.ReadAllText(Path.Combine(projectDir, WorldRuntimeScaffolder.FolderName, "WorldShadows.cs"))
                    .Contains("TryPointFaceViewProjection", StringComparison.Ordinal),
                "runtime helpers include WorldShadows.TryPointFaceViewProjection");
            Check(
                File.ReadAllText(Path.Combine(projectDir, WorldRuntimeScaffolder.FolderName, "WorldShadows.cs"))
                    .Contains("BeginAtlas", StringComparison.Ordinal),
                "runtime helpers pack casters into one shared atlas");
            Check(
                File.ReadAllText(Path.Combine(projectDir, WorldRuntimeScaffolder.FolderName, "WorldShadows.cs"))
                    .Contains("ShadowLightParams", StringComparison.Ordinal),
                "runtime binds per-light shadow params");
            Check(
                File.ReadAllText(Path.Combine(projectDir, WorldRuntimeScaffolder.FolderName, "WorldLighting.cs"))
                    .Contains("ShadowParamTextureWidth", StringComparison.Ordinal),
                "runtime helpers include the shadow-param buffer width");
            Check(
                File.ReadAllText(Path.Combine(projectDir, WorldRuntimeScaffolder.FolderName, "WorldLighting.cs"))
                    .Contains("MaxVisibleLights = 256", StringComparison.Ordinal),
                "runtime helpers include WorldLighting.MaxVisibleLights");
            Check(
                File.ReadAllText(Path.Combine(projectDir, WorldRuntimeScaffolder.FolderName, "WorldLighting.cs"))
                    .Contains("MaxAtlasLights = 8", StringComparison.Ordinal),
                "runtime helpers pack extra casters into the shared atlas");
            Check(
                File.ReadAllText(Path.Combine(projectDir, WorldRuntimeScaffolder.FolderName, "WorldLighting.cs"))
                    .Contains("objectRadius", StringComparison.Ordinal),
                "runtime additional lights use mesh radius, not origin-only range");
            Check(
                File.ReadAllText(Path.Combine(projectDir, WorldRuntimeScaffolder.FolderName, "WorldCamera.cs"))
                    .Contains("TrySwitch", StringComparison.Ordinal),
                "runtime helpers include WorldCamera.TrySwitch");
            Check(
                File.ReadAllText(Path.Combine(projectDir, WorldRuntimeScaffolder.FolderName, "WorldMath.cs"))
                    .Contains("ViewMatrix", StringComparison.Ordinal),
                "runtime helpers include ViewMatrix");
            Check(
                File.ReadAllText(Path.Combine(projectDir, WorldRuntimeScaffolder.FolderName, "WorldMath.cs"))
                    .Contains("namespace Fresh.World.Runtime", StringComparison.Ordinal),
                "runtime helpers use the world namespace");
            Check(
                !File.ReadAllText(project.Project.ProjectPath).Contains("WorldMath.cs", StringComparison.Ordinal),
                "runtime sources are not world compiles");
            string projectTypes = File.ReadAllText(Path.Combine(projectDir, WorldScaffolder.TypesFileName));
            Check(
                projectTypes.Contains("enum WorldShadowType", StringComparison.Ordinal)
                && projectTypes.Contains("ShadowResolution", StringComparison.Ordinal),
                "new WorldTypes include per-light shadow fields");

            bool refusedExisting = false;
            try
            {
                WorldPersistence.CreateProject(projectDir, "Fresh.World");
            }
            catch (WorldCodeFormatException exception)
            {
                refusedExisting = exception.Message.Contains("already exists", StringComparison.Ordinal);
            }

            Check(refusedExisting, "re-scaffold refuses to overwrite a csproj");

            WorldOpenResult draft = WorldPersistence.DraftWorldFile(projectDir, "Cave", "Fresh.World");
            Check(
                !File.Exists(Path.Combine(projectDir, "Cave.cs")),
                "drafting a world does not write a file");
            Check(
                !File.ReadAllText(project.Project.ProjectPath).Contains("Cave.cs", StringComparison.Ordinal),
                "drafting a world does not register it in the csproj");
            Check(draft.Read.Scene.Objects is [{ Id: "main", Kind: SceneObjectKind.Camera }], "draft world has Main Camera");

            WorldOpenResult added = WorldPersistence.AddWorldFile(projectDir, "Arena", "Fresh.World");
            Check(added.Project!.WorldFiles.Count == 2, "adding a world file lists both");
            Check(
                added.Project.WorldFiles.Any(file => Path.GetFileName(file) == "Arena.cs"),
                "added world is Arena.cs");
            Check(
                File.ReadAllText(project.Project.ProjectPath).Contains("Arena.cs", StringComparison.Ordinal),
                "adding a world registers it in the csproj");
            Check(
                File.ReadAllText(Path.Combine(projectDir, WorldScaffolder.TypesFileName)) == projectTypes,
                "adding a world does not overwrite types");

            string arenaPath = Path.Combine(projectDir, "Arena.cs");
            string pitPath = Path.Combine(projectDir, "Pit.cs");
            string arenaText = File.ReadAllText(arenaPath);
            string pitText = WorldCodeWriter.RenameClass(arenaText, "Arena", "Pit", arenaPath);
            Check(pitText.Contains("class Pit", StringComparison.Ordinal) && !pitText.Contains("class Arena", StringComparison.Ordinal), "rename class in world file");
            File.WriteAllText(pitPath, pitText);
            File.Delete(arenaPath);
            WorldProjectFile.RenameSceneCompile(project.Project.ProjectPath, "Arena.cs", "Pit.cs");
            IReadOnlyList<string> renamedList = WorldProject.ListWorldFiles(projectDir);
            Check(renamedList.Any(file => Path.GetFileName(file) == "Pit.cs"), "renamed Scene compile is listed");
            Check(
                WorldScaffolder.TryValidateWorldName("Cave", out string caveId, out _) && caveId == "Cave",
                "valid world name");
            Check(
                !WorldScaffolder.TryValidateWorldName("a/b", out _, out string slashError) && slashError.Contains("identifier", StringComparison.Ordinal),
                $"refuse world name a/b ({slashError})");

            string decoyPath = Path.Combine(projectDir, "Scaffolder.cs");
            File.WriteAllText(
                decoyPath,
                "namespace Fresh.World;\npublic static class Scaffolder {\n  public static WorldObject[] Objects { get; } = [];\n}\n");
            IReadOnlyList<string> listed = WorldProject.ListWorldFiles(projectDir);
            Check(listed.Count == 2, $"decoy template is not listed (got {listed.Count})");
            Check(
                listed.All(file => Path.GetFileName(file) != "Scaffolder.cs"),
                "files not listed as Scene compiles are not worlds");

            WorldProjectFile.RemoveSceneCompile(project.Project.ProjectPath, "Pit.cs");
            Check(WorldProject.ListWorldFiles(projectDir).Count == 1, "removed Scene compile is not listed");

            string emptyDir = Path.Combine(tempDir, "Empty.World");
            Directory.CreateDirectory(emptyDir);
            string emptyCsproj = Path.Combine(emptyDir, "Empty.World.csproj");
            File.WriteAllText(emptyCsproj, WorldScaffolder.ProjectFile("Empty.World", "Empty.World"));
            bool refusedEmpty = false;
            try
            {
                WorldProject.Load(emptyCsproj);
            }
            catch (WorldCodeFormatException exception)
            {
                refusedEmpty = exception.Message.Contains("No world files", StringComparison.Ordinal);
            }

            Check(refusedEmpty, "project with no Scene compiles is refused");

            string hostDir = Path.Combine(tempDir, "Host.World");
            WorldOpenResult host = WorldPersistence.CreateProject(hostDir, "Host.World");
            string nestedDir = Path.Combine(hostDir, "SampleWorld");
            WorldPersistence.CreateProject(nestedDir, "SampleWorld");
            IReadOnlyList<string> hostList = WorldProject.ListWorldFiles(hostDir);
            Check(hostList.Count == 1, $"nested project worlds are not listed (got {hostList.Count})");
            Check(
                Path.GetFileName(hostList[0]) == WorldScaffolder.DefaultWorldFileName,
                "host project still lists its own World.cs");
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

        string? sampleProject = WorldProject.FindCsprojNear(sampleWorldPath);
        Check(sampleProject is not null, "sample world sits next to a csproj");
        if (sampleProject is not null)
        {
            WorldProjectSession sample = WorldProject.Load(sampleProject);
            Check(sample.WorldFiles.Count == 2, $"sample project lists 2 worlds (got {sample.WorldFiles.Count})");
            Check(
                sample.WorldFiles.All(file => Path.GetFileName(file) != WorldScaffolder.TypesFileName),
                "types file is not listed as a world");
            Check(
                sample.WorldFiles.Any(file => Path.GetFileName(file) == "DemoWorld.cs"),
                "sample lists DemoWorld.cs");
            Check(
                sample.WorldFiles.Any(file => Path.GetFileName(file) == "EmptyWorld.cs"),
                "sample lists EmptyWorld.cs");
        }

        Console.WriteLine();
        if (failures == 0)
        {
            Console.WriteLine("PASS: world code round-trip and refusals.");
            return 0;
        }

        Console.WriteLine($"FAIL: {failures} check(s) failed.");
        return 1;
    }
}
