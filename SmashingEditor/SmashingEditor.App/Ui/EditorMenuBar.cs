using System.Numerics;
using ImGuiNET;
using SmashingEditor.Core.Scenes;

namespace SmashingEditor.App;

/// <summary>ImGui main menu bar: File / Edit / Object / View / Settings.</summary>
internal sealed class EditorMenuBar
{
    private string _newWorldName = string.Empty;
    private string _pathBuffer = string.Empty;
    private bool _openNewWorldPopup;
    private bool _openUnsavedPopup;
    private bool _openPathPopup;
    private PendingFileAction _pending;
    private PathPromptKind _pathKind;
    private float _groundY;
    private float _gridSize;
    private float _cameraSpeed;
    private bool _editingGround;
    private bool _editingGrid;
    private bool _editingSpeed;
    private Task<NativeDialogPick>? _dialog;
    private Action<NativeDialogPick>? _onDialog;
    private Action? _afterSaveAs;

    public float Height { get; private set; }

    public bool DialogOpen => _dialog is not null && !_dialog.IsCompleted;

    public void Bind(
        EditorSceneState scene,
        EditorCamera camera,
        EditorSettings settings,
        ManifestSession manifest,
        EditorStatus status,
        Action rebuildGrid,
        Action toggleCamera)
    {
        Scene = scene;
        Camera = camera;
        Settings = settings;
        Manifest = manifest;
        Status = status;
        RebuildGrid = rebuildGrid;
        ToggleCamera = toggleCamera;
    }

    public void RequestOpen() => BeginOpen();

    public void RequestNew() => BeginNew();

    public void RequestExport() => ExportJson();

    public void RequestSave() => SaveOrPrompt();

    public void RequestSaveAll() => SaveOrPrompt(all: true);

    private EditorSceneState Scene { get; set; } = null!;

    private EditorCamera Camera { get; set; } = null!;

    private EditorSettings Settings { get; set; } = null!;

    private ManifestSession Manifest { get; set; } = null!;

    private EditorStatus Status { get; set; } = null!;

    private Action RebuildGrid { get; set; } = null!;

    private Action ToggleCamera { get; set; } = null!;

    public void Draw(
        EditorSceneState scene,
        EditorCamera camera,
        EditorSettings settings,
        ManifestSession manifest,
        EditorStatus status,
        Action quit,
        Action rebuildGrid,
        Action toggleCamera,
        Func<SceneObjectKind, MeshShape, string> place)
    {
        Bind(scene, camera, settings, manifest, status, rebuildGrid, toggleCamera);
        PollDialog();
        if (!_editingGround)
        {
            _groundY = scene.Settings.GroundY;
        }

        if (!_editingGrid)
        {
            _gridSize = settings.GridCellSize;
        }

        if (!_editingSpeed)
        {
            _cameraSpeed = settings.CameraOrbitSpeed;
        }

        Height = 0f;
        if (!ImGui.BeginMainMenuBar())
        {
            DrawPopups();
            return;
        }

        Height = ImGui.GetWindowSize().Y;

        DrawFileMenu(quit);
        DrawEditMenu();
        DrawObjectMenu(place);
        DrawViewMenu();
        DrawSettingsMenu();

        ImGui.EndMainMenuBar();
        DrawPopups();
    }

