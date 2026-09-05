using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using SmashingEditor.Assets;
using SmashingEditor.Core.Scenes;

namespace SmashingEditor.App;

public sealed class EditorGame : Game
{
    private static readonly Color Background = new(24, 24, 30);

    private const int WheelUnitsPerNotch = 120;
    private const float CoarseNudge = 1f;
    private const float FineNudge = 0.1f;

    private readonly GraphicsDeviceManager _graphics;
    private readonly EditorCamera _camera = new();
    private readonly EditorSceneState _scene = EditorSceneState.CreateUntitled();
    private readonly EditorStatus _status = new();

    private SpriteBatch _spriteBatch = null!;
    private GridRenderer _grid = null!;
    private PlaceholderRenderer _placeholders = null!;
    private TranslateGizmo _gizmo = null!;
    private StatusOverlay _overlay = null!;
    private ManifestOverlay _manifestList = null!;
    private ImGuiRenderer _imgui = null!;
    private readonly EditorMenuBar _menu = new();
    private readonly AssetPreviewSession _preview = new();
    private readonly EffectPreviewSession _effects = new();
    private readonly AssetsPanel _assets = new();
    private readonly WorldsPanel _worlds = new();
    private readonly ObjectsPanel _objects = new();
    private bool _applyDefaultDockLayout;

    private readonly EditorSettings _settings;
    private readonly ManifestSession _manifest = new();
    private readonly string? _screenshotPath;
    private Vector3 _gizmoDragOrigin;
    private readonly Dictionary<string, GizmoDragStart> _gizmoStart = [];
    private bool _boxSelecting;
    private Point _boxStart;
    private Point _boxEnd;

    private MouseState _previousMouse;
    private KeyboardState _previousKeyboard;
    private int _framesDrawn;

    private bool _quitConfirmed;

