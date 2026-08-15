using SmashingEditor.App;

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
