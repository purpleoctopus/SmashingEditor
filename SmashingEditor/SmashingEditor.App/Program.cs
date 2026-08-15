using SmashingEditor.App;

string? screenshotPath = args is ["--screenshot", string path] ? path : null;

using EditorGame game = new(screenshotPath);

game.Run();
