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
            TestResolver(tempDir, Check);
            TestGltf(tempDir, Check);
            TestTraversal(tempDir, Check);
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
            Console.WriteLine("PASS: profile, scaffold, resolver, glTF cube, root escape.");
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
}
