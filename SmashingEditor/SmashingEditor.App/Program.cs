using SmashingEditor.App;
using SmashingEditor.Assets;
using SmashingEditor.WorldCode;

if (args is ["--write-samples"])
{
    string world = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "samples", "world"));
    if (!Directory.Exists(world))
    {
        world = Path.GetFullPath("samples/world");
    }

    string assets = Path.Combine(world, "assets");
    PngSampleWriter.WriteRgba(
        Path.Combine(assets, "decals", "poster.png"),
        200,
        100,
        (x, y) =>
        {
            bool edge = x < 8 || x >= 192 || y < 8 || y >= 92;
            return edge ? ((byte)40, (byte)80, (byte)160, (byte)128) : ((byte)72, (byte)160, (byte)220, (byte)255);
        });
    GltfSampleWriter.WriteCubeGlbFile(Path.Combine(assets, "props", "crate.glb"));
    GltfSampleWriter.WriteCubeGltf(Path.Combine(assets, "props"), "crate");
    StockLibrary.CopyInto(assets);
    Console.WriteLine("wrote sample assets under " + assets);
    return;
}

if (args is ["--world-selftest"] or ["--world-selftest", _])
{
    string sample = args.Length == 2
        ? args[1]
        : Path.Combine(AppContext.BaseDirectory, "samples", "world", "DemoWorld.cs");

    if (!File.Exists(sample))
    {
        sample = Path.GetFullPath(Path.Combine(Environment.CurrentDirectory, "..", "samples", "world", "DemoWorld.cs"));
    }

    int world = WorldCodeSelfTest.Run(sample);
    if (world != 0)
    {
        Environment.Exit(world);
    }

    int assets = SmashingEditor.Assets.AssetSelfTest.Run();
    if (assets != 0)
    {
        Environment.Exit(assets);
    }

    Environment.Exit(EditorSessionSelfTest.Run());
}

string? screenshotPath = null;
bool demoScene = false;

for (int i = 0; i < args.Length; i++)
{
    if (args[i] == "--screenshot" && i + 1 < args.Length)
    {
        screenshotPath = args[++i];
    }
    else if (args[i] == "--demo")
    {
        demoScene = true;
    }
}

using EditorGame game = new(screenshotPath, demoScene);

game.Run();
