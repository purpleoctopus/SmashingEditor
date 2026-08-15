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
    private const float CoarseNudge = 1f;
    private const float FineNudge = 0.1f;

    private readonly GraphicsDeviceManager _graphics;
    private readonly EditorCamera _camera = new();
    private readonly EditorSceneState _scene = EditorSceneState.CreateUntitled();
    private readonly CommandPrompt _command = new();
    private readonly List<string> _statusLines = [];

    private SpriteBatch _spriteBatch = null!;
    private GridRenderer _grid = null!;
    private PlaceholderRenderer _placeholders = null!;
    private TranslateGizmo _gizmo = null!;
    private StatusOverlay _overlay = null!;
    private WorldListOverlay _worldList = null!;

    private readonly string? _screenshotPath;
    private Vector3 _gizmoDragOrigin;

    private MouseState _previousMouse;
    private KeyboardState _previousKeyboard;
    private int _framesDrawn;

    /// <param name="screenshotPath">
    /// When set, the editor saves one rendered frame to this path and exits. Rendering bugs are
    /// otherwise invisible to automation, including the AOT publish smoke test.
    /// </param>
    /// <param name="demoScene">
    /// Places one mesh and one sprite so a screenshot can verify placeholder rendering without input.
    /// </param>
    public EditorGame(string? screenshotPath = null, bool demoScene = false)
    {
        _screenshotPath = screenshotPath;

        if (demoScene)
        {
            _scene.Place(SceneObjectKind.Mesh, new Vector3Data(0f, 0f, 0f));
            _scene.Place(SceneObjectKind.Sprite, new Vector3Data(2f, 0f, 0f));
        }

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
        Window.TextInput += OnTextInput;

        base.Initialize();
    }

    protected override void LoadContent()
    {
        _spriteBatch = new SpriteBatch(GraphicsDevice);
        _grid = new GridRenderer(GraphicsDevice);
        _placeholders = new PlaceholderRenderer(GraphicsDevice);
        _gizmo = new TranslateGizmo(GraphicsDevice);
        _overlay = new StatusOverlay(GraphicsDevice, Content.Load<SpriteFont>("EditorFont"));
        _worldList = new WorldListOverlay(GraphicsDevice, Content.Load<SpriteFont>("EditorFont"));
    }

    protected override void Update(GameTime gameTime)
    {
        KeyboardState keyboard = Keyboard.GetState();
        MouseState mouse = Mouse.GetState();

        if (_command.IsOpen)
        {
            UpdateCommand(keyboard);
            if (IsActive)
            {
                UpdateCamera(mouse);
            }
        }
        else
        {
            if (keyboard.IsKeyDown(Keys.Escape))
            {
                Exit();
            }

            if (IsActive)
            {
                UpdateCamera(mouse);
                UpdateEditing(keyboard, mouse);
            }
        }

        _previousMouse = mouse;
        _previousKeyboard = keyboard;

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
        Window.TextInput -= OnTextInput;
        _gizmo.Dispose();
        _placeholders.Dispose();
        _grid.Dispose();
        _worldList.Dispose();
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

        SyncCameraPreset();

        Matrix view = _camera.View;
        Matrix projection = _camera.GetProjection(GraphicsDevice.Viewport.AspectRatio);

        _grid.Draw(GraphicsDevice, view, projection, _scene.Settings.GroundY);
        _placeholders.Draw(
            GraphicsDevice,
            _scene.Objects,
            _scene.SelectedId,
            _camera.Position,
            view,
            projection);

        if (_scene.SelectedObject is SceneObject selected)
        {
            _gizmo.Draw(
                GraphicsDevice,
                ObjectTransform.ToXna(selected.Transform.Position),
                _camera.Position,
                view,
                projection);
        }

        BuildStatusLines();
        _overlay.Draw(_spriteBatch, _statusLines);
        if (_scene.Project is not null)
        {
            _worldList.Draw(
                _spriteBatch,
                GraphicsDevice.Viewport.Width,
                _scene.WorldFiles,
                _scene.FilePath,
                _scene.IsWorldDirty);
        }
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

    private void UpdateEditing(KeyboardState keyboard, MouseState mouse)
    {
        bool ctrl = keyboard.IsKeyDown(Keys.LeftControl) || keyboard.IsKeyDown(Keys.RightControl);
        bool shift = keyboard.IsKeyDown(Keys.LeftShift) || keyboard.IsKeyDown(Keys.RightShift);

        if (ctrl && Pressed(keyboard, Keys.O))
        {
            _command.OpenWith("open ");
            return;
        }

        if (ctrl && shift && Pressed(keyboard, Keys.S))
        {
            _command.Feedback = WorldFileCommands.SaveAll(_scene);
            return;
        }

        if (ctrl && Pressed(keyboard, Keys.S))
        {
            _command.Feedback = WorldFileCommands.Save(_scene);
            return;
        }

        if (ctrl && Pressed(keyboard, Keys.N))
        {
            _command.OpenWith("new ");
            return;
        }

        if (ctrl && Pressed(keyboard, Keys.E))
        {
            _command.OpenWith("export ");
            return;
        }

        if (Pressed(keyboard, Keys.Enter) || Pressed(keyboard, Keys.OemQuestion))
        {
            _command.Open();
            return;
        }

        if (Pressed(keyboard, Keys.OemOpenBrackets))
        {
            _command.Feedback = WorldFileCommands.SwitchRelative(_scene, -1);
            return;
        }

        if (Pressed(keyboard, Keys.OemCloseBrackets))
        {
            _command.Feedback = WorldFileCommands.SwitchRelative(_scene, 1);
            return;
        }

        if (Pressed(keyboard, Keys.V))
        {
            ToggleCameraMode();
            return;
        }

        if (Pressed(keyboard, Keys.G))
        {
            float offset = ctrl ? 0.1f : shift ? 0.01f : 0f;
            _command.Feedback = _scene.TrySnapSelectedY(offset)
                ? $"Y {(_scene.Settings.GroundY + offset).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)}"
                : "nothing selected";
            return;
        }

        bool overWorldList = _worldList.Contains(mouse.X, mouse.Y);

        if (!overWorldList && (Pressed(keyboard, Keys.D1) || Pressed(keyboard, Keys.NumPad1)))
        {
            TryPlace(SceneObjectKind.Mesh, mouse);
        }

        if (!overWorldList && (Pressed(keyboard, Keys.D2) || Pressed(keyboard, Keys.NumPad2)))
        {
            TryPlace(SceneObjectKind.Sprite, mouse);
        }

        if (Pressed(keyboard, Keys.Delete))
        {
            _gizmo.EndDrag();
            _scene.RemoveSelected();
        }

        if (Pressed(keyboard, Keys.Tab))
        {
            _gizmo.EndDrag();
            bool reverse = keyboard.IsKeyDown(Keys.LeftShift) || keyboard.IsKeyDown(Keys.RightShift);
            _scene.CycleSelection(reverse ? -1 : 1);
        }

        if (overWorldList && _gizmo.Dragging == GizmoAxis.None)
        {
            _gizmo.SetHover(GizmoAxis.None);
            if (mouse.LeftButton == ButtonState.Pressed
                && _previousMouse.LeftButton == ButtonState.Released
                && _worldList.TryHit(mouse.X, mouse.Y, out int index))
            {
                _command.Feedback = WorldFileCommands.SwitchToIndex(_scene, index);
            }

            return;
        }

        UpdateGizmo(mouse);

        if (_gizmo.Dragging == GizmoAxis.None)
        {
            UpdateNudge(keyboard);
            if (_gizmo.Hovered == GizmoAxis.None)
            {
                UpdateClickSelect(mouse);
            }
        }
    }

    private void UpdateCommand(KeyboardState keyboard)
    {
        if (Pressed(keyboard, Keys.Escape))
        {
            _command.Cancel();
            return;
        }

        if (Pressed(keyboard, Keys.Enter))
        {
            string? text = _command.Submit();
            if (text is not null)
            {
                _command.Feedback = EditorCommands.Execute(text, _scene, _camera);
            }

            return;
        }

        if (Pressed(keyboard, Keys.Back))
        {
            _command.Backspace();
        }
    }

    private void OnTextInput(object? sender, TextInputEventArgs e)
    {
        if (!_command.IsOpen)
        {
            return;
        }

        char c = e.Character;
        if (char.IsControl(c))
        {
            return;
        }

        // Opening with `/` can also deliver that character; keep the prompt empty until the user types.
        if (_command.Text.Length == 0 && c is '/' or '?')
        {
            return;
        }

        _command.Append(c);
    }

    private void TryPlace(SceneObjectKind kind, MouseState mouse)
    {
        Ray ray = _camera.ScreenPointToRay(new Point(mouse.X, mouse.Y), GraphicsDevice.Viewport);
        if (!GroundPicker.TryHit(ray, _scene.Settings.GroundY, out Vector3 hit))
        {
            _command.Feedback = "no ground under cursor";
            return;
        }

        _scene.Place(kind, ObjectTransform.FromXna(hit));
        _gizmo.EndDrag();
        _command.Feedback = null;
    }

    private void UpdateGizmo(MouseState mouse)
    {
        SceneObject? selected = _scene.SelectedObject;
        if (selected is null)
        {
            _gizmo.EndDrag();
            _gizmo.SetHover(GizmoAxis.None);
            return;
        }

        Vector3 origin = ObjectTransform.ToXna(selected.Transform.Position);
        Ray ray = _camera.ScreenPointToRay(new Point(mouse.X, mouse.Y), GraphicsDevice.Viewport);

        if (_gizmo.Dragging != GizmoAxis.None)
        {
            if (mouse.LeftButton == ButtonState.Released)
            {
                _gizmo.EndDrag();
                return;
            }

            if (_gizmo.TryContinueDrag(ray, _gizmoDragOrigin, out Vector3 position))
            {
                _scene.TrySetSelectedPosition(ObjectTransform.FromXna(position));
            }

            return;
        }

        _gizmo.SetHover(_gizmo.HitTest(ray, origin, _camera.Position));

        if (mouse.LeftButton != ButtonState.Pressed || _previousMouse.LeftButton != ButtonState.Released)
        {
            return;
        }

        if (_gizmo.TryBeginDrag(ray, origin, _camera.Position, out float axisParameter))
        {
            _gizmoDragOrigin = origin;
            _gizmo.CaptureDragParameter(axisParameter);
        }
    }

    private void UpdateNudge(KeyboardState keyboard)
    {
        bool shift = keyboard.IsKeyDown(Keys.LeftShift) || keyboard.IsKeyDown(Keys.RightShift);
        bool ctrl = keyboard.IsKeyDown(Keys.LeftControl) || keyboard.IsKeyDown(Keys.RightControl);
        float step = shift ? FineNudge : CoarseNudge;

        if (ctrl)
        {
            if (Pressed(keyboard, Keys.Up))
            {
                _scene.TryNudgeSelected(0f, step, 0f);
            }

            if (Pressed(keyboard, Keys.Down))
            {
                _scene.TryNudgeSelected(0f, -step, 0f);
            }

            return;
        }

        if (Pressed(keyboard, Keys.Left))
        {
            _scene.TryNudgeSelected(-step, 0f, 0f);
        }

        if (Pressed(keyboard, Keys.Right))
        {
            _scene.TryNudgeSelected(step, 0f, 0f);
        }

        if (Pressed(keyboard, Keys.Up))
        {
            _scene.TryNudgeSelected(0f, 0f, step);
        }

        if (Pressed(keyboard, Keys.Down))
        {
            _scene.TryNudgeSelected(0f, 0f, -step);
        }
    }

    private void UpdateClickSelect(MouseState mouse)
    {
        if (mouse.LeftButton != ButtonState.Pressed || _previousMouse.LeftButton != ButtonState.Released)
        {
            return;
        }

        if (!GraphicsDevice.Viewport.Bounds.Contains(mouse.X, mouse.Y))
        {
            return;
        }

        Ray ray = _camera.ScreenPointToRay(new Point(mouse.X, mouse.Y), GraphicsDevice.Viewport);
        if (ObjectPicker.TryPick(ray, _scene.Objects, _camera.Position, out string id))
        {
            _scene.Select(id);
        }
        else
        {
            _scene.Select(null);
        }
    }

    private bool Pressed(KeyboardState keyboard, Keys key) =>
        keyboard.IsKeyDown(key) && _previousKeyboard.IsKeyUp(key);

    private void BuildStatusLines()
    {
        _statusLines.Clear();

        string dirty = string.Empty;
        if (_scene.IsDirty)
        {
            dirty = "  dirty";
        }

        int others = _scene.DirtyWorldCount - (_scene.IsDirty ? 1 : 0);
        if (others > 0)
        {
            dirty += $"  {others} unsaved";
        }

        _statusLines.Add($"file      {FileLabel()}{dirty}");
        _statusLines.Add($"scene     {_scene.Name}   objects {_scene.Objects.Count}   groundY {_scene.Settings.GroundY:0.##}");
        _statusLines.Add(CameraLine());
        _statusLines.Add(SelectionLine());
        _statusLines.Add(string.Empty);
        _statusLines.Add("1         mesh       2         sprite       LMB  select/clear Tab  cycle");
        _statusLines.Add("LMB drag  gizmo XYZ  arrows    nudge XZ     Ctrl+Up/Dn Y      Shift  0.1");
        _statusLines.Add("G         Y=ground   Shift+G +0.01          Ctrl+G +0.1");
        _statusLines.Add("V         camera free/preset   camerapreset / layer n / billboard / ground y");
        _statusLines.Add("Enter /   command    pos / open / save / saveall / new / world / export");
        _statusLines.Add("Ctrl+O    open       Ctrl+S save    Ctrl+Shift+S saveall    Ctrl+N new    Ctrl+E export");
        _statusLines.Add("[ ]       prev/next world");
        _statusLines.Add("RMB drag  orbit      MMB drag  pan          wheel  zoom");
        _statusLines.Add("Del       delete     Esc       quit");

        if (_command.IsOpen)
        {
            _statusLines.Add(string.Empty);
            _statusLines.Add($"> {_command.Text}_");
        }
        else if (_command.Feedback is string feedback)
        {
            _statusLines.Add(string.Empty);
            _statusLines.Add(feedback);
        }
    }

    private string FileLabel()
    {
        if (_scene.FilePath is null)
        {
            return "Unsaved";
        }

        if (_scene.Project is not null)
        {
            return $"{_scene.Project.DisplayName}/{Path.GetFileName(_scene.FilePath)}";
        }

        string path = _scene.FilePath;
        return path.Length <= 56 ? path : "..." + path[^53..];
    }

    private string SelectionLine()
    {
        SceneObject? selected = _scene.SelectedObject;
        if (selected is null)
        {
            return "selected  (none)";
        }

        Vector3Data p = selected.Transform.Position;
        string kind = selected.Kind == SceneObjectKind.Mesh ? "mesh" : "sprite";
        string billboard = selected.Kind == SceneObjectKind.Sprite
            ? (selected.Render.Billboard ? "   billboard" : "   world-rot")
            : string.Empty;
        string drag = _gizmo.Dragging == GizmoAxis.None ? string.Empty : $"   drag {_gizmo.Dragging}";
        return $"selected  {selected.Id}   {kind}   layer {selected.Render.Layer}   ({p.X:0.##}, {p.Y:0.##}, {p.Z:0.##}){billboard}{drag}";
    }

    private string CameraLine()
    {
        if (_camera.UsingPreset)
        {
            return "camera    preset";
        }

        return $"camera    free   dist {_camera.Distance:0.0}   yaw {MathHelper.ToDegrees(_camera.Yaw):0}   pitch {MathHelper.ToDegrees(_camera.Pitch):0}";
    }

    private void SyncCameraPreset()
    {
        if (!_camera.UsingPreset)
        {
            return;
        }

        if (_scene.Settings.Camera is CameraSettings preset)
        {
            _camera.ApplyPreset(preset);
        }
        else
        {
            _camera.ExitPreset();
        }
    }

    private void ToggleCameraMode()
    {
        if (_camera.UsingPreset)
        {
            _camera.ExitPreset();
            _command.Feedback = "camera free";
            return;
        }

        _command.Feedback = _camera.TryEnterPreset(_scene.Settings.Camera)
            ? "camera preset"
            : "no camera preset; use camerapreset to capture this view";
    }
}