    private void DrawFileMenu(Action quit)
    {
        if (!ImGui.BeginMenu("File"))
        {
            return;
        }

        if (ImGui.MenuItem("Open...", "Ctrl+O"))
        {
            BeginOpen();
        }

        if (ImGui.MenuItem("Save", "Ctrl+S"))
        {
            RequestSave();
        }

        if (ImGui.MenuItem("Save All", "Ctrl+Shift+S"))
        {
            RequestSaveAll();
        }

        if (ImGui.MenuItem("Save As..."))
        {
            SaveAs();
        }

        ImGui.Separator();

        if (ImGui.MenuItem("New...", "Ctrl+N"))
        {
            BeginNew();
        }

        if (ImGui.MenuItem("New World", enabled: Scene.Project is not null))
        {
            _openNewWorldPopup = true;
        }
        else if (Scene.Project is null && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
        {
            ImGui.SetTooltip("Open a world project first.");
        }

        if (ImGui.MenuItem("Export JSON...", "Ctrl+E"))
        {
            ExportJson();
        }

        ImGui.Separator();

        if (ImGui.MenuItem("Quit", "Esc"))
        {
            quit();
        }

        ImGui.EndMenu();
    }

    private void DrawEditMenu()
    {
        if (!ImGui.BeginMenu("Edit"))
        {
            return;
        }

        if (ImGui.MenuItem("Undo", "Ctrl+Z", selected: false, enabled: Scene.Undo.CanUndo))
        {
            Scene.Undo.Undo(Scene);
        }

        if (ImGui.MenuItem("Redo", "Ctrl+Y", selected: false, enabled: Scene.Undo.CanRedo))
        {
            Scene.Undo.Redo(Scene);
        }

        ImGui.Separator();

        if (ImGui.MenuItem("Delete", "Del", selected: false, enabled: Scene.SelectedObject is not null))
        {
            Scene.RemoveSelected();
        }

        ImGui.EndMenu();
    }

    private void DrawObjectMenu(Func<SceneObjectKind, MeshShape, string> place)
    {
        if (!ImGui.BeginMenu("Object"))
        {
            return;
        }

        if (ImGui.BeginMenu("Add Primitive"))
        {
            if (ImGui.MenuItem("Cube", "1"))
            {
                Status.Message = place(SceneObjectKind.Mesh, MeshShape.Cube);
            }

            if (ImGui.MenuItem("Sphere"))
            {
                Status.Message = place(SceneObjectKind.Mesh, MeshShape.Sphere);
            }

            ImGui.EndMenu();
        }

        if (ImGui.MenuItem("Add Sprite", "2"))
        {
            Status.Message = place(SceneObjectKind.Sprite, MeshShape.Cube);
        }

        ImGui.BeginDisabled();
        ImGui.MenuItem("Import Mesh...");
        ImGui.EndDisabled();
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
        {
            ImGui.SetTooltip("Scheduled for E9");
        }

        ImGui.EndMenu();
    }

    private void DrawViewMenu()
    {
        if (!ImGui.BeginMenu("View"))
        {
            return;
        }

        if (ImGui.MenuItem("Free Camera", "V", Camera.UsingPreset == false))
        {
            if (Camera.UsingPreset)
            {
                ToggleCamera();
            }
        }

        if (ImGui.MenuItem("Scene Camera Preset", "V", Camera.UsingPreset))
        {
            if (!Camera.UsingPreset)
            {
                ToggleCamera();
            }
        }

        ImGui.Separator();

        if (ImGui.MenuItem("Capture Camera Preset"))
        {
            Status.Message = AuthoringCommands.Execute(["camerapreset"], Scene, Camera, Manifest, Settings, null);
        }

        if (ImGui.MenuItem("Replace Camera Preset"))
        {
            Status.Message = AuthoringCommands.Execute(["camerapreset!"], Scene, Camera, Manifest, Settings, null);
        }

        ImGui.Separator();

        ImGui.InputFloat("Ground Y", ref _groundY, 0.01f, 0.1f, "%.3f");
        _editingGround = ImGui.IsItemActive();
        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            Scene.SetGroundY(_groundY);
            Status.Message = $"groundY {_groundY.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)}";
        }

        ImGui.EndMenu();
    }

    private void DrawSettingsMenu()
    {
        if (!ImGui.BeginMenu("Settings"))
        {
            return;
        }

        ImGui.InputFloat("Grid size", ref _gridSize, 0.1f, 1f, "%.3f");
        _editingGrid = ImGui.IsItemActive();
        if (ImGui.IsItemDeactivatedAfterEdit() && float.IsFinite(_gridSize) && _gridSize > 0f)
        {
            Settings.GridCellSize = _gridSize;
            RebuildGrid();
            Status.Message = $"grid {_gridSize.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)}";
        }

        ImGui.InputFloat("Orbit speed", ref _cameraSpeed, 0.001f, 0.01f, "%.4f");
        _editingSpeed = ImGui.IsItemActive();
        if (ImGui.IsItemDeactivatedAfterEdit() && float.IsFinite(_cameraSpeed) && _cameraSpeed > 0f)
        {
            Settings.CameraOrbitSpeed = _cameraSpeed;
            Status.Message = $"camspeed {_cameraSpeed.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)}";
        }

        ImGui.Separator();

        if (ImGui.MenuItem("Load Manifest..."))
        {
            LoadManifest();
        }

        if (ImGui.MenuItem("Clear Manifest", enabled: Manifest.Entries.Count > 0))
        {
            Status.Message = Manifest.Clear();
        }

        ImGui.EndMenu();
    }

