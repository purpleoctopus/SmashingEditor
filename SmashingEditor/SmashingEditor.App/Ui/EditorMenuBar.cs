using System.Numerics;
using ImGuiNET;
using SmashingEditor.Assets;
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
    private Func<Vector3Data> ImportPlacement { get; set; } = () => Vector3Data.Zero;
    private AssetKind _importKind;
    private string _importSource = string.Empty;
    private AssetStagePlan? _importPlan;
    private ProjectProfile? _importProfile;
    private bool _openMgcbPopup;
    private string _mgcbPreview = string.Empty;
    private readonly HashSet<string> _mgcbConfirmed = new(StringComparer.OrdinalIgnoreCase);
    private Task<ContentBuildResult>? _contentBuild;

    public float Height { get; private set; }

    public bool DialogOpen => _dialog is not null && !_dialog.IsCompleted;

    public TranslateGizmo? Gizmo { get; set; }

    public void Bind(
        EditorSceneState scene,
        EditorCamera camera,
        EditorSettings settings,
        ManifestSession manifest,
        EditorStatus status,
        Action rebuildGrid,
        Action toggleCamera,
        Func<Vector3Data>? importPlacement = null,
        Action? assetsChanged = null,
        Action? quit = null)
    {
        Scene = scene;
        Camera = camera;
        Settings = settings;
        Manifest = manifest;
        Status = status;
        RebuildGrid = rebuildGrid;
        ToggleCamera = toggleCamera;
        if (importPlacement is not null)
        {
            ImportPlacement = importPlacement;
        }

        if (assetsChanged is not null)
        {
            AssetsChanged = assetsChanged;
        }

        if (quit is not null)
        {
            Quit = quit;
        }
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

    private Action Quit { get; set; } = null!;

    private Action RebuildGrid { get; set; } = null!;

    private Action ToggleCamera { get; set; } = null!;

    private Action? AssetsChanged { get; set; }

    public void Draw(
        EditorSceneState scene,
        EditorCamera camera,
        EditorSettings settings,
        ManifestSession manifest,
        EditorStatus status,
        Action quit,
        Action rebuildGrid,
        Action toggleCamera,
        Func<SceneObjectKind, MeshShape, string> place,
        Func<SceneLightKind, string> placeLight,
        Func<Vector3Data> importPlacement,
        Action assetsChanged)
    {
        Bind(scene, camera, settings, manifest, status, rebuildGrid, toggleCamera, importPlacement, assetsChanged);
        Quit = quit;
        PollDialog();
        PollContentBuild();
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

        DrawFileMenu();
        DrawEditMenu();
        DrawObjectMenu(place, placeLight);
        DrawViewMenu();
        DrawSettingsMenu();

        ImGui.EndMainMenuBar();
        DrawPopups();
    }

    private void DrawFileMenu()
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

        if (ImGui.MenuItem("Attach MGCB..."))
        {
            BeginAttachMgcb();
        }

        ProjectProfile? profile = CurrentProfile();
        bool attached = profile?.ResolvedContentProject is not null;
        if (ImGui.MenuItem("Detach MGCB", enabled: attached))
        {
            Status.Message = ProjectProfileStore.DetachContentProject(Scene.FilePath, Scene.Project?.ProjectPath);
        }
        else if (!attached && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
        {
            ImGui.SetTooltip("No content project attached.");
        }

        if (attached && profile!.ContentProject is string attachedPath)
        {
            ImGui.TextDisabled(attachedPath);
        }

        bool building = _contentBuild is not null && !_contentBuild.IsCompleted;
        if (ImGui.MenuItem("Build Content...", enabled: !building && attached))
        {
            BeginContentBuild();
        }
        else if (!attached && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
        {
            ImGui.SetTooltip("Attach a Content.mgcb first.");
        }

        ImGui.Separator();

        if (ImGui.MenuItem("Quit"))
        {
            RequestQuit();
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

        if (ImGui.MenuItem("Cut", "Ctrl+X", selected: false, enabled: Scene.SelectionCount > 0))
        {
            Scene.CopySelected();
            Scene.RemoveSelected();
        }

        if (ImGui.MenuItem("Copy", "Ctrl+C", selected: false, enabled: Scene.SelectionCount > 0))
        {
            Scene.CopySelected();
        }

        if (ImGui.MenuItem("Paste", "Ctrl+V", selected: false, enabled: Scene.HasClipboard))
        {
            Scene.PasteClipboard();
        }

        if (ImGui.MenuItem("Duplicate", "Ctrl+D", selected: false, enabled: Scene.SelectionCount > 0))
        {
            Scene.DuplicateSelected();
        }

        if (ImGui.MenuItem("Select All", "Ctrl+A", selected: false, enabled: Scene.Objects.Count > 0))
        {
            Scene.SelectAll();
        }

        ImGui.Separator();

        if (ImGui.MenuItem("Delete", "Del", selected: false, enabled: Scene.SelectionCount > 0))
        {
            Scene.RemoveSelected();
        }

        if (Gizmo is TranslateGizmo gizmo)
        {
            ImGui.Separator();
            if (ImGui.MenuItem("Translate", "W", gizmo.Mode == GizmoMode.Translate))
            {
                gizmo.Mode = GizmoMode.Translate;
                gizmo.EndDrag();
            }

            if (ImGui.MenuItem("Rotate", "E", gizmo.Mode == GizmoMode.Rotate))
            {
                gizmo.Mode = GizmoMode.Rotate;
                gizmo.EndDrag();
            }

            if (ImGui.MenuItem("Scale", "R", gizmo.Mode == GizmoMode.Scale))
            {
                gizmo.Mode = GizmoMode.Scale;
                gizmo.EndDrag();
            }
        }

        ImGui.EndMenu();
    }

    private void DrawObjectMenu(Func<SceneObjectKind, MeshShape, string> place, Func<SceneLightKind, string> placeLight)
    {
        if (!ImGui.BeginMenu("Object"))
        {
            return;
        }

        if (ImGui.BeginMenu("Add Primitive"))
        {
            if (ImGui.MenuItem("Cube"))
            {
                Status.Message = place(SceneObjectKind.Mesh, MeshShape.Cube);
            }

            if (ImGui.MenuItem("Sphere"))
            {
                Status.Message = place(SceneObjectKind.Mesh, MeshShape.Sphere);
            }

            ImGui.EndMenu();
        }

        if (ImGui.MenuItem("Add Sprite"))
        {
            Status.Message = place(SceneObjectKind.Sprite, MeshShape.Cube);
        }

        if (ImGui.MenuItem("Add Camera"))
        {
            Status.Message = place(SceneObjectKind.Camera, MeshShape.Cube);
        }

        if (ImGui.BeginMenu("Add Light"))
        {
            if (ImGui.MenuItem("Directional"))
            {
                Status.Message = placeLight(SceneLightKind.Directional);
            }

            if (ImGui.MenuItem("Point"))
            {
                Status.Message = placeLight(SceneLightKind.Point);
            }

            if (ImGui.MenuItem("Spot"))
            {
                Status.Message = placeLight(SceneLightKind.Spot);
            }

            ImGui.EndMenu();
        }

        if (ImGui.MenuItem("Parent", enabled: Scene.SelectionCount >= 2))
        {
            Status.Message = Scene.TryParentSelectionToPrimary()
                ? $"parent {Scene.SelectedId}"
                : "parent: would cycle";
        }

        if (ImGui.MenuItem("Unparent", enabled: Scene.SelectionCount > 0))
        {
            Status.Message = Scene.TryUnparentSelected() ? "unparented" : "nothing parented";
        }

        ImGui.Separator();

        if (ImGui.MenuItem("Import Mesh..."))
        {
            BeginImport(AssetKind.Model);
        }

        if (ImGui.MenuItem("Import Sprite..."))
        {
            BeginImport(AssetKind.Sprite);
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

        SceneObject? mainCamera = SceneCameras.FindMain(Scene.Objects);
        bool throughMain = Camera.UsingPreset
            && mainCamera is not null
            && string.Equals(Camera.PresetObjectId, mainCamera.Id, StringComparison.Ordinal);
        if (ImGui.MenuItem("Main Camera", "V", throughMain, enabled: mainCamera is not null))
        {
            Status.Message = LookThrough(mainCamera!);
        }

        if (ImGui.BeginMenu("Cameras"))
        {
            bool any = false;
            for (int i = 0; i < Scene.Objects.Count; i++)
            {
                SceneObject obj = Scene.Objects[i];
                if (!SceneCameras.IsCamera(obj) || SceneCameras.IsMain(obj))
                {
                    continue;
                }

                any = true;
                bool active = Camera.UsingPreset && string.Equals(Camera.PresetObjectId, obj.Id, StringComparison.Ordinal);
                if (ImGui.MenuItem(obj.Id, string.Empty, active))
                {
                    Status.Message = LookThrough(obj);
                }
            }

            if (!any)
            {
                ImGui.MenuItem("(no extra cameras)", string.Empty, selected: false, enabled: false);
            }

            ImGui.EndMenu();
        }

        ImGui.Separator();

        bool inspector = Settings.ShowInspector;
        if (ImGui.MenuItem("Inspector", string.Empty, ref inspector))
        {
            Settings.ShowInspector = inspector;
        }

        bool assets = Settings.ShowAssets;
        if (ImGui.MenuItem("Assets", string.Empty, ref assets))
        {
            Settings.ShowAssets = assets;
        }

        bool worlds = Settings.ShowWorlds;
        if (ImGui.MenuItem("Worlds", string.Empty, ref worlds))
        {
            Settings.ShowWorlds = worlds;
        }

        bool objects = Settings.ShowObjects;
        if (ImGui.MenuItem("Objects", string.Empty, ref objects))
        {
            Settings.ShowObjects = objects;
        }

        ImGui.Separator();

        if (ImGui.MenuItem("Capture View to Camera"))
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

    private string LookThrough(SceneObject camera)
    {
        return Camera.TryEnterWorldView(
            ObjectTransform.AuthoredWorldMatrix(camera, Scene.Objects),
            ObjectTransform.WorldCameraFov(camera),
            camera.Id)
            ? $"camera {camera.Id}"
            : "could not look through camera";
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

        bool renderLights = Settings.RenderLights;
        if (ImGui.Checkbox("Render lights", ref renderLights))
        {
            Settings.RenderLights = renderLights;
            Status.Message = renderLights ? "render lights on" : "render lights off";
        }

        int resolutionIndex = Array.IndexOf(SceneShadows.Resolutions, SceneShadows.DefaultMapSize);
        for (int i = 0; i < SceneShadows.Resolutions.Length; i++)
        {
            if (SceneShadows.Resolutions[i] == Settings.ShadowResolution)
            {
                resolutionIndex = i;
                break;
            }
        }

        string[] resolutionLabels = ["1024 (Low)", "2048 (Medium)", "4096 (High)", "8192 (Very High)"];
        if (ImGui.Combo("Shadow resolution", ref resolutionIndex, resolutionLabels, resolutionLabels.Length))
        {
            Settings.ShadowResolution = SceneShadows.Resolutions[resolutionIndex];
            Status.Message = $"shadow resolution {Settings.ShadowResolution}";
        }

        if (ImGui.IsItemHovered())
        {
            ImGui.SetTooltip(
                "Point cubemap faces are atlas/4. Below Very High the GPU atlas is bumped (Low×4, High→8192) so long umbrae jump less.");
        }

        float strength = Settings.ShadowStrength;
        if (ImGui.SliderFloat("Shadow strength", ref strength, 0f, 1f))
        {
            Settings.ShadowStrength = Math.Clamp(strength, 0f, 1f);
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
        DrawMgcbConfirmPopup();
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
        if (ImGui.Button("Cancel") || !open)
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

    public void RequestQuit()
    {
        if (_pending == PendingFileAction.Quit)
        {
            _openUnsavedPopup = true;
            return;
        }

        _pending = PendingFileAction.Quit;
        if (Scene is null || Scene.HasUnsavedChanges)
        {
            _openUnsavedPopup = true;
            return;
        }

        ContinuePending(force: false);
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
        else if (pending == PendingFileAction.Quit)
        {
            Quit?.Invoke();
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

    private void BeginAttachMgcb()
    {
        if (WorldFileCommands.NeedsProjectFolder(Scene))
        {
            Status.Message = "attach mgcb: save the project first";
            return;
        }

        ProjectProfile? profile = CurrentProfile();
        string? start = profile?.ResolvedContentProject is string attached
            ? Path.GetDirectoryName(attached)
            : profile?.ProfileDirectory;
        start ??= Settings.LastOpenedFolder;
        BeginDialog(
            NativePathDialog.OpenFileAsync("Attach Content.mgcb", start, "Content project | *.mgcb"),
            pick =>
            {
                if (pick.Result == NativeDialogResult.Picked)
                {
                    Status.Message = ProjectProfileStore.AttachContentProject(
                        Scene.FilePath,
                        Scene.Project?.ProjectPath,
                        pick.Path);
                    return;
                }

                if (pick.Result == NativeDialogResult.Unavailable)
                {
                    PromptPath(PathPromptKind.AttachMgcb, force: false);
                    if (start is not null)
                    {
                        _pathBuffer = start;
                    }
                }
            });
    }

    private ProjectProfile? CurrentProfile() =>
        WorldFileCommands.NeedsProjectFolder(Scene)
            ? null
            : ProjectProfileStore.LoadBeside(Scene.FilePath, Scene.Project?.ProjectPath, out _);

    public void RequestImportDrop(string[] files)
    {
        if (Scene is null || DialogOpen || _openMgcbPopup)
        {
            return;
        }

        if (files.Length != 1)
        {
            Status.Message = "import: drop one file at a time";
            return;
        }

        ProjectProfile? profile = AssetImportCommands.TryLoadProfile(Scene, out string message);
        if (profile is null)
        {
            Status.Message = message;
            return;
        }

        AssetKind? kind = AssetClassifier.Classify(files[0], profile);
        if (kind is null)
        {
            Status.Message = $"import: unsupported extension '{Path.GetExtension(files[0])}'";
            return;
        }

        _importKind = kind.Value;
        _importProfile = profile;
        OnImportSource(files[0]);
    }

    private void BeginImport(AssetKind kind)
    {
        ProjectProfile? profile = AssetImportCommands.TryLoadProfile(Scene, out string message);
        if (profile is null)
        {
            Status.Message = message;
            return;
        }

        _importKind = kind;
        _importProfile = profile;
        string title = kind == AssetKind.Model ? "Import mesh" : "Import sprite";
        BeginDialog(
            NativePathDialog.OpenFileAsync(title, Settings.LastOpenedFolder, AssetImportCommands.Filter(profile, kind)),
            pick =>
            {
                if (pick.Result == NativeDialogResult.Picked)
                {
                    OnImportSource(pick.Path);
                    return;
                }

                if (pick.Result == NativeDialogResult.Unavailable)
                {
                    PromptPath(kind == AssetKind.Model ? PathPromptKind.ImportMesh : PathPromptKind.ImportSprite, force: false);
                }
            });
    }

    private void OnImportSource(string sourcePath)
    {
        if (_importProfile is null)
        {
            return;
        }

        _importSource = sourcePath;
        ContinueImport(destinationDirectory: null);
    }

    private void ContinueImport(string? destinationDirectory)
    {
        if (_importProfile is null)
        {
            return;
        }

        AssetImportOutcome planned = AssetImportCommands.Plan(
            _importSource,
            destinationDirectory,
            _importKind,
            _importProfile);
        if (planned.Plan is null)
        {
            Status.Message = planned.Message;
            return;
        }

        _importPlan = planned.Plan;
        if (AssetImportCommands.NeedsMgcbConfirm(planned.Plan, _importProfile, _mgcbConfirmed))
        {
            _mgcbPreview = AssetImportCommands.PreviewMgcbBlock(planned.Plan, _importProfile, out _);
            _openMgcbPopup = true;
            return;
        }

        FinishImport(writeContentProject: _importProfile.ResolvedContentProject is not null);
    }

    private void FinishImport(bool writeContentProject)
    {
        if (_importPlan is null || _importProfile is null)
        {
            return;
        }

        AssetImportOutcome result = AssetImportCommands.Execute(
            _importPlan,
            Scene,
            ImportPlacement(),
            _importProfile,
            writeContentProject);
        Status.Message = result.Message;
        _importPlan = null;
        _importSource = string.Empty;
        AssetsChanged?.Invoke();
    }

    private void DrawMgcbConfirmPopup()
    {
        if (_openMgcbPopup)
        {
            ImGui.OpenPopup("Register in Content.mgcb");
            _openMgcbPopup = false;
        }

        bool open = true;
        if (!ImGui.BeginPopupModal("Register in Content.mgcb", ref open, ImGuiWindowFlags.AlwaysAutoResize))
        {
            return;
        }

        ImGui.TextUnformatted("Add this block to the content project?");
        ImGui.Spacing();
        ImGui.TextUnformatted(_mgcbPreview.Trim());
        ImGui.Spacing();
        if (ImGui.Button("Register"))
        {
            if (_importProfile?.ResolvedContentProject is string mgcb)
            {
                _mgcbConfirmed.Add(Path.GetFullPath(mgcb));
            }

            ImGui.CloseCurrentPopup();
            FinishImport(writeContentProject: true);
        }

        ImGui.SameLine();
        if (ImGui.Button("Skip"))
        {
            ImGui.CloseCurrentPopup();
            FinishImport(writeContentProject: false);
        }

        ImGui.SameLine();
        if (ImGui.Button("Cancel"))
        {
            _importPlan = null;
            _importSource = string.Empty;
            ImGui.CloseCurrentPopup();
        }

        ImGui.EndPopup();
    }

    private void BeginContentBuild()
    {
        if (_contentBuild is not null)
        {
            return;
        }

        ProjectProfile? profile = AssetImportCommands.TryLoadProfile(Scene, out string message);
        if (profile is null)
        {
            Status.Message = message;
            return;
        }

        string? mgcb = profile.ResolvedContentProject;
        if (mgcb is null)
        {
            Status.Message = "build content: set contentProject in editor.profile.json";
            return;
        }

        string? missing = ContentBuildCommands.MissingToolMessage(mgcb);
        if (missing is not null)
        {
            Status.Message = missing;
            return;
        }

        Status.Message = "building content…";
        _contentBuild = ContentBuildCommands.RunAsync(mgcb);
    }

    private void PollContentBuild()
    {
        if (_contentBuild is not { IsCompleted: true } task)
        {
            return;
        }

        _contentBuild = null;
        ContentBuildResult result = task.IsFaulted
            ? new ContentBuildResult
            {
                ExitCode = 1,
                Output = task.Exception?.GetBaseException().Message ?? "faulted",
                Summary = "build content failed"
            }
            : task.GetAwaiter().GetResult();
        Status.Message = result.Summary;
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
        if (DialogOpen)
        {
            DrawFullScreenBlocker("Complete the dialog");
        }
    }

    public void DrawFullScreenBlocker(string message)
    {
        ImGuiIOPtr io = ImGui.GetIO();
        ImGui.SetNextWindowPos(Vector2.Zero);
        ImGui.SetNextWindowSize(io.DisplaySize);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);
        ImGui.PushStyleColor(ImGuiCol.WindowBg, new Vector4(0.04f, 0.04f, 0.07f, 0.72f));
        ImGui.Begin(
            "##full-screen-block",
            ImGuiWindowFlags.NoTitleBar
            | ImGuiWindowFlags.NoResize
            | ImGuiWindowFlags.NoMove
            | ImGuiWindowFlags.NoScrollbar
            | ImGuiWindowFlags.NoScrollWithMouse
            | ImGuiWindowFlags.NoCollapse
            | ImGuiWindowFlags.NoSavedSettings
            | ImGuiWindowFlags.NoNav);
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
            PathPromptKind.AttachMgcb => ProjectProfileStore.AttachContentProject(
                Scene.FilePath,
                Scene.Project?.ProjectPath,
                path),
            PathPromptKind.ImportMesh => ApplyImportSource(path),
            PathPromptKind.ImportSprite => ApplyImportSource(path),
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
        PathPromptKind.AttachMgcb => "Content.mgcb path",
        PathPromptKind.ImportMesh => "Mesh file (.gltf / .glb / .obj)",
        PathPromptKind.ImportSprite => "Sprite file (.png / .jpg)",
        _ => "Path"
    };

    private string ApplyImportSource(string path)
    {
        OnImportSource(path);
        return Status.Message ?? string.Empty;
    }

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
        New,
        Quit
    }

    private enum PathPromptKind
    {
        Open,
        OpenForce,
        New,
        NewForce,
        SaveAs,
        Export,
        Manifest,
        AttachMgcb,
        ImportMesh,
        ImportSprite
    }
}
