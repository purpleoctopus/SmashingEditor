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
            TestObj(tempDir, Check);
            TestTraversal(tempDir, Check);
            TestBrowser(tempDir, Check);
            TestSourceReader(Check);
            TestCompiledEffect(tempDir, Check);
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
            Console.WriteLine("PASS: profile, scaffold, resolver, glTF cube, OBJ cube, root escape, import staging, Content.mgcb, asset browser.");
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

        File.WriteAllText(Path.Combine(tempDir, ProjectProfile.FileName), """{"pixelsPerUnit":50}""");
        ProjectProfile? omitted = ProjectProfileStore.LoadBeside(world, null, out string omittedMessage);
        check(
            omitted is not null
            && omitted.ResolvedAssetRoot == Path.GetFullPath(Path.Combine(tempDir, "assets")),
            $"omitted assetRoot defaults to assets/ ({omittedMessage})");
    }

    private static void TestScaffold(string tempDir, Action<bool, string> check)
    {
        string projectDir = Path.Combine(tempDir, "Fresh.World");
        string profilePath = ProjectProfileStore.WriteScaffold(projectDir);
        check(File.Exists(profilePath), "scaffold writes editor.profile.json");
        check(
            Directory.Exists(Path.Combine(projectDir, ProjectProfile.DefaultAssetRoot)),
            "scaffold creates assets/");
        string diffuse = Path.Combine(projectDir, ProjectProfile.DefaultAssetRoot, "effects", "diffuse.fx");
        check(File.Exists(diffuse) && File.ReadAllText(diffuse).Contains("TintColor", StringComparison.Ordinal), "scaffold copies Library/effects/diffuse.fx");
        string depth = Path.Combine(projectDir, ProjectProfile.DefaultAssetRoot, "effects", "shadow_depth.fx");
        check(File.Exists(depth) && File.ReadAllText(depth).Contains("ShadowDepth", StringComparison.Ordinal), "scaffold copies Library/effects/shadow_depth.fx");
        string edited = File.ReadAllText(diffuse) + "// author note";
        File.WriteAllText(diffuse, edited);
        ProjectProfileStore.WriteScaffold(projectDir);
        check(File.ReadAllText(diffuse) == edited, "scaffold does not overwrite an existing diffuse.fx");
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
        check(
            glb.LocalBounds.Min.Y >= -0.501f
            && glb.LocalBounds.Max.Y <= 0.501f
            && MathF.Abs(glb.LocalBounds.Min.Y + glb.LocalBounds.Max.Y) < 0.001f,
            "GLB cube is centered on the origin");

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

    private static void TestObj(string tempDir, Action<bool, string> check)
    {
        check(AssetClassifier.Classify("prop.obj", null) == AssetKind.Model, "default classifier accepts obj");

        string cubeDir = Path.Combine(tempDir, "obj-cube");
        ObjSampleWriter.WriteCube(cubeDir, "crate");
        CpuMesh cube = ObjModelLoader.Load(Path.Combine(cubeDir, "crate.obj"));
        check(cube.Vertices.Length == 24 && cube.Indices.Length == 36, $"OBJ cube verts {cube.Vertices.Length} idx {cube.Indices.Length}");
        check(
            cube.LocalBounds.Min.Y >= -0.501f
            && cube.LocalBounds.Max.Y <= 0.501f
            && MathF.Abs(cube.LocalBounds.Min.Y + cube.LocalBounds.Max.Y) < 0.001f,
            "OBJ cube is centered on the origin");
        check(cube.DiffuseImageBytes is { Length: > 0 }, "OBJ loads map_Kd png");

        string magicaDir = Path.Combine(tempDir, "obj-magica");
        ObjSampleWriter.WriteMagicaQuad(magicaDir);
        CpuMesh magica = ObjModelLoader.Load(Path.Combine(magicaDir, "voxel.obj"));
        check(magica.Vertices.Length == 4 && magica.Indices.Length == 6, $"MagicaVoxel quad triangulates ({magica.Vertices.Length} verts, {magica.Indices.Length} idx)");
        check(magica.DiffuseImageBytes is { Length: > 0 }, "MagicaVoxel vertex colours bake a palette");

        string relative = Path.Combine(tempDir, "obj-rel.obj");
        File.WriteAllText(
            relative,
            """
            v 0 0 0
            v 1 0 0
            v 0 1 0
            f -3 -2 -1
            """);
        CpuMesh rel = ObjModelLoader.Load(relative);
        check(rel.Vertices.Length == 3 && rel.Indices.Length == 3, "OBJ negative indices resolve");

        try
        {
            File.WriteAllText(Path.Combine(tempDir, "empty.obj"), "# no faces\nv 0 0 0\n");
            ObjModelLoader.Load(Path.Combine(tempDir, "empty.obj"));
            check(false, "empty OBJ should throw");
        }
        catch (InvalidDataException)
        {
            check(true, "empty OBJ is refused");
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

    private static void TestBrowser(string tempDir, Action<bool, string> check)
    {
        check(!AssetBrowser.TryList(null, out AssetBrowserNode? missingRoot, out string missingMessage) && missingRoot is null, $"null root stays empty ({missingMessage})");

        string missingDir = Path.Combine(tempDir, "no-assets-here");
        check(!AssetBrowser.TryList(missingDir, out _, out string absentMessage) && absentMessage.Contains("missing", StringComparison.OrdinalIgnoreCase), $"missing folder ({absentMessage})");

        string assets = Path.Combine(tempDir, "browser-assets");
        Directory.CreateDirectory(Path.Combine(assets, "decals"));
        Directory.CreateDirectory(Path.Combine(assets, "props"));
        File.WriteAllText(Path.Combine(assets, "decals", "poster.png"), "png");
        File.WriteAllText(Path.Combine(assets, "props", "crate.glb"), "glb");
        File.WriteAllText(Path.Combine(assets, ".hidden"), "nope");
        File.WriteAllText(Path.Combine(assets, "decals", ".skip"), "nope");
        Directory.CreateDirectory(Path.Combine(assets, "bin"));
        Directory.CreateDirectory(Path.Combine(assets, "obj"));
        File.WriteAllText(Path.Combine(assets, "Content.mgcb"), "#begin");
        File.WriteAllText(Path.Combine(assets, "props", "crate.bin"), "gltf-buffer");

        check(AssetBrowser.TryList(assets, out AssetBrowserNode? root, out string listError) && root is not null, $"list root ({listError})");
        IReadOnlyList<string> folders = root!.Children.Where(node => node.IsDirectory).Select(node => node.Name).ToArray();
        IReadOnlyList<string> files = root.Children.Where(node => !node.IsDirectory).Select(node => node.Name).ToArray();
        check(folders.Contains("decals") && folders.Contains("props"), $"lists folders ({string.Join(",", folders)})");
        check(files.Count == 0 && !folders.Contains(".hidden"), "skips dotfiles at root");
        check(!folders.Contains("bin") && !folders.Contains("obj") && !files.Contains("Content.mgcb"), "skips pipeline bin/obj/mgcb");
        AssetBrowserNode props = root.Children.First(node => node.Name == "props");
        check(props.Children.Any(node => node.Name == "crate.bin"), "keeps glTF .bin companions");
        AssetBrowserNode decals = root.Children.First(node => node.Name == "decals");
        check(decals.Children.Any(node => node.Name == "poster.png") && decals.Children.All(node => node.Name[0] != '.'), "lists files and skips nested dotfiles");

        check(AssetBrowser.TryCreateFolder(assets, null, "sprites", out string folderRel, out string folderError) && folderRel == "sprites" && Directory.Exists(Path.Combine(assets, "sprites")), $"create folder ({folderError})");
        check(AssetBrowser.TryCreateEmptyFile(assets, "sprites", "notes.txt", out string fileRel, out string fileError) && fileRel == "sprites/notes.txt" && new FileInfo(Path.Combine(assets, "sprites", "notes.txt")).Length == 0, $"create empty file ({fileError})");
        check(!AssetBrowser.TryCreateFolder(assets, null, "sprites", out _, out string existsError) && existsError.Contains("already exists", StringComparison.Ordinal), $"refuse overwrite ({existsError})");
        check(!AssetBrowser.TryCreateFolder(assets, null, "../secret", out _, out string escapeError) && escapeError.Contains("single path segment", StringComparison.Ordinal), $"refuse ../secret ({escapeError})");
        check(!AssetBrowser.TryCreateEmptyFile(assets, null, "a/b", out _, out string nestedError) && nestedError.Contains("single path segment", StringComparison.Ordinal), $"refuse a/b ({nestedError})");
        check(!AssetBrowser.TryCreateFolder(assets, "../outside", "nope", out _, out string parentError) && parentError.Contains("escapes", StringComparison.Ordinal), $"refuse parent escape ({parentError})");

        check(AssetBrowser.TryMove(assets, "decals/poster.png", "props", out string movedFile, out string moveFileError) && movedFile == "props/poster.png" && File.Exists(Path.Combine(assets, "props", "poster.png")) && !File.Exists(Path.Combine(assets, "decals", "poster.png")), $"move file ({moveFileError})");
        check(AssetBrowser.TryMove(assets, "sprites", null, out string movedFolder, out string moveFolderError) && movedFolder == "sprites" && Directory.Exists(Path.Combine(assets, "sprites")), $"move folder no-op ({moveFolderError})");
        check(AssetBrowser.TryMove(assets, "sprites", "props", out string nestedMove, out string nestedMoveError) && nestedMove == "props/sprites" && File.Exists(Path.Combine(assets, "props", "sprites", "notes.txt")), $"move folder ({nestedMoveError})");
        check(!AssetBrowser.TryMove(assets, "props", "props/sprites", out _, out string intoSelf) && intoSelf.Contains("into itself", StringComparison.Ordinal), $"refuse folder into itself ({intoSelf})");
        File.WriteAllText(Path.Combine(assets, "props", "sprites", "poster.png"), "taken");
        check(!AssetBrowser.TryMove(assets, "props/poster.png", "props/sprites", out _, out string collide) && collide.Contains("already exists", StringComparison.Ordinal), $"refuse move overwrite ({collide})");
        check(!AssetBrowser.TryMove(assets, "../secret", null, out _, out string moveEscape) && moveEscape.Contains("escapes", StringComparison.Ordinal), $"refuse move escape ({moveEscape})");

        check(AssetBrowser.TryRename(assets, "props/poster.png", "hero.png", out string renamed, out string renameError) && renamed == "props/hero.png" && File.Exists(Path.Combine(assets, "props", "hero.png")), $"rename file ({renameError})");
        check(!AssetBrowser.TryRename(assets, "props/hero.png", "crate.glb", out _, out string renameExists) && renameExists.Contains("already exists", StringComparison.Ordinal), $"refuse rename overwrite ({renameExists})");
        check(!AssetBrowser.TryRename(assets, "props/hero.png", "a/b", out _, out string renameSlash) && renameSlash.Contains("single path segment", StringComparison.Ordinal), $"refuse rename a/b ({renameSlash})");
        check(AssetBrowser.TryDelete(assets, "props/hero.png", out string deleteFileError) && !File.Exists(Path.Combine(assets, "props", "hero.png")), $"delete file ({deleteFileError})");
        check(AssetBrowser.TryDelete(assets, "props/sprites", out string deleteFolderError) && !Directory.Exists(Path.Combine(assets, "props", "sprites")), $"delete folder ({deleteFolderError})");
        check(!AssetBrowser.TryDelete(assets, string.Empty, out string deleteRoot) && deleteRoot.Contains("asset root", StringComparison.Ordinal), $"refuse delete root ({deleteRoot})");
        check(!AssetBrowser.TryDelete(assets, "../secret", out string deleteEscape) && deleteEscape.Contains("escapes", StringComparison.Ordinal), $"refuse delete escape ({deleteEscape})");

        check(AssetBrowser.ToAssetName("decals/poster.png", isDirectory: false) == "decals/poster", "file asset name drops extension");
        check(AssetBrowser.ToAssetName("decals", isDirectory: true) == "decals", "folder asset name keeps path");
        Directory.CreateDirectory(Path.Combine(assets, "effects"));
        File.WriteAllText(Path.Combine(assets, "effects", "tint.fx"), "fx");
        File.WriteAllText(Path.Combine(assets, "decals", "poster.png"), "png");
        IReadOnlyList<string> sprites = AssetBrowser.ListIds(assets, profile: null, AssetKind.Sprite);
        IReadOnlyList<string> models = AssetBrowser.ListIds(assets, profile: null, AssetKind.Model);
        IReadOnlyList<string> effects = AssetBrowser.ListIds(assets, profile: null, AssetKind.Effect);
        check(sprites.Contains("decals/poster") && !sprites.Contains("props/crate"), $"sprite picker ids ({string.Join(",", sprites)})");
        check(models.Contains("props/crate") && !models.Contains("props/crate.bin"), $"model picker skips glTF bin ({string.Join(",", models)})");
        check(effects.Contains("effects/tint") && !effects.Contains("decals/poster"), $"effect picker ids ({string.Join(",", effects)})");
        check(AssetBrowser.RewriteAsset("decals/poster", "decals/poster.png", "decals/hero.png", isDirectory: false) == "decals/hero", "rewrite file rename");
        check(AssetBrowser.RewriteAsset("decals/poster.png", "decals/poster.png", "decals/hero.png", isDirectory: false) == "decals/hero.png", "rewrite authored extension");
        check(AssetBrowser.RewriteAsset("decals/poster", "decals", "art", isDirectory: true) == "art/poster", "rewrite folder prefix");
        check(AssetBrowser.RewriteAsset("decalsfoo", "decals", "art", isDirectory: true) == "decalsfoo", "folder prefix does not match decalsfoo");
    }

    private static void TestSourceReader(Action<bool, string> check)
    {
        const string hlsl =
            """
            float4x4 World;
            float4x4 View;
            float4x4 Projection;
            float3 DiffuseColor = float3(1, 1, 1);
            float3 TintColor = float3(1.15, 0.95, 0.75);
            float TextureEnabled = 0;
            float MaskEnabled = 0;
            float3 AmbientColor = float3(0.28, 0.28, 0.28);
            float LightCount = 0;
            float3 LightColor0;
            texture Texture;
            texture MaskTexture;
            """;
        check(EffectSourceReader.TryDescribe(hlsl, out List<EffectParamInfo> parameters), "fx source lists uniforms");
        check(parameters.Exists(p => p.Name == "TintColor" && p.Kind == EffectParamKind.Vector3), "fx lists TintColor");
        check(parameters.Exists(p => p.Name == "MaskTexture" && p.Kind == EffectParamKind.Texture), "fx lists MaskTexture");
        check(parameters.Exists(p => p.Name == "MaskEnabled" && p.Kind == EffectParamKind.Float), "fx lists MaskEnabled");
        check(!parameters.Exists(p => p.Name == "World" || p.Name == "Texture"), "fx hides engine World/Texture");
        check(!parameters.Exists(p => p.Name is "AmbientColor" or "LightCount" or "LightColor0"), "fx hides engine light uniforms");
        float[] tint = parameters.First(p => p.Name == "TintColor").Defaults;
        check(tint.Length == 3 && tint[0] > 1.1f && tint[1] < 1f, "fx parses TintColor default");
        check(StockLibrary.FindRoot() is not null, "Library/ is next to the editor");
        bool read = StockLibrary.TryRead("effects/diffuse.fx", out string stock);
        List<EffectParamInfo> diffuse = [];
        check(read && EffectSourceReader.TryDescribe(stock, out diffuse), "Library/effects/diffuse.fx parses");
        check(diffuse.Exists(p => p.Name == "TintColor") && diffuse.Exists(p => p.Name == "EmissiveColor") && diffuse.Exists(p => p.Name == "SpecularPower"), "stock diffuse lists material params");
        check(!diffuse.Exists(p => p.Name.StartsWith("Light", StringComparison.Ordinal)), "stock diffuse hides light slots");
        check(!diffuse.Exists(p => p.Name.StartsWith("Shadow", StringComparison.Ordinal)), "stock diffuse hides shadow maps");
    }

    private static void TestCompiledEffect(string tempDir, Action<bool, string> check)
    {
        byte[] payload = "MGFX-payload-bytes"u8.ToArray();
        byte[] xnb = [.. "XNBd"u8.ToArray(), 0, 0, 0, 0, .. payload];
        check(CompiledEffectFile.TryExtractFromXnb(xnb, out byte[] extracted), "xnb contains MGFX");
        check(extracted.AsSpan().SequenceEqual(payload), "xnb extract keeps MGFX through EOF");
        check(!CompiledEffectFile.TryExtractFromXnb("XNBd-no-magic"u8.ToArray(), out _), "xnb without MGFX is refused");
        byte[] overflow = """
            uniform vec4 ps_uniforms_vec4[32];
            void main() { gl_FragColor = ps_c33; }
            """u8.ToArray();
        check(CompiledEffectFile.HasDesktopGlPixelPackOverflow(overflow), "full 32-slot pack with extra constants is refused");
        byte[] tintPack = """
            uniform vec4 ps_uniforms_vec4[4];
            void main() { gl_FragColor = ps_c4; }
            """u8.ToArray();
        check(!CompiledEffectFile.HasDesktopGlPixelPackOverflow(tintPack), "small pack overrun stays loadable");
        byte[] lightingPack = """
            uniform vec4 ps_uniforms_vec4[41];
            void main() { gl_FragColor = ps_c44; }
            """u8.ToArray();
        check(!CompiledEffectFile.HasDesktopGlPixelPackOverflow(lightingPack), "packs larger than 32 stay loadable");

        string fx = Path.Combine(tempDir, "effects", "tint.fx");
        string mgfxo = CompiledEffectFile.MgfxoPath(fx);
        Directory.CreateDirectory(Path.GetDirectoryName(fx)!);
        File.WriteAllText(fx, "float3 TintColor;");
        check(!CompiledEffectFile.IsCurrent(fx, mgfxo), "missing mgfxo is not current");
        File.WriteAllBytes(mgfxo, [1, 2, 3]);
        File.SetLastWriteTimeUtc(mgfxo, File.GetLastWriteTimeUtc(fx).AddMinutes(1));
        check(CompiledEffectFile.IsCurrent(fx, mgfxo), "newer mgfxo is current");
        File.SetLastWriteTimeUtc(fx, File.GetLastWriteTimeUtc(mgfxo).AddMinutes(1));
        check(!CompiledEffectFile.IsCurrent(fx, mgfxo), "edited fx is not current");
        check(CompiledEffectFile.NeedsCompile(fx), "edited fx needs compile");
        check(CompiledEffectFile.NeedsCompile(mgfxo), "stale mgfxo still needs compile when the sibling .fx is newer");
        check(
            CompiledEffectFile.TryGetFxSource(mgfxo, out string fromMgfxo)
            && string.Equals(fromMgfxo, fx, StringComparison.Ordinal),
            "mgfxo resolves to the sibling fx");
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
        check(AssetClassifier.Classify("a.obj", profile) is null, "obj refused when profile omits it");
        check(AssetClassifier.Classify("a.fx", profile) == AssetKind.Effect, "classify fx as effect");
        check(AssetClassifier.Classify("a.mgfxo", profile) == AssetKind.Effect, "classify mgfxo as effect");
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
        AssetStagePlan? toRoot = AssetStager.TryPlan(
            Path.Combine(outside, "crate.gltf"),
            destinationDirectory: null,
            profile,
            out string rootError);
        check(
            toRoot is { AlreadyInRoot: false, AssetName: "crate" },
            $"null dest copies to asset root ({rootError}) {toRoot?.AssetName}");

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

        string objOutside = Path.Combine(tempDir, "obj-outside");
        ObjSampleWriter.WriteCube(objOutside, "knight");
        ProjectProfile objProfile = new()
        {
            AssetRoot = "assets",
            ProfileDirectory = project,
            ModelExtensions = [.. ProjectProfile.DefaultModelExtensions]
        };
        string destObj = Path.Combine(assets, "voxels");
        AssetStagePlan? objCopied = AssetStager.TryPlan(
            Path.Combine(objOutside, "knight.obj"),
            destObj,
            objProfile,
            out string objError);
        check(objCopied is { AlreadyInRoot: false, AssetName: "voxels/knight", CopyFrom.Count: 3 }, $"obj copies mtl and png ({objError}) {objCopied?.CopyFrom.Count}");
        AssetStager.Execute(objCopied!);
        check(File.Exists(Path.Combine(destObj, "knight.obj")) && File.Exists(Path.Combine(destObj, "knight.mtl")) && File.Exists(Path.Combine(destObj, "knight.png")), "copied obj companions");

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