    private void DrawPopups()
    {
        DrawNewWorldPopup();
        DrawUnsavedPopup();
        DrawPathPopup();
    }

    private void DrawNewWorldPopup()
    {
        if (_openNewWorldPopup)
        {
            ImGui.OpenPopup("New World");
            _openNewWorldPopup = false;
        }

        bool open = true;
        if (!ImGui.BeginPopupModal("New World", ref open, ImGuiWindowFlags.AlwaysAutoResize))
        {
            return;
        }

        ImGui.InputText("Name", ref _newWorldName, 64);
        if (ImGui.Button("Create") && !string.IsNullOrWhiteSpace(_newWorldName))
        {
            Status.Message = WorldFileCommands.Execute(["newworld", _newWorldName.Trim()], Scene);
            _newWorldName = string.Empty;
            ImGui.CloseCurrentPopup();
        }

        ImGui.SameLine();
        if (ImGui.Button("Cancel"))
        {
            ImGui.CloseCurrentPopup();
        }

        ImGui.EndPopup();
    }

    private void DrawUnsavedPopup()
    {
        if (_openUnsavedPopup)
        {
            ImGui.OpenPopup("Unsaved changes");
            _openUnsavedPopup = false;
        }

        bool open = true;
        if (!ImGui.BeginPopupModal("Unsaved changes", ref open, ImGuiWindowFlags.AlwaysAutoResize))
        {
            return;
        }

        ImGui.TextUnformatted("Save all dirty worlds, discard changes, or cancel?");
        if (ImGui.Button("Save"))
        {
            ImGui.CloseCurrentPopup();
            SaveOrPrompt(all: true, afterSaved: () =>
            {
                if (!Scene.HasUnsavedChanges)
                {
                    ContinuePending(force: false);
                }
                else
                {
                    _openUnsavedPopup = true;
                }
            });
        }

        ImGui.SameLine();
        if (ImGui.Button("Discard"))
        {
            ImGui.CloseCurrentPopup();
            ContinuePending(force: true);
        }

        ImGui.SameLine();
        if (ImGui.Button("Cancel"))
        {
            _pending = PendingFileAction.None;
            ImGui.CloseCurrentPopup();
        }

        ImGui.EndPopup();
    }

    private void DrawPathPopup()
    {
        if (_openPathPopup)
        {
            ImGui.OpenPopup("Path");
            _openPathPopup = false;
        }

        bool open = true;
        if (!ImGui.BeginPopupModal("Path", ref open, ImGuiWindowFlags.AlwaysAutoResize))
        {
            return;
        }

        ImGui.TextUnformatted(PathPromptLabel(_pathKind));
        ImGui.SetNextItemWidth(420f);
        ImGui.InputText("##path", ref _pathBuffer, 512);
        if (ImGui.Button("OK") && !string.IsNullOrWhiteSpace(_pathBuffer))
        {
            ApplyPath(_pathBuffer.Trim());
            ImGui.CloseCurrentPopup();
        }

        ImGui.SameLine();
        if (ImGui.Button("Cancel"))
        {
            if (_pathKind == PathPromptKind.SaveAs)
            {
                CancelSaveAs();
            }

            ImGui.CloseCurrentPopup();
        }

        ImGui.EndPopup();
    }

    private void BeginOpen()
    {
        _pending = PendingFileAction.Open;
        if (Scene.HasUnsavedChanges)
        {
            _openUnsavedPopup = true;
            return;
        }

        ContinuePending(force: false);
    }

