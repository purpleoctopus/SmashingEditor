using SmashingEditor.App;
using SmashingEditor.WorldCode;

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
