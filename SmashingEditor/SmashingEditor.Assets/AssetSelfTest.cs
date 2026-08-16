namespace SmashingEditor.Assets;

public static class AssetSelfTest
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

        Console.WriteLine("asset preview self-test");
        string tempDir = Path.Combine(Path.GetTempPath(), "smashing-assets-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            TestProfile(tempDir, Check);
            TestScaffold(tempDir, Check);
            TestAttachMgcb(tempDir, Check);
            TestResolver(tempDir, Check);
            TestGltf(tempDir, Check);
            TestTraversal(tempDir, Check);
            TestImport(tempDir, Check);
            TestContentProject(tempDir, Check);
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
            Console.WriteLine("PASS: profile, scaffold, resolver, glTF cube, root escape, import staging, Content.mgcb.");
            return 0;
        }

        Console.WriteLine($"FAIL: {failures} asset check(s) failed.");
        return 1;
    }

    private static void TestProfile(string tempDir, Action<bool, string> check)
    {
        ProjectProfile? missing = ProjectProfileStore.LoadBeside(
            Path.Combine(tempDir, "none.cs"),
            null,
            out string missingMessage);
        check(missing is null && missingMessage.Contains("editor.profile.json", StringComparison.Ordinal), $"absent profile ({missingMessage})");

        string world = Path.Combine(tempDir, "World.cs");
        File.WriteAllText(world, "//");
        File.WriteAllText(Path.Combine(tempDir, ProjectProfile.FileName), "{ not json");
        ProjectProfile? corrupt = ProjectProfileStore.LoadBeside(world, null, out string corruptMessage);
        check(corrupt is null && corruptMessage.Contains("could not be read", StringComparison.Ordinal), $"corrupt profile ({corruptMessage})");

        File.WriteAllText(
            Path.Combine(tempDir, ProjectProfile.FileName),
            """{"assetRoot":"assets","pixelsPerUnit":50}""");
        ProjectProfile? loaded = ProjectProfileStore.LoadBeside(world, null, out string loadedMessage);
        check(
            loaded is not null
            && loaded.ResolvedPixelsPerUnit == 50f
            && loaded.ResolvedAssetRoot == Path.GetFullPath(Path.Combine(tempDir, "assets")),
            $"relative assetRoot ({loadedMessage})");
    }

    private static void TestScaffold(string tempDir, Action<bool, string> check)
    {
        string projectDir = Path.Combine(tempDir, "Fresh.World");
        string profilePath = ProjectProfileStore.WriteScaffold(projectDir);
        check(File.Exists(profilePath), "scaffold writes editor.profile.json");
        check(
            Directory.Exists(Path.Combine(projectDir, ProjectProfile.DefaultAssetRoot)),
            "scaffold creates assets/");
        ProjectProfile? written = ProjectProfileStore.LoadBeside(
            Path.Combine(projectDir, "World.cs"),
            Path.Combine(projectDir, "Fresh.World.csproj"),
            out string message);
        check(
            written is not null
            && written.AssetRoot == ProjectProfile.DefaultAssetRoot
            && written.ResolvedPixelsPerUnit == ProjectProfile.DefaultPixelsPerUnit,
            $"scaffold profile loads ({message})");

        string original = File.ReadAllText(profilePath);
        File.WriteAllText(profilePath, """{"assetRoot":"custom"}""");
        ProjectProfileStore.WriteScaffold(projectDir);
        check(
            File.ReadAllText(profilePath) == """{"assetRoot":"custom"}""",
            "scaffold does not overwrite an existing profile");
        File.WriteAllText(profilePath, original);
    }

    private static void TestAttachMgcb(string tempDir, Action<bool, string> check)
    {
        string projectDir = Path.Combine(tempDir, "Attach.World");
        ProjectProfileStore.WriteScaffold(projectDir);
        string world = Path.Combine(projectDir, "World.cs");
        File.WriteAllText(world, "//");
        string csproj = Path.Combine(projectDir, "Attach.World.csproj");
        File.WriteAllText(csproj, "<Project/>");
        string mgcbDir = Path.Combine(tempDir, "game", "Content");
        Directory.CreateDirectory(mgcbDir);
        string mgcb = Path.Combine(mgcbDir, "Content.mgcb");
        File.WriteAllText(mgcb, "/platform:DesktopGL\n/outputDir:bin\n");

        string attached = ProjectProfileStore.AttachContentProject(world, csproj, mgcb);
        ProjectProfile? profile = ProjectProfileStore.LoadBeside(world, csproj, out _);
        check(
            attached.StartsWith("attached ", StringComparison.Ordinal)
            && profile?.ContentProject == "../game/Content/Content.mgcb"
            && profile.ResolvedContentProject == Path.GetFullPath(mgcb),
            $"attach stores a profile-relative path ({attached}) [{profile?.ContentProject}]");
        check(
            !File.ReadAllText(Path.Combine(projectDir, ProjectProfile.FileName))
                .Contains("profileDirectory", StringComparison.Ordinal),
            "profile directory is not serialized");

        string png = Path.Combine(tempDir, "not.mgcb.png");
        File.WriteAllText(png, "x");
        check(
            ProjectProfileStore.AttachContentProject(world, csproj, png)
                .Contains(".mgcb", StringComparison.Ordinal),
            "non-mgcb is refused");

        string detached = ProjectProfileStore.DetachContentProject(world, csproj);
        ProjectProfile? cleared = ProjectProfileStore.LoadBeside(world, csproj, out _);
        check(
            detached.Contains("detached", StringComparison.Ordinal)
            && string.IsNullOrWhiteSpace(cleared?.ContentProject),
            $"detach clears contentProject ({detached})");
    }

    private static void TestResolver(string tempDir, Action<bool, string> check)
    {
        string assets = Path.Combine(tempDir, "assets");
        Directory.CreateDirectory(Path.Combine(assets, "decals"));
        string poster = Path.Combine(assets, "decals", "poster.png");
        PngSampleWriter.WriteRgba(poster, 200, 100, (x, y) =>
        {
            bool edge = x < 8 || x >= 192 || y < 8 || y >= 92;
            return edge ? ((byte)40, (byte)80, (byte)160, (byte)128) : ((byte)72, (byte)160, (byte)220, (byte)255);
        });

        ProjectProfile profile = new()
        {
            AssetRoot = "assets",
            ProfileDirectory = tempDir,
            PixelsPerUnit = 100
        };
        AssetResolver resolver = new(profile);
        AssetResolveResult hit = resolver.Resolve("decals/poster", AssetKind.Sprite);
        check(hit.Found && hit.Path == Path.GetFullPath(poster), $"sprite hit ({hit.Reason})");

        AssetResolveResult miss = resolver.Resolve("decals/nope", AssetKind.Sprite);
        check(!miss.Found && miss.Reason is not null && miss.Reason.Contains("missing", StringComparison.Ordinal), $"sprite miss ({miss.Reason})");

        AssetResolveResult cached = resolver.Resolve("decals/nope", AssetKind.Sprite);
        check(!cached.Found && cached.Reason == miss.Reason, "negative resolve is cached");

        AssetResolveResult empty = resolver.Resolve("  ", AssetKind.Sprite);
        check(!empty.Found && empty.Reason == "unassigned", "blank asset is unassigned");
    }

    private static void TestGltf(string tempDir, Action<bool, string> check)
    {
        string glbPath = Path.Combine(tempDir, "cube.glb");
        GltfSampleWriter.WriteCubeGlbFile(glbPath);
        CpuMesh glb = GltfModelLoader.Load(glbPath);
        check(glb.Vertices.Length == 24 && glb.Indices.Length == 36, $"GLB cube verts {glb.Vertices.Length} idx {glb.Indices.Length}");
        check(glb.LocalBounds.Min.Y >= -0.001f && glb.LocalBounds.Max.Y <= 1.001f, "GLB cube sits on y=0");

        string gltfDir = Path.Combine(tempDir, "gltf");
        GltfSampleWriter.WriteCubeGltf(gltfDir, "crate");
        CpuMesh gltf = GltfModelLoader.Load(Path.Combine(gltfDir, "crate.gltf"));
        check(gltf.Vertices.Length == 24 && gltf.Indices.Length == 36, "glTF+bin cube loads");

        try
        {
            GltfModelLoader.LoadBytes([1, 2, 3, 4]);
            check(false, "truncated GLB should throw");
        }
        catch (InvalidDataException)
        {
            check(true, "truncated GLB is refused");
        }
    }

    private static void TestTraversal(string tempDir, Action<bool, string> check)
    {
        ProjectProfile profile = new()
        {
            AssetRoot = "assets",
            ProfileDirectory = tempDir
        };
        Directory.CreateDirectory(Path.Combine(tempDir, "assets"));
        AssetResolver resolver = new(profile);
        AssetResolveResult escape = resolver.Resolve("../secret", AssetKind.Sprite);
        check(
            !escape.Found && escape.Reason is not null && escape.Reason.Contains("escapes", StringComparison.Ordinal),
            $"root escape refused ({escape.Reason})");
    }

    private static void TestImport(string tempDir, Action<bool, string> check)
    {
        string project = Path.Combine(tempDir, "import-proj");
        string assets = Path.Combine(project, "assets");
        Directory.CreateDirectory(Path.Combine(assets, "props"));
        ProjectProfile profile = new()
        {
            AssetRoot = "assets",
            ProfileDirectory = project,
            ModelExtensions = [".gltf", ".glb"],
            SpriteExtensions = [".png", ".jpg", ".jpeg"]
        };

        check(AssetClassifier.Classify("a.png", profile) == AssetKind.Sprite, "classify png as sprite");
        check(AssetClassifier.Classify("a.glb", profile) == AssetKind.Model, "classify glb as model");
        check(AssetClassifier.Classify("a.txt", profile) is null, "classify unknown is refused");

        string inRoot = Path.Combine(assets, "props", "crate.glb");
        GltfSampleWriter.WriteCubeGlbFile(inRoot);
        AssetStagePlan? reused = AssetStager.TryPlan(inRoot, destinationDirectory: null, profile, out string reuseError);
        check(
            reused is { AlreadyInRoot: true, AssetName: "props/crate", CopyFrom.Count: 0 },
            $"in-root is not copied ({reuseError}) {reused?.AssetName}");

        string outside = Path.Combine(tempDir, "outside");
        Directory.CreateDirectory(outside);
        GltfSampleWriter.WriteCubeGltf(outside, "crate");
        string destModels = Path.Combine(assets, "models");
        AssetStagePlan? copied = AssetStager.TryPlan(
            Path.Combine(outside, "crate.gltf"),
            destModels,
            profile,
            out string copyError);
        check(copied is { AlreadyInRoot: false, AssetName: "models/crate", CopyFrom.Count: 2 }, $"gltf copies companions ({copyError})");
        AssetStager.Execute(copied!);
        check(File.Exists(Path.Combine(destModels, "crate.gltf")), "copied gltf");
        check(File.Exists(Path.Combine(destModels, "crate.bin")), "copied bin companion");

        AssetStagePlan? collision = AssetStager.TryPlan(
            Path.Combine(outside, "crate.gltf"),
            destModels,
            profile,
            out string collisionError);
        check(collision is null && collisionError.Contains("already exists", StringComparison.Ordinal), $"collision refused ({collisionError})");

        string missingDir = Path.Combine(tempDir, "missing-ref");
        Directory.CreateDirectory(missingDir);
        File.WriteAllText(
            Path.Combine(missingDir, "broken.gltf"),
            """{"asset":{"version":"2.0"},"buffers":[{"byteLength":1,"uri":"nope.bin"},{"byteLength":1,"uri":"../secret.bin"}]}""");
        AssetStagePlan? missing = AssetStager.TryPlan(
            Path.Combine(missingDir, "broken.gltf"),
            Path.Combine(assets, "broken"),
            profile,
            out string missingError);
        check(
            missing is not null
            && missing.MissingCompanions.Count >= 2
            && missing.MissingCompanions.Any(item => item.Contains("nope.bin", StringComparison.Ordinal))
            && missing.MissingCompanions.Any(item => item.Contains("outside the source folder", StringComparison.Ordinal)),
            $"missing companions listed ({missingError}) [{string.Join("; ", missing?.MissingCompanions ?? [])}]");

        string poster = Path.Combine(tempDir, "poster.png");
        PngSampleWriter.WriteRgba(poster, 4, 4, (_, _) => (255, 0, 0, 255));
        AssetStagePlan? sprite = AssetStager.TryPlan(poster, Path.Combine(assets, "decals"), profile, out string spriteError);
        check(sprite is { AssetName: "decals/poster", Kind: AssetKind.Sprite }, $"sprite name ({spriteError}) {sprite?.AssetName}");
    }

    private static void TestContentProject(string tempDir, Action<bool, string> check)
    {
        string? editorMgcb = FindWalkingUp(Path.Combine("SmashingEditor.App", "Content", "Content.mgcb"))
                             ?? FindWalkingUp(Path.Combine("Content", "Content.mgcb"));
        if (editorMgcb is not null)
        {
            ContentProjectDocument? editor = ContentProjectFile.TryLoad(editorMgcb, out string editorError);
            check(
                editor is { Writable: true }
                && editor.BeginPaths.Contains("EditorFont.spritefont", StringComparer.OrdinalIgnoreCase),
                $"editor Content.mgcb lists EditorFont ({editorError})");
        }
        else
        {
            check(false, "editor Content.mgcb not found for parse check");
        }

        string mgcbDir = Path.Combine(tempDir, "content");
        Directory.CreateDirectory(mgcbDir);
        string mgcb = Path.Combine(mgcbDir, "Content.mgcb");
        string original = """

                          #----------------------------- Global Properties ----------------------------#

                          /outputDir:bin
                          /intermediateDir:obj
                          /platform:DesktopGL
                          /config:
                          /profile:Reach
                          /compress:False

                          #-------------------------------- References --------------------------------#


                          #---------------------------------- Content ---------------------------------#

                          """.ReplaceLineEndings("\n");
        File.WriteAllText(mgcb, original);
        byte[] before = File.ReadAllBytes(mgcb);
        ContentProjectDocument? doc = ContentProjectFile.TryLoad(mgcb, out string loadError);
        check(doc is { Writable: true, Entries.Count: 0 }, $"empty content section is writable ({loadError})");

        string asset = Path.Combine(tempDir, "import-proj", "assets", "models", "crate.gltf");
        Directory.CreateDirectory(Path.GetDirectoryName(asset)!);
        if (!File.Exists(asset))
        {
            GltfSampleWriter.WriteCubeGltf(Path.GetDirectoryName(asset)!, "crate");
        }

        string begin = ContentProjectFile.BeginPathFor(mgcb, asset);
        check(begin.Contains("assets/models/crate.gltf", StringComparison.Ordinal), $"begin path when roots differ ({begin})");

        string appended = ContentProjectFile.Append(
            doc!,
            begin,
            PipelineDefaults.ModelImporter,
            PipelineDefaults.ModelProcessor,
            ContentProjectFile.DefaultParameters(AssetKind.Model),
            static (path, bytes) => File.WriteAllBytes(path, bytes));
        check(appended.StartsWith("registered ", StringComparison.Ordinal), $"append ({appended})");
        byte[] after = File.ReadAllBytes(mgcb);
        string? verify = ContentProjectFile.VerifyAppend(before, after, begin, "\n");
        check(verify is null, $"remainder byte-identical ({verify})");

        ContentProjectDocument? again = ContentProjectFile.TryLoad(mgcb, out _);
        string duplicate = ContentProjectFile.Append(
            again!,
            begin,
            PipelineDefaults.ModelImporter,
            PipelineDefaults.ModelProcessor,
            ContentProjectFile.DefaultParameters(AssetKind.Model),
            static (path, bytes) => File.WriteAllBytes(path, bytes));
        check(duplicate.StartsWith("already registered", StringComparison.Ordinal), $"idempotent ({duplicate})");
        check(File.ReadAllBytes(mgcb).AsSpan().SequenceEqual(after), "duplicate append does not rewrite");

        check(ContentProjectFile.ModelScale(again, "models/crate") == 1f, "Scale=1 read back");

        ProjectProfile overrideProfile = new()
        {
            Pipeline =
            [
                new PipelineMapping
                {
                    Extension = ".png",
                    Importer = "CustomImporter",
                    Processor = "CustomProcessor"
                }
            ]
        };
        (string Importer, string Processor)? mapped = PipelineDefaults.Resolve(".png", overrideProfile);
        check(
            mapped is { Importer: "CustomImporter", Processor: "CustomProcessor" },
            "profile pipeline override");
        (string Importer, string Processor)? glbDefault = PipelineDefaults.Resolve(".glb", null);
        check(
            glbDefault is { Importer: PipelineDefaults.ModelImporter, Processor: PipelineDefaults.ModelProcessor },
            "glb default OpenAssetImporter/ModelProcessor");

        string weird = Path.Combine(tempDir, "notes.txt");
        File.WriteAllText(weird, "hello");
        ContentProjectDocument? refused = ContentProjectFile.TryLoad(weird, out _);
        check(refused is { Writable: false }, "unrecognised structure is not writable");

        string emptyBegin = Path.Combine(tempDir, "empty-begin.mgcb");
        File.WriteAllText(emptyBegin, "/platform:DesktopGL\n#begin \n");
        ContentProjectDocument? empty = ContentProjectFile.TryLoad(emptyBegin, out _);
        check(empty is { Writable: false }, "empty #begin is not writable");
    }

    private static string? FindWalkingUp(string relative)
    {
        string? dir = Path.GetFullPath(AppContext.BaseDirectory);
        for (int i = 0; i < 10 && dir is not null; i++)
        {
            string candidate = Path.Combine(dir, relative);
            if (File.Exists(candidate))
            {
                return candidate;
            }

            dir = Path.GetDirectoryName(dir);
        }

        dir = Path.GetFullPath(Directory.GetCurrentDirectory());
        for (int i = 0; i < 10 && dir is not null; i++)
        {
            string candidate = Path.Combine(dir, relative);
            if (File.Exists(candidate))
            {
                return candidate;
            }

            dir = Path.GetDirectoryName(dir);
        }

        return null;
    }
}