    private void BeginNew()
    {
        _pending = PendingFileAction.New;
        if (Scene.HasUnsavedChanges)
        {
            _openUnsavedPopup = true;
            return;
        }

        ContinuePending(force: false);
    }

    private void ContinuePending(bool force)
    {
        PendingFileAction pending = _pending;
        _pending = PendingFileAction.None;
        if (pending == PendingFileAction.Open)
        {
            PickOpen(force);
        }
        else if (pending == PendingFileAction.New)
        {
            PickNew(force);
        }
    }

    private void PickOpen(bool force)
    {
        BeginDialog(
            NativePathDialog.OpenFileAsync("Open world", Settings.LastOpenedFolder, "World files | *.cs *.csproj"),
            pick =>
            {
                if (pick.Result == NativeDialogResult.Picked)
                {
                    Status.Message = WorldFileCommands.Execute([force ? "open!" : "open", pick.Path], Scene);
                    return;
                }

                if (pick.Result == NativeDialogResult.Unavailable)
                {
                    PromptPath(PathPromptKind.Open, force);
                }
            });
    }

    private void PickNew(bool force)
    {
        BeginDialog(
            NativePathDialog.PickFolderAsync("New world project", Settings.LastOpenedFolder),
            pick =>
            {
                if (pick.Result == NativeDialogResult.Picked)
                {
                    Status.Message = WorldFileCommands.Execute([force ? "new!" : "new", pick.Path], Scene);
                    return;
                }

                if (pick.Result == NativeDialogResult.Unavailable)
                {
                    PromptPath(PathPromptKind.New, force);
                }
            });
    }

    private void SaveOrPrompt(bool all = false, Action? afterSaved = null)
    {
        if (WorldFileCommands.NeedsProjectFolder(Scene))
        {
            SaveAs(afterSaved);
            return;
        }

        Status.Message = all ? WorldFileCommands.SaveAll(Scene) : WorldFileCommands.Save(Scene);
        afterSaved?.Invoke();
    }

    private void SaveAs(Action? afterSaved = null)
    {
        _afterSaveAs = afterSaved;
        BeginDialog(
            NativePathDialog.PickFolderAsync("Save as project folder", Settings.LastOpenedFolder),
            pick =>
            {
                if (pick.Result == NativeDialogResult.Picked)
                {
                    Status.Message = WorldFileCommands.Execute(["saveas", pick.Path], Scene);
                    FinishSaveAs();
                    return;
                }

                if (pick.Result == NativeDialogResult.Unavailable)
                {
                    PromptPath(PathPromptKind.SaveAs, force: false);
                    return;
                }

                CancelSaveAs();
            });
    }

    private void FinishSaveAs()
    {
        Action? after = _afterSaveAs;
        _afterSaveAs = null;
        after?.Invoke();
    }

    private void CancelSaveAs()
    {
        _afterSaveAs = null;
        if (_pending != PendingFileAction.None)
        {
            _openUnsavedPopup = true;
        }
    }

    private void ExportJson()
    {
        BeginDialog(
            NativePathDialog.SaveFileAsync("Export JSON", Settings.LastOpenedFolder, "Scene JSON | *.scene.json"),
            pick =>
            {
                if (pick.Result == NativeDialogResult.Picked)
                {
                    Status.Message = WorldFileCommands.Execute(["export", EnsureJsonExtension(pick.Path)], Scene);
                    return;
                }

                if (pick.Result == NativeDialogResult.Unavailable)
                {
                    PromptPath(PathPromptKind.Export, force: false);
                }
            });
    }

    private void LoadManifest()
    {
        BeginDialog(
            NativePathDialog.OpenFileAsync("Load manifest", Settings.LastOpenedFolder, "JSON | *.json"),
            pick =>
            {
                if (pick.Result == NativeDialogResult.Picked)
                {
                    Status.Message = Manifest.Load(pick.Path);
                    return;
                }

                if (pick.Result == NativeDialogResult.Unavailable)
                {
                    PromptPath(PathPromptKind.Manifest, force: false);
                }
            });
    }

    private void BeginDialog(Task<NativeDialogPick> task, Action<NativeDialogPick> onComplete)
    {
        if (_dialog is not null)
        {
            return;
        }

        _dialog = task;
        _onDialog = onComplete;
    }

