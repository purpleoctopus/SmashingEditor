using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using SmashingEditor.Core.Scenes;

namespace SmashingEditor.App;

public sealed class EditorGame : Game
{
    private static readonly Color Background = new(24, 24, 30);

    /// <summary>
    /// Orbit speed is per pixel of mouse travel, deliberately not scaled by frame time: a given
    /// drag must produce the same rotation regardless of frame rate.
    /// </summary>
    private const float OrbitRadiansPerPixel = 0.007f;

    private const int WheelUnitsPerNotch = 120;

    private readonly GraphicsDeviceManager _graphics;
    private readonly EditorCamera _camera = new();
    private readonly List<string> _statusLines = [];

    private SpriteBatch _spriteBatch = null!;
    private GridRenderer _grid = null!;
    private StatusOverlay _overlay = null!;

    // Replaced by an editable scene state object in E3; file tracking arrives with saving in E4.
    private readonly SceneData _scene = SceneData.CreateEmpty("untitled");
    private readonly string? _screenshotPath;

    private MouseState _previousMouse;
    private int _framesDrawn;

    /// <param name="screenshotPath">
    /// When set, the editor saves one rendered frame to this path and exits. Rendering bugs are
    /// otherwise invisible to automation, including the AOT publish smoke test.
    /// </param>
    public EditorGame(string? screenshotPath = null)
    {
        _screenshotPath = screenshotPath;

        RegisterContentTypeReaders();

        _graphics = new GraphicsDeviceManager(this)
        {
            PreferredBackBufferWidth = 1280,
            PreferredBackBufferHeight = 720
        };

        Content.RootDirectory = "Content";
        IsMouseVisible = true;
    }

    protected override void Initialize()
    {
        Window.Title = "SmashingEditor";
        Window.AllowUserResizing = true;

        base.Initialize();
    }

    protected override void LoadContent()
    {
        _spriteBatch = new SpriteBatch(GraphicsDevice);
        _grid = new GridRenderer(GraphicsDevice);
        _overlay = new StatusOverlay(GraphicsDevice, Content.Load<SpriteFont>("EditorFont"));
    }

    protected override void Update(GameTime gameTime)
    {
        MouseState mouse = Mouse.GetState();

        if (Keyboard.GetState().IsKeyDown(Keys.Escape))
        {
            Exit();
        }

        if (IsActive)
        {
            UpdateCamera(mouse);
        }

        _previousMouse = mouse;

        base.Update(gameTime);
    }

    protected override void Draw(GameTime gameTime)
    {
        DrawViewport();

        // The first frame can precede a fully sized window, so settle before capturing.
        if (_screenshotPath is not null && ++_framesDrawn >= 3)
        {
            SaveScreenshot(_screenshotPath);
            Exit();
        }

        base.Draw(gameTime);
    }

    protected override void UnloadContent()
    {
        _grid.Dispose();
        _overlay.Dispose();
        _spriteBatch.Dispose();
    }

    /// <summary>
    /// Registers content readers that Native AOT cannot resolve by reflection.
    /// </summary>
    /// <remarks>
    /// MGCB runs on .NET 8, so it stamps reader names into .xnb files as
    /// <c>System.Private.CoreLib, Version=8.0.0.0</c>. This app runs on .NET 10, where MonoGame's
    /// own pre-registered generic readers are keyed to <c>Version=10.0.0.0</c> and no longer match
    /// by string, falling back to <c>Type.GetType</c> — which AOT cannot satisfy. Registering the
    /// exact name from the content file bridges the gap. If content tooling changes, MonoGame's
    /// exception prints the required string verbatim.
    /// </remarks>
    private static void RegisterContentTypeReaders()
    {
        ContentTypeReaderManager.AddTypeCreator(
            "Microsoft.Xna.Framework.Content.ListReader`1[[System.Char, System.Private.CoreLib, Version=8.0.0.0, Culture=neutral, PublicKeyToken=7cec85d7bea7798e]]",
            () => new ListReader<char>());
    }

    private void DrawViewport()
    {
        GraphicsDevice.Clear(Background);

        Matrix view = _camera.View;
        Matrix projection = _camera.GetProjection(GraphicsDevice.Viewport.AspectRatio);

        _grid.Draw(GraphicsDevice, view, projection, _scene.Settings.GroundY);

        BuildStatusLines();
        _overlay.Draw(_spriteBatch, _statusLines);
    }

    private void SaveScreenshot(string path)
    {
        int width = GraphicsDevice.PresentationParameters.BackBufferWidth;
        int height = GraphicsDevice.PresentationParameters.BackBufferHeight;

        using RenderTarget2D target = new(GraphicsDevice, width, height, false, SurfaceFormat.Color, DepthFormat.Depth24);

        GraphicsDevice.SetRenderTarget(target);
        DrawViewport();
        GraphicsDevice.SetRenderTarget(null);

        using FileStream stream = File.Create(path);
        target.SaveAsPng(stream, width, height);

        Console.WriteLine($"screenshot written: {path} ({width}x{height})");
    }

    private void UpdateCamera(MouseState mouse)
    {
        float deltaX = mouse.X - _previousMouse.X;
        float deltaY = mouse.Y - _previousMouse.Y;

        // Requiring the button down in both frames avoids a jump on the frame the drag starts.
        if (mouse.RightButton == ButtonState.Pressed && _previousMouse.RightButton == ButtonState.Pressed)
        {
            _camera.Orbit(-deltaX * OrbitRadiansPerPixel, -deltaY * OrbitRadiansPerPixel);
        }

        if (mouse.MiddleButton == ButtonState.Pressed && _previousMouse.MiddleButton == ButtonState.Pressed)
        {
            _camera.Pan(-deltaX, deltaY, GraphicsDevice.Viewport.Height);
        }

        int wheelDelta = mouse.ScrollWheelValue - _previousMouse.ScrollWheelValue;

        if (wheelDelta != 0)
        {
            _camera.Zoom((float)wheelDelta / WheelUnitsPerNotch);
        }
    }

    private void BuildStatusLines()
    {
        _statusLines.Clear();
        _statusLines.Add("file      Unsaved");
        _statusLines.Add($"scene     {_scene.Name}   objects {_scene.Objects.Count}   groundY {_scene.Settings.GroundY:0.##}");
        _statusLines.Add($"camera    dist {_camera.Distance:0.0}   yaw {MathHelper.ToDegrees(_camera.Yaw):0}   pitch {MathHelper.ToDegrees(_camera.Pitch):0}");
        _statusLines.Add(string.Empty);
        _statusLines.Add("RMB drag  orbit      MMB drag  pan      wheel  zoom");
        _statusLines.Add("Esc       quit");
    }
}