    /// <param name="screenshotPath">
    /// When set, the editor saves one rendered frame to this path and exits. Rendering bugs are
    /// otherwise invisible to automation. ImGui is skipped so the PNG stays deterministic.
    /// </param>
    /// <param name="demoScene">
    /// Places one mesh and one sprite so a screenshot can verify placeholder rendering without input.
    /// </param>
    public EditorGame(string? screenshotPath = null, bool demoScene = false)
    {
        _screenshotPath = screenshotPath;

        // Screenshot captures must stay deterministic; skip user prefs so grid size cannot drift.
        if (screenshotPath is null)
        {
            _settings = EditorSettingsStore.Load(out string? warning);
            _status.Message = warning;
        }
        else
        {
            _settings = new EditorSettings();
        }

        if (demoScene)
        {
            _scene.Place(SceneObjectKind.Mesh, new Vector3Data(0f, 0.5f, 0f));
            _scene.Place(SceneObjectKind.Sprite, new Vector3Data(2f, 0.5f, 0f));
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
        Window.FileDrop += OnFileDrop;

        base.Initialize();
    }

    private void OnFileDrop(object? sender, FileDropEventArgs e)
    {
        if (_effects.IsCompiling)
        {
            return;
        }

        _menu.RequestImportDrop(e.Files);
    }

    protected override void LoadContent()
    {
        _spriteBatch = new SpriteBatch(GraphicsDevice);
        _grid = new GridRenderer(GraphicsDevice, cellSize: _settings.GridCellSize);
        Effect? lighting = null;
        try
        {
            lighting = Content.Load<Effect>("Lighting");
        }
        catch (Exception)
        {
            _status.Message = "lighting: Lighting.xnb missing or failed to load; shadows stay off";
        }

        _placeholders = new PlaceholderRenderer(GraphicsDevice, lighting);
        _gizmo = new TranslateGizmo(GraphicsDevice);
        _menu.Gizmo = _gizmo;
        SpriteFont font = Content.Load<SpriteFont>("EditorFont");
        _overlay = new StatusOverlay(font);
        _manifestList = new ManifestOverlay(GraphicsDevice, font);
        _imgui = new ImGuiRenderer(this, persistLayout: _screenshotPath is null);
        _imgui.RebuildFontAtlas();
        _applyDefaultDockLayout = _screenshotPath is null && !File.Exists(EditorSettingsStore.IniPath);
        _menu.Bind(
            _scene,
            _camera,
            _settings,
            _manifest,
            _status,
            RebuildGrid,
            ToggleCameraMode,
            assetsChanged: _assets.Invalidate,
            quit: ConfirmExit);
    }

    protected override void OnExiting(object sender, ExitingEventArgs args)
    {
        if (_screenshotPath is not null || _quitConfirmed || !_scene.HasUnsavedChanges)
        {
            if (_screenshotPath is null)
            {
                TrySaveSettings();
            }

            base.OnExiting(sender, args);
            return;
        }

        args.Cancel = true;
        _menu.RequestQuit();
    }

    private void ConfirmExit()
    {
        _quitConfirmed = true;
        Exit();
    }

    protected override void Update(GameTime gameTime)
    {
        KeyboardState keyboard = EditorKeyboard.GetState();
        MouseState mouse = Mouse.GetState();
        _menu.PollDialog();
        bool blocked = _menu.DialogOpen || _effects.IsCompiling;
        bool imguiKeys = _imgui.WantCaptureKeyboard || blocked;
        bool imguiMouse = _imgui.WantCaptureMouse || blocked;

        if (IsActive && !blocked)
        {
            if (!imguiMouse)
            {
                UpdateCamera(mouse);
            }

            UpdateEditing(keyboard, mouse, imguiKeys, imguiMouse);
        }

        PumpPreview();

        _previousMouse = mouse;
        _previousKeyboard = keyboard;
        RememberLastFolder();

        base.Update(gameTime);
    }

    protected override void Draw(GameTime gameTime)
    {
        int effectBeforeDraw = _effects.Messages.Count;
        DrawViewport();
        if (_effects.Messages.Count > effectBeforeDraw)
        {
            _status.Message = _effects.Messages[^1];
        }

        if (_screenshotPath is null)
        {
            DrawImGui(gameTime);
            _overlay.Draw(_spriteBatch, _status.Message, GraphicsDevice.Viewport.Height);
        }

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
        _imgui.Dispose();
        _manifestList.Dispose();
        _preview.Dispose();
        _effects.Dispose();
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

        Viewport full = GraphicsDevice.Viewport;
        Viewport world = WorldViewport(full);
        GraphicsDevice.Viewport = world;

        Matrix view = _camera.View;
        Matrix projection = _camera.GetProjection(world.AspectRatio);

        _placeholders.Draw(
            GraphicsDevice,
            _scene.Objects,
            _scene.SelectedIds,
            _camera.Position,
            view,
            projection,
            _preview.Lookup,
            _effects.Lookup,
            _preview.PixelsPerUnit,
            _settings.RenderLights,
            () => _grid.Draw(GraphicsDevice, view, projection, _scene.Settings.GroundY),
            _settings.ShadowResolution,
            _settings.ShadowStrength,
            _scene.ColliderEdit);

        if (_scene.TryGetGizmoOrigin(out Vector3Data centroid))
        {
            _gizmo.Draw(
                GraphicsDevice,
                ObjectTransform.ToXna(centroid),
                _camera.Position,
                view,
                projection);
        }

        GraphicsDevice.Viewport = full;

        _manifestList.Draw(
            _spriteBatch,
            full.Width,
            world.Y,
            _manifest.Entries,
            _scene.SelectedObject?.Asset);
    }

    private void DrawImGui(GameTime gameTime)
    {
        _imgui.BeforeLayout(gameTime);
        _menu.Draw(
            _scene,
            _camera,
            _settings,
            _manifest,
            _status,
            ConfirmExit,
            RebuildGrid,
            ToggleCameraMode,
            PlaceFromMenu,
            PlaceLightFromMenu,
            ImportPlacement,
            _assets.Invalidate);
        EditorDockSpace.Draw(_applyDefaultDockLayout);
        bool inspector = _settings.ShowInspector;
        PropertyPanel.Draw(_scene, _manifest, _effects, ref inspector);
        _settings.ShowInspector = inspector;
        bool assets = _settings.ShowAssets;
        _assets.Draw(_scene, _status, ref assets);
        _settings.ShowAssets = assets;
        bool worlds = _settings.ShowWorlds;
        _worlds.Draw(_scene, _status, ref worlds);
        _settings.ShowWorlds = worlds;
        bool objects = _settings.ShowObjects;
        _objects.Draw(_scene, _status, ref objects);
        _settings.ShowObjects = objects;
        TryPlaceAssetDrop();
        DrawBoxSelect();
        _menu.DrawDialogBlocker();
        if (!_menu.DialogOpen && _effects.IsCompiling)
        {
            _menu.DrawFullScreenBlocker("Compiling shaders...");
        }
        _imgui.AfterLayout();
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
            _camera.Orbit(-deltaX * _settings.CameraOrbitSpeed, -deltaY * _settings.CameraOrbitSpeed);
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

    private void UpdateEditing(KeyboardState keyboard, MouseState mouse, bool imguiKeys, bool imguiMouse)
    {
        bool ctrl = keyboard.IsKeyDown(Keys.LeftControl) || keyboard.IsKeyDown(Keys.RightControl);
        bool shift = keyboard.IsKeyDown(Keys.LeftShift) || keyboard.IsKeyDown(Keys.RightShift);

        if (!imguiKeys)
        {
            _menu.Bind(_scene, _camera, _settings, _manifest, _status, RebuildGrid, ToggleCameraMode, assetsChanged: _assets.Invalidate);

            if (ctrl && Pressed(keyboard, Keys.Z) && !shift)
            {
                _scene.Undo.Undo(_scene);
                _gizmo.EndDrag();
                return;
            }

            if ((ctrl && Pressed(keyboard, Keys.Y)) || (ctrl && shift && Pressed(keyboard, Keys.Z)))
            {
                _scene.Undo.Redo(_scene);
                _gizmo.EndDrag();
                return;
            }

            if (ctrl && Pressed(keyboard, Keys.O))
            {
                _menu.RequestOpen();
                return;
            }

            if (ctrl && shift && Pressed(keyboard, Keys.S))
            {
                _menu.RequestSaveAll();
                return;
            }

            if (ctrl && Pressed(keyboard, Keys.S))
            {
                _menu.RequestSave();
                return;
            }

            if (ctrl && Pressed(keyboard, Keys.N))
            {
                _menu.RequestNew();
                return;
            }

            if (ctrl && Pressed(keyboard, Keys.E))
            {
                _menu.RequestExport();
                return;
            }

            if (ctrl && Pressed(keyboard, Keys.A))
            {
                _scene.SelectAll();
                return;
            }

            if (ctrl && Pressed(keyboard, Keys.D))
            {
                int count = _scene.DuplicateSelected();
                _status.Message = count > 0 ? $"duplicated {count}" : "nothing selected";
                return;
            }

            if (ctrl && Pressed(keyboard, Keys.C))
            {
                _scene.CopySelected();
                _status.Message = _scene.HasClipboard ? "copied" : "nothing selected";
                return;
            }

            if (ctrl && Pressed(keyboard, Keys.X))
            {
                _scene.CopySelected();
                _gizmo.EndDrag();
                _status.Message = _scene.RemoveSelected() ? "cut" : "nothing selected";
                return;
            }

            if (ctrl && Pressed(keyboard, Keys.V))
            {
                int count = _scene.PasteClipboard();
                _status.Message = count > 0 ? $"pasted {count}" : "clipboard empty";
                return;
            }

            if (Pressed(keyboard, Keys.OemOpenBrackets))
            {
                _status.Message = WorldFileCommands.SwitchRelative(_scene, -1);
                return;
            }

            if (Pressed(keyboard, Keys.OemCloseBrackets))
            {
                _status.Message = WorldFileCommands.SwitchRelative(_scene, 1);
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
                _status.Message = _scene.TrySnapSelectedY(offset)
                    ? $"Y {(_scene.Settings.GroundY + offset).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)}"
                    : "nothing selected";
                return;
            }
        }

        if (!_menu.DialogOpen && !_imgui.WantTextInput && !ctrl)
        {
            if (Pressed(keyboard, Keys.W))
            {
                SetGizmoMode(GizmoMode.Translate);
                return;
            }

            if (Pressed(keyboard, Keys.E))
            {
                SetGizmoMode(GizmoMode.Rotate);
                return;
            }

            if (Pressed(keyboard, Keys.R))
            {
                SetGizmoMode(GizmoMode.Scale);
                return;
            }
        }

        bool overPanel = OverSidePanel(mouse);

        if (!imguiKeys && !_assets.IsFocused && !_worlds.IsFocused && !_objects.IsFocused && Pressed(keyboard, Keys.Delete))
        {
            _gizmo.EndDrag();
            _scene.RemoveSelected();
        }

        if (!imguiKeys && Pressed(keyboard, Keys.Tab))
        {
            _gizmo.EndDrag();
            bool reverse = keyboard.IsKeyDown(Keys.LeftShift) || keyboard.IsKeyDown(Keys.RightShift);
            _scene.CycleSelection(reverse ? -1 : 1);
        }

        if (imguiMouse && _gizmo.Dragging == GizmoAxis.None && !_boxSelecting)
        {
            _gizmo.SetHover(GizmoAxis.None);
            return;
        }

        if (overPanel && _gizmo.Dragging == GizmoAxis.None)
        {
            _gizmo.SetHover(GizmoAxis.None);
            if (mouse.LeftButton == ButtonState.Pressed && _previousMouse.LeftButton == ButtonState.Released)
            {
                HandleSidePanelClick(mouse);
            }

            return;
        }

        UpdateGizmo(mouse);

        if (_gizmo.Dragging == GizmoAxis.None)
        {
            if (!imguiKeys)
            {
                UpdateNudge(keyboard);
            }

            if (_gizmo.Hovered == GizmoAxis.None)
            {
                UpdateClickSelect(mouse, keyboard);
            }
        }
    }

    private void OnTextInput(object? sender, TextInputEventArgs e)
    {
        char c = e.Character;
        if (char.IsControl(c))
        {
            return;
        }

        _imgui.AddInputCharacter(c);
    }

    private Vector3Data ImportPlacement()
    {
        Vector3 hit = PlacementPoint(Mouse.GetState(), preferLookAt: true);
        return ObjectTransform.FromXna(ObjectTransform.SitOnGround(hit, SceneObjectKind.Mesh));
    }

    private string PlaceFromMenu(SceneObjectKind kind, MeshShape shape)
    {
        MouseState mouse = Mouse.GetState();
        Vector3 hit = PlacementPoint(mouse, preferLookAt: true);
        SceneObject obj = _scene.Place(kind, ObjectTransform.FromXna(ObjectTransform.SitOnGround(hit, kind)), shape);
        _gizmo.EndDrag();
        return $"placed {obj.Id}";
    }

    private string PlaceLightFromMenu(SceneLightKind kind)
    {
        MouseState mouse = Mouse.GetState();
        Vector3 hit = PlacementPoint(mouse, preferLookAt: true);
        SceneObject obj = _scene.PlaceLight(kind, ObjectTransform.FromXna(hit));
        _gizmo.EndDrag();
        return $"placed {obj.Id}";
    }

    private Vector3 PlacementPoint(MouseState mouse, bool preferLookAt = false)
    {
        Viewport world = WorldViewport(GraphicsDevice.Viewport);
        if (!preferLookAt && mouse.Y >= world.Y)
        {
            Ray ray = _camera.ScreenPointToRay(new Point(mouse.X, mouse.Y), world);
            if (GroundPicker.TryHit(ray, _scene.Settings.GroundY, out Vector3 hit))
            {
                return hit;
            }
        }

        Vector3 look = _camera.LookAt;
        Vector3 forward = look - _camera.Position;
        forward.Y = 0f;
        if (forward.LengthSquared() < 1e-8f)
        {
            forward = Vector3.Forward;
        }
        else
        {
            forward.Normalize();
        }

        return new Vector3(look.X, _scene.Settings.GroundY, look.Z) + forward * 0.01f;
    }

    private void UpdateGizmo(MouseState mouse)
    {
        if (!_scene.TryGetGizmoOrigin(out Vector3Data centroidData))
        {
            _gizmo.EndDrag();
            _gizmo.SetHover(GizmoAxis.None);
            _gizmoStart.Clear();
            return;
        }

        Vector3 origin = ObjectTransform.ToXna(centroidData);
        Viewport world = WorldViewport(GraphicsDevice.Viewport);
        Ray ray = _camera.ScreenPointToRay(new Point(mouse.X, mouse.Y), world);

        if (_gizmo.Dragging != GizmoAxis.None)
        {
            if (mouse.LeftButton == ButtonState.Released)
            {
                _gizmo.EndDrag();
                _gizmoStart.Clear();
                _scene.Undo.EndCoalesce();
                return;
            }

            ApplyGizmoDrag(ray);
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
            CaptureGizmoStart();
        }
    }

    private void CaptureGizmoStart()
    {
        _gizmoStart.Clear();
        ColliderEditTarget edit = _scene.ColliderEdit;
        foreach (string id in _scene.SelectedIds)
        {
            SceneObject? obj = FindSelected(id);
            if (obj is null)
            {
                continue;
            }

            Vector3Data center = Vector3Data.Zero;
            Vector3Data size = Vector3Data.One;
            float radius = ColliderData.DefaultRadius;
            if (edit == ColliderEditTarget.Collider && obj.Collider is ColliderData collider)
            {
                center = collider.Center;
                size = collider.Size;
                radius = collider.Radius;
            }
            else if (edit == ColliderEditTarget.Collider2D && obj.Collider2D is Collider2DData collider2D)
            {
                center = collider2D.Center;
                size = collider2D.Size;
                radius = collider2D.Radius;
            }

            _gizmoStart[id] = new GizmoDragStart
            {
                Position = obj.Transform.Position,
                Rotation = obj.Transform.Rotation,
                Scale = obj.Transform.Scale,
                ColliderCenter = center,
                ColliderSize = size,
                ColliderRadius = radius
            };
        }
    }

    private SceneObject? FindSelected(string id)
    {
        foreach (SceneObject obj in _scene.Objects)
        {
            if (obj.Id == id)
            {
                return obj;
            }
        }

        return null;
    }

    private void ApplyGizmoDrag(Ray ray)
    {
        ColliderEditTarget edit = _scene.ColliderEdit;
        if (_gizmo.Mode == GizmoMode.Rotate)
        {
            if (edit != ColliderEditTarget.None)
            {
                return;
            }

            if (!_gizmo.TryContinueRotate(ray, _gizmoDragOrigin, out float degrees))
            {
                return;
            }

            ApplyRotateDrag(degrees);
            return;
        }

        if (_gizmo.Mode == GizmoMode.Scale)
        {
            if (!_gizmo.TryContinueScale(ray, _gizmoDragOrigin, _camera.Position, out float factor))
            {
                return;
            }

            if (edit != ColliderEditTarget.None)
            {
                ApplyColliderScaleDrag(edit, factor);
                return;
            }

            ApplyScaleDrag(factor);
            return;
        }

        if (!_gizmo.TryContinueDrag(ray, _gizmoDragOrigin, out Vector3 position))
        {
            return;
        }

        Vector3 delta = position - _gizmoDragOrigin;
        if (edit != ColliderEditTarget.None)
        {
            ApplyColliderTranslateDrag(edit, delta);
            return;
        }

        foreach (KeyValuePair<string, GizmoDragStart> pair in _gizmoStart)
        {
            if (!TrySelectionRootWorld(pair, out SceneObject _, out Matrix startWorld))
            {
                continue;
            }

            startWorld.Translation += delta;
            _scene.TrySetObjectLocalPositionFromWorld(pair.Key, startWorld, "gizmo");
        }
    }

    private void ApplyColliderTranslateDrag(ColliderEditTarget edit, Vector3 delta)
    {
        foreach (KeyValuePair<string, GizmoDragStart> pair in _gizmoStart)
        {
            SceneObject? obj = FindSelected(pair.Key);
            if (obj is null || !HasCollider(obj, edit))
            {
                continue;
            }

            Matrix objectWorld = ObjectTransform.LocalMatrix(pair.Value.Position, pair.Value.Rotation, pair.Value.Scale)
                                 * ObjectTransform.ParentWorldMatrix(obj, _scene.Objects);
            Vector3 startWorld = Vector3.Transform(ObjectTransform.ToXna(pair.Value.ColliderCenter), objectWorld);
            Vector3 local = Vector3.Transform(startWorld + delta, Matrix.Invert(objectWorld));
            Vector3Data center = ObjectTransform.FromXna(local);
            if (edit == ColliderEditTarget.Collider)
            {
                _scene.TrySetColliderCenter(pair.Key, center, "gizmo");
            }
            else
            {
                _scene.TrySetCollider2DCenter(pair.Key, center, "gizmo");
            }
        }
    }

    private void ApplyColliderScaleDrag(ColliderEditTarget edit, float factor)
    {
        GizmoAxis axis = _gizmo.Dragging;
        foreach (KeyValuePair<string, GizmoDragStart> pair in _gizmoStart)
        {
            SceneObject? obj = FindSelected(pair.Key);
            if (obj is null || !HasCollider(obj, edit))
            {
                continue;
            }

            bool sphere = edit == ColliderEditTarget.Collider
                ? obj.Collider?.Kind == SceneColliderKind.Sphere
                : obj.Collider2D?.Kind == SceneCollider2DKind.Circle;
            if (sphere)
            {
                float radius = MathF.Max(0.001f, pair.Value.ColliderRadius * factor);
                if (edit == ColliderEditTarget.Collider)
                {
                    _scene.TrySetColliderRadius(pair.Key, radius, "gizmo");
                }
                else
                {
                    _scene.TrySetCollider2DRadius(pair.Key, radius, "gizmo");
                }

                continue;
            }

            Vector3Data size = ScaleColliderExtent(pair.Value.ColliderSize, axis, factor);
            if (edit == ColliderEditTarget.Collider)
            {
                _scene.TrySetColliderSize(pair.Key, size, "gizmo");
            }
            else
            {
                _scene.TrySetCollider2DSize(pair.Key, size, "gizmo");
            }
        }
    }

    private static bool HasCollider(SceneObject obj, ColliderEditTarget edit) =>
        edit == ColliderEditTarget.Collider ? obj.Collider is not null : obj.Collider2D is not null;

    private void ApplyRotateDrag(float degrees)
    {
        Vector3 axis = TranslateGizmo.AxisVector(_gizmo.Dragging);
        Vector3 pivot = _gizmoDragOrigin;
        Matrix rotation = Matrix.CreateFromAxisAngle(axis, MathHelper.ToRadians(degrees));
        foreach (KeyValuePair<string, GizmoDragStart> pair in _gizmoStart)
        {
            if (!TrySelectionRootWorld(pair, out SceneObject _, out Matrix startWorld))
            {
                continue;
            }

            Matrix world = startWorld
                           * Matrix.CreateTranslation(-pivot)
                           * rotation
                           * Matrix.CreateTranslation(pivot);
            _scene.TrySetObjectLocalFromWorld(pair.Key, world, "gizmo", pair.Value.Rotation);
        }
    }

    private void ApplyScaleDrag(float factor)
    {
        GizmoAxis axis = _gizmo.Dragging;
        Vector3 pivot = _gizmoDragOrigin;
        foreach (KeyValuePair<string, GizmoDragStart> pair in _gizmoStart)
        {
            if (!TrySelectionRootWorld(pair, out SceneObject _, out Matrix startWorld))
            {
                continue;
            }

            if (!startWorld.Decompose(out Vector3 scale, out Quaternion rotation, out Vector3 pos))
            {
                continue;
            }

            Vector3 newPos = pivot + ScaleOffset(pos - pivot, axis, factor);
            Vector3Data nextScale = ScaleVector(ObjectTransform.FromXna(scale), axis, factor);
            Matrix world = Matrix.CreateScale(ObjectTransform.ToXna(nextScale))
                           * Matrix.CreateFromQuaternion(rotation)
                           * Matrix.CreateTranslation(newPos);
            _scene.TrySetObjectLocalFromWorld(pair.Key, world, "gizmo", pair.Value.Rotation);
        }
    }

    private bool TrySelectionRootWorld(
        KeyValuePair<string, GizmoDragStart> pair,
        out SceneObject obj,
        out Matrix startWorld)
    {
        obj = null!;
        startWorld = Matrix.Identity;
        SceneObject? found = FindSelected(pair.Key);
        if (found is null || !SceneHierarchy.IsSelectionRoot(found, _scene.Objects, _scene.SelectedIds))
        {
            return false;
        }

        obj = found;
        startWorld = ObjectTransform.LocalMatrix(pair.Value.Position, pair.Value.Rotation, pair.Value.Scale)
                     * ObjectTransform.ParentWorldMatrix(found, _scene.Objects);
        return true;
    }

    private static Vector3 ScaleOffset(Vector3 offset, GizmoAxis axis, float factor) => axis switch
    {
        GizmoAxis.X => new Vector3(offset.X * factor, offset.Y, offset.Z),
        GizmoAxis.Y => new Vector3(offset.X, offset.Y * factor, offset.Z),
        GizmoAxis.Z => new Vector3(offset.X, offset.Y, offset.Z * factor),
        _ => offset * factor
    };

    private static Vector3Data ScaleVector(Vector3Data scale, GizmoAxis axis, float factor)
    {
        float x = scale.X;
        float y = scale.Y;
        float z = scale.Z;
        if (axis is GizmoAxis.X or GizmoAxis.All)
        {
            x = MathF.Max(0.01f, scale.X * factor);
        }

        if (axis is GizmoAxis.Y or GizmoAxis.All)
        {
            y = MathF.Max(0.01f, scale.Y * factor);
        }

        if (axis is GizmoAxis.Z or GizmoAxis.All)
        {
            z = MathF.Max(0.01f, scale.Z * factor);
        }

        return new Vector3Data(x, y, z);
    }

    private static Vector3Data ScaleColliderExtent(Vector3Data size, GizmoAxis axis, float factor)
    {
        float x = size.X;
        float y = size.Y;
        float z = size.Z;
        const float min = 0.001f;
        if (axis is GizmoAxis.X or GizmoAxis.All)
        {
            x = MathF.Max(min, size.X * factor);
        }

        if (axis is GizmoAxis.Y or GizmoAxis.All)
        {
            y = MathF.Max(min, size.Y * factor);
        }

        if (axis is GizmoAxis.Z or GizmoAxis.All)
        {
            z = MathF.Max(min, size.Z * factor);
        }

        return new Vector3Data(x, y, z);
    }

    private void UpdateClickSelect(MouseState mouse, KeyboardState keyboard)
    {
        bool shift = keyboard.IsKeyDown(Keys.LeftShift) || keyboard.IsKeyDown(Keys.RightShift);
        bool ctrl = keyboard.IsKeyDown(Keys.LeftControl) || keyboard.IsKeyDown(Keys.RightControl);

        if (_boxSelecting)
        {
            _boxEnd = new Point(mouse.X, mouse.Y);
            if (mouse.LeftButton != ButtonState.Released)
            {
                return;
            }

            _boxSelecting = false;
            if (BoxSize(_boxStart, _boxEnd) >= 4)
            {
                SelectBoxed(shift);
            }
            else if (!shift)
            {
                _scene.Select(null);
            }

            return;
        }

        if (mouse.LeftButton != ButtonState.Pressed || _previousMouse.LeftButton != ButtonState.Released)
        {
            return;
        }

        if (!GraphicsDevice.Viewport.Bounds.Contains(mouse.X, mouse.Y))
        {
            return;
        }

        Viewport world = WorldViewport(GraphicsDevice.Viewport);
        if (mouse.Y < world.Y)
        {
            return;
        }

        Ray ray = _camera.ScreenPointToRay(new Point(mouse.X, mouse.Y), world);
        if (ObjectPicker.TryPick(
                ray,
                _scene.Objects,
                _camera.Position,
                _preview.Lookup,
                _preview.PixelsPerUnit,
                out string id))
        {
            if (ctrl)
            {
                _scene.ToggleSelection(id);
            }
            else if (shift)
            {
                _scene.AddToSelection(id);
            }
            else
            {
                _scene.Select(id);
            }
        }
        else
        {
            _boxSelecting = true;
            _boxStart = new Point(mouse.X, mouse.Y);
            _boxEnd = _boxStart;
        }
    }

    private static int BoxSize(Point a, Point b) =>
        Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

    private void SelectBoxed(bool additive)
    {
        int minX = Math.Min(_boxStart.X, _boxEnd.X);
        int maxX = Math.Max(_boxStart.X, _boxEnd.X);
        int minY = Math.Min(_boxStart.Y, _boxEnd.Y);
        int maxY = Math.Max(_boxStart.Y, _boxEnd.Y);
        Viewport world = WorldViewport(GraphicsDevice.Viewport);
        Matrix view = _camera.View;
        Matrix projection = _camera.GetProjection(world.AspectRatio);
        List<string> hits = [];
        foreach (SceneObject obj in _scene.Objects)
        {
            if (!obj.Render.Visible)
            {
                continue;
            }

            Vector3 screen = world.Project(
                ObjectTransform.WorldTranslation(obj, _scene.Objects),
                projection,
                view,
                Matrix.Identity);
            if (screen.Z < 0f || screen.Z > 1f)
            {
                continue;
            }

            if (screen.X >= minX && screen.X <= maxX && screen.Y >= minY && screen.Y <= maxY)
            {
                hits.Add(obj.Id);
            }
        }

        _scene.SelectMany(hits, additive);
    }

    private void DrawBoxSelect()
    {
        if (!_boxSelecting || BoxSize(_boxStart, _boxEnd) < 4)
        {
            return;
        }

        float x0 = MathF.Min(_boxStart.X, _boxEnd.X);
        float y0 = MathF.Min(_boxStart.Y, _boxEnd.Y);
        float x1 = MathF.Max(_boxStart.X, _boxEnd.X);
        float y1 = MathF.Max(_boxStart.Y, _boxEnd.Y);
        ImGuiNET.ImDrawListPtr draw = ImGuiNET.ImGui.GetBackgroundDrawList();
        uint fill = ImGuiNET.ImGui.ColorConvertFloat4ToU32(new System.Numerics.Vector4(0.30f, 0.52f, 0.92f, 0.18f));
        uint edge = ImGuiNET.ImGui.ColorConvertFloat4ToU32(new System.Numerics.Vector4(0.45f, 0.72f, 1f, 0.90f));
        draw.AddRectFilled(new System.Numerics.Vector2(x0, y0), new System.Numerics.Vector2(x1, y1), fill);
        draw.AddRect(new System.Numerics.Vector2(x0, y0), new System.Numerics.Vector2(x1, y1), edge);
    }

    private void TryPlaceAssetDrop()
    {
        if (_effects.IsCompiling || _assets.ViewportDropFile is not string relative)
        {
            return;
        }

        if (_worlds.IsHovered || _objects.IsHovered || PropertyPanel.Hovered)
        {
            return;
        }

        MouseState mouse = Mouse.GetState();
        if (mouse.Y < WorldViewport(GraphicsDevice.Viewport).Y)
        {
            return;
        }

        _status.Message = PlaceExistingAsset(relative, mouse);
    }

    private string PlaceExistingAsset(string relative, MouseState mouse)
    {
        ProjectProfile? profile = ProjectProfileStore.LoadBeside(_scene.FilePath, _scene.Project?.ProjectPath, out string message);
        if (profile is null)
        {
            return message;
        }

        string? assetRoot = profile.ResolvedAssetRoot;
        if (assetRoot is null)
        {
            return "no asset root";
        }

        string full = Path.GetFullPath(Path.Combine(assetRoot, relative));
        AssetKind? kind = AssetClassifier.Classify(full, profile);
        if (kind is null)
        {
            return $"drop: unsupported '{Path.GetExtension(relative)}'";
        }

        string assetName = AssetImportName.FromFile(full, assetRoot);
        if (kind == AssetKind.Effect)
        {
            return _scene.TrySetSelectedEffect(assetName)
                ? $"effect {assetName}"
                : "select an object to assign this effect";
        }

        Vector3 hit = PlacementPoint(mouse, preferLookAt: false);
        SceneObjectKind objectKind = kind == AssetKind.Model ? SceneObjectKind.Mesh : SceneObjectKind.Sprite;
        SceneObject obj = _scene.PlaceImported(
            objectKind,
            ObjectTransform.FromXna(ObjectTransform.SitOnGround(hit, objectKind)),
            assetName);
        _gizmo.EndDrag();
        return $"placed {obj.Id}  asset {obj.Asset}";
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

    private void SetGizmoMode(GizmoMode mode)
    {
        _gizmo.Mode = mode;
        _gizmo.EndDrag();
        _status.Message = mode switch
        {
            GizmoMode.Rotate => "gizmo: rotate",
            GizmoMode.Scale => "gizmo: scale",
            _ => "gizmo: translate"
        };
    }

    private bool Pressed(KeyboardState keyboard, Keys key) =>
        keyboard.IsKeyDown(key) && _previousKeyboard.IsKeyUp(key);

    private void SyncCameraPreset()
    {
        if (!_camera.UsingPreset)
        {
            return;
        }

        SceneObject? camera = null;
        if (_camera.PresetObjectId is string id)
        {
            IReadOnlyList<SceneObject> objects = _scene.Objects;
            for (int i = 0; i < objects.Count; i++)
            {
                if (string.Equals(objects[i].Id, id, StringComparison.Ordinal))
                {
                    camera = objects[i];
                    break;
                }
            }
        }
        else
        {
            camera = SceneCameras.FindMain(_scene.Objects);
        }
        if (camera is not null && SceneCameras.IsCamera(camera))
        {
            _camera.ApplyWorldView(
                ObjectTransform.AuthoredWorldMatrix(camera, _scene.Objects),
                ObjectTransform.WorldCameraFov(camera),
                camera.Id);
            return;
        }

        if (_scene.Settings.Camera is CameraSettings preset)
        {
            _camera.ApplyPreset(preset);
            return;
        }

        _camera.ExitPreset();
    }

    private void ToggleCameraMode()
    {
        if (_camera.UsingPreset)
        {
            _camera.ExitPreset();
            _status.Message = "camera free";
            return;
        }

        SceneObject? main = SceneCameras.FindMain(_scene.Objects);
        if (main is not null
            && _camera.TryEnterWorldView(
                ObjectTransform.AuthoredWorldMatrix(main, _scene.Objects),
                ObjectTransform.WorldCameraFov(main),
                main.Id))
        {
            _status.Message = "camera main";
            return;
        }

        _status.Message = _camera.TryEnterPreset(_scene.Settings.Camera)
            ? "camera preset"
            : "no Main Camera; use Object → Add Camera";
    }

    private Viewport WorldViewport(Viewport full)
    {
        int bar = _screenshotPath is null
            ? Math.Clamp((int)MathF.Ceiling(_menu.Height), 0, Math.Max(0, full.Height - 1))
            : 0;
        return new Viewport(full.X, full.Y + bar, full.Width, Math.Max(1, full.Height - bar));
    }

    private bool OverSidePanel(MouseState mouse) =>
        _manifestList.Contains(mouse.X, mouse.Y);

    private void HandleSidePanelClick(MouseState mouse)
    {
        if (_manifestList.TryHit(mouse.X, mouse.Y, out int assetIndex)
            && assetIndex >= 0
            && assetIndex < _manifest.Entries.Count)
        {
            string id = _manifest.Entries[assetIndex].Id;
            _status.Message = _scene.TrySetSelectedAsset(id) ? $"asset {id}" : "nothing selected";
        }
    }

    private void PumpPreview()
    {
        int before = _preview.Messages.Count;
        _preview.Bind(_scene.FilePath, _scene.Project?.ProjectPath);
        _preview.Sync(_scene.Objects);
        _preview.Pump(GraphicsDevice);
        if (_preview.TakeProfileMessage() is string profile)
        {
            _status.Message = profile;
        }
        else if (_preview.Messages.Count > before)
        {
            _status.Message = _preview.Messages[^1];
        }

        int effectBefore = _effects.Messages.Count;
        _effects.Bind(_preview.Resolver, GraphicsDevice, _preview.Profile);
        _effects.Prepare(_scene.Objects);
        if (_effects.Messages.Count > effectBefore)
        {
            _status.Message = _effects.Messages[^1];
        }

        int gpuBefore = _effects.Messages.Count;
        _effects.UploadReady(_scene.Objects);
        if (_effects.Messages.Count > gpuBefore)
        {
            _status.Message = _effects.Messages[^1];
        }
    }

    private void RebuildGrid()
    {
        _grid.Dispose();
        _grid = new GridRenderer(GraphicsDevice, cellSize: _settings.GridCellSize);
    }

    private void RememberLastFolder()
    {
        if (_screenshotPath is not null || _scene.FilePath is not string path)
        {
            return;
        }

        string? directory = Path.GetDirectoryName(path);
        if (string.IsNullOrEmpty(directory))
        {
            return;
        }

        _settings.LastOpenedFolder = directory;
        _settings.LastOpenedWorld = path;
    }

    private void TrySaveSettings()
    {
        try
        {
            EditorSettingsStore.Save(_settings);
            if (_screenshotPath is null)
            {
                _imgui.SaveIni(EditorSettingsStore.IniPath);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private readonly struct GizmoDragStart
    {
        public required Vector3Data Position { get; init; }
        public required Vector3Data Rotation { get; init; }
        public required Vector3Data Scale { get; init; }
        public Vector3Data ColliderCenter { get; init; }
        public Vector3Data ColliderSize { get; init; }
        public float ColliderRadius { get; init; }
    }
}