    public void PollDialog()
    {
        if (_dialog is not { IsCompleted: true } task)
        {
            return;
        }

        Action<NativeDialogPick>? onComplete = _onDialog;
        _dialog = null;
        _onDialog = null;
        NativeDialogPick pick = task.IsFaulted
            ? new NativeDialogPick(NativeDialogResult.Unavailable, string.Empty)
            : task.GetAwaiter().GetResult();
        onComplete?.Invoke(pick);
    }

    public void DrawDialogBlocker()
    {
        if (!DialogOpen)
        {
            return;
        }

        ImGuiIOPtr io = ImGui.GetIO();
        ImGui.SetNextWindowPos(Vector2.Zero);
        ImGui.SetNextWindowSize(io.DisplaySize);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);
        ImGui.PushStyleColor(ImGuiCol.WindowBg, new Vector4(0.04f, 0.04f, 0.07f, 0.72f));
        ImGui.Begin(
            "##native-dialog-block",
            ImGuiWindowFlags.NoTitleBar
            | ImGuiWindowFlags.NoResize
            | ImGuiWindowFlags.NoMove
            | ImGuiWindowFlags.NoScrollbar
            | ImGuiWindowFlags.NoScrollWithMouse
            | ImGuiWindowFlags.NoCollapse
            | ImGuiWindowFlags.NoSavedSettings
            | ImGuiWindowFlags.NoNav);
        const string message = "Complete the dialog";
        Vector2 text = ImGui.CalcTextSize(message);
        ImGui.SetCursorPos(new Vector2((io.DisplaySize.X - text.X) * 0.5f, Height + 28f));
        ImGui.TextUnformatted(message);
        ImGui.End();
        ImGui.PopStyleColor();
        ImGui.PopStyleVar(2);
    }

    private void PromptPath(PathPromptKind kind, bool force)
    {
        _pathKind = kind;
        if (force && kind == PathPromptKind.Open)
        {
            _pathKind = PathPromptKind.OpenForce;
        }
        else if (force && kind == PathPromptKind.New)
        {
            _pathKind = PathPromptKind.NewForce;
        }

        _pathBuffer = Settings.LastOpenedFolder ?? string.Empty;
        _openPathPopup = true;
    }

    private void ApplyPath(string path)
    {
        Status.Message = _pathKind switch
        {
            PathPromptKind.Open => WorldFileCommands.Execute(["open", path], Scene),
            PathPromptKind.OpenForce => WorldFileCommands.Execute(["open!", path], Scene),
            PathPromptKind.New => WorldFileCommands.Execute(["new", path], Scene),
            PathPromptKind.NewForce => WorldFileCommands.Execute(["new!", path], Scene),
            PathPromptKind.SaveAs => WorldFileCommands.Execute(["saveas", path], Scene),
            PathPromptKind.Export => WorldFileCommands.Execute(["export", EnsureJsonExtension(path)], Scene),
            PathPromptKind.Manifest => Manifest.Load(path),
            _ => Status.Message
        };

        if (_pathKind == PathPromptKind.SaveAs)
        {
            FinishSaveAs();
        }
    }

    private static string PathPromptLabel(PathPromptKind kind) => kind switch
    {
        PathPromptKind.Open or PathPromptKind.OpenForce => "World file or .csproj",
        PathPromptKind.New or PathPromptKind.NewForce => "New project folder",
        PathPromptKind.SaveAs => "Project folder",
        PathPromptKind.Export => "Export .scene.json path",
        PathPromptKind.Manifest => "Manifest .json path",
        _ => "Path"
    };

    private static string EnsureJsonExtension(string path)
    {
        if (!path.EndsWith(".scene.json", StringComparison.OrdinalIgnoreCase)
            && !path.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
        {
            return path + ".scene.json";
        }

        return path;
    }

    private enum PendingFileAction
    {
        None,
        Open,
        New
    }

    private enum PathPromptKind
    {
        Open,
        OpenForce,
        New,
        NewForce,
        SaveAs,
        Export,
        Manifest
    }
}
