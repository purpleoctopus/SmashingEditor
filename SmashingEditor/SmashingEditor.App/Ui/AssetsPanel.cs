using System.Numerics;
using ImGuiNET;
using SmashingEditor.Assets;

namespace SmashingEditor.App;

/// <summary>Dockable tree of the project <c>assetRoot</c>. Create, rename, delete, and move. Move/rename retarget scene asset strings; the world file is not written until save.</summary>
internal sealed class AssetsPanel
{
    private const string DragPayload = "SMASH_ASSET";

    private AssetBrowserNode? _root;
    private string? _listedRoot;
    private string _explain = string.Empty;
    private bool _dirty = true;
    private string? _selectedRelative;
    private bool _selectedIsDirectory = true;
    private string _nameBuffer = string.Empty;
    private NameAction _nameAction;
    private string _createParent = string.Empty;
    private string? _actionRelative;
    private bool _actionIsDirectory;
    private bool _openNamePopup;
    private bool _openDeletePopup;
    private bool _namePopupShown;
    private bool _deletePopupShown;
    private bool _focusName;
    private string? _dragRelative;
    private bool _dragIsDirectory;

    public bool IsFocused { get; private set; }

    public bool IsHovered { get; private set; }

    public string? ViewportDropFile { get; private set; }

    public void Invalidate() => _dirty = true;

    public void Draw(EditorSceneState scene, EditorStatus status, ref bool open)
    {
        if (!open)
        {
            IsFocused = false;
            IsHovered = false;
            ViewportDropFile = null;
            return;
        }

        ImGui.SetNextWindowSize(new Vector2(640f, 220f), ImGuiCond.FirstUseEver);
        if (!ImGui.Begin(EditorDockSpace.AssetsWindow, ref open))
        {
            IsFocused = false;
            IsHovered = false;
            ViewportDropFile = null;
            ImGui.End();
            return;
        }

        IsFocused = ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows);
        IsHovered = ImGui.IsWindowHovered(ImGuiHoveredFlags.RootAndChildWindows);

        ProjectProfile? profile = ProjectProfileStore.LoadBeside(
            scene.FilePath,
            scene.Project?.ProjectPath,
            out string profileMessage);
        string? assetRoot = profile?.ResolvedAssetRoot;
        RefreshIfNeeded(assetRoot, profile is null ? profileMessage : null);

        if (_root is null)
        {
            ImGui.TextWrapped(_explain);
        }
        else if (_root.Children.Count == 0)
        {
            ImGui.TextDisabled("(empty)");
            AcceptDrop(scene, assetRoot, destinationFolder: string.Empty, status);
        }
        else
        {
            foreach (AssetBrowserNode child in _root.Children)
            {
                DrawNode(child, scene, assetRoot, status);
            }
        }

        Vector2 rest = ImGui.GetContentRegionAvail();
        if (rest.Y < 8f)
        {
            rest.Y = 8f;
        }

        ImGui.InvisibleButton("##asset-root-drop", new Vector2(MathF.Max(1f, rest.X), rest.Y));
        if (ImGui.IsItemClicked())
        {
            Select(relative: null, isDirectory: true);
        }

        AcceptDrop(scene, assetRoot, destinationFolder: string.Empty, status);
        OfferContextMenu(assetRoot, relative: null, isDirectory: true, popupId: "##asset-empty");

        HandleShortcuts(assetRoot);
        DrawNamePopup(scene, assetRoot, status);
        DrawDeletePopup(assetRoot, status);
        ViewportDropFile = !IsHovered
            && !_dragIsDirectory
            && _dragRelative is not null
            && ImGui.IsMouseReleased(ImGuiMouseButton.Left)
                ? _dragRelative
                : null;
        if (!ImGui.IsMouseDown(ImGuiMouseButton.Left))
        {
            _dragRelative = null;
            _dragIsDirectory = false;
        }

        ImGui.End();
    }

    private void RefreshIfNeeded(string? assetRoot, string? missingProfileMessage)
    {
        string? listed = assetRoot is null ? null : Path.GetFullPath(assetRoot);
        if (!_dirty && string.Equals(listed, _listedRoot, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _dirty = false;
        _listedRoot = listed;
        if (listed is null)
        {
            _root = null;
            _explain = string.IsNullOrEmpty(missingProfileMessage)
                ? "No project profile — open a world project to browse assets."
                : missingProfileMessage;
            Select(relative: null, isDirectory: true);
            return;
        }

        if (!AssetBrowser.TryList(listed, out _root, out _explain))
        {
            _root = null;
        }
    }

    private void DrawNode(AssetBrowserNode node, EditorSceneState scene, string? assetRoot, EditorStatus status)
    {
        bool renaming = _nameAction == NameAction.Rename
            && string.Equals(node.RelativePath, _actionRelative, StringComparison.OrdinalIgnoreCase);

        ImGuiTreeNodeFlags flags = ImGuiTreeNodeFlags.OpenOnArrow;
        if (!renaming)
        {
            flags |= ImGuiTreeNodeFlags.SpanAvailWidth;
        }

        if (!node.IsDirectory)
        {
            flags |= ImGuiTreeNodeFlags.Leaf | ImGuiTreeNodeFlags.NoTreePushOnOpen;
        }

        if (IsSelected(node))
        {
            flags |= ImGuiTreeNodeFlags.Selected;
        }

        if (renaming)
        {
            ImGui.SetNextItemAllowOverlap();
        }

        bool opened = ImGui.TreeNodeEx(node.RelativePath, flags, renaming ? string.Empty : node.Name);
        if (ImGui.IsItemClicked() || ImGui.IsItemClicked(ImGuiMouseButton.Right))
        {
            Select(node.RelativePath, node.IsDirectory);
        }

        if (!renaming
            && ImGui.IsItemHovered()
            && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left))
        {
            BeginRename(node.RelativePath, node.IsDirectory);
        }

        if (renaming)
        {
            ImGui.SameLine();
            DrawInlineRename(scene, assetRoot, status);
        }
        else
        {
            OfferDrag(node);
            string dropFolder = node.IsDirectory
                ? node.RelativePath
                : AssetBrowser.ParentDirectory(node.RelativePath, isDirectory: false);
            AcceptDrop(scene, assetRoot, dropFolder, status);
            OfferContextMenu(assetRoot, node.RelativePath, node.IsDirectory);
        }

        if (node.IsDirectory && opened)
        {
            foreach (AssetBrowserNode child in node.Children)
            {
                DrawNode(child, scene, assetRoot, status);
            }

            ImGui.TreePop();
        }
    }

    private void OfferContextMenu(string? assetRoot, string? relative, bool isDirectory, string? popupId = null)
    {
        if (!(popupId is null ? ImGui.BeginPopupContextItem() : ImGui.BeginPopupContextItem(popupId)))
        {
            return;
        }

        Select(relative, isDirectory);
        bool canEdit = assetRoot is not null && _root is not null;
        bool onItem = !string.IsNullOrEmpty(relative);
        string createParent = onItem && isDirectory
            ? relative!
            : AssetBrowser.ContainingDirectory(relative);

        ImGui.BeginDisabled(!canEdit);
        if (ImGui.MenuItem("New Folder"))
        {
            BeginNameAction(NameAction.CreateFolder, createParent, relative: null, isDirectory: true, name: string.Empty);
        }

        if (ImGui.MenuItem("New File"))
        {
            BeginNameAction(NameAction.CreateFile, createParent, relative: null, isDirectory: false, name: string.Empty);
        }

        ImGui.EndDisabled();

        ImGui.BeginDisabled(!canEdit || !onItem);
        ImGui.Separator();
        if (ImGui.MenuItem("Rename"))
        {
            BeginRename(relative!, isDirectory);
        }

        if (ImGui.MenuItem("Delete"))
        {
            RequestDelete(relative, isDirectory);
        }

        ImGui.EndDisabled();
        ImGui.EndPopup();
    }

    private void BeginNameAction(NameAction action, string createParent, string? relative, bool isDirectory, string name)
    {
        _nameAction = action;
        _createParent = createParent;
        _actionRelative = relative;
        _actionIsDirectory = isDirectory;
        _nameBuffer = name;
        _openNamePopup = true;
        _focusName = true;
    }

    private void BeginRename(string relative, bool isDirectory)
    {
        _nameAction = NameAction.Rename;
        _createParent = AssetBrowser.ContainingDirectory(relative);
        _actionRelative = relative;
        _actionIsDirectory = isDirectory;
        _nameBuffer = Path.GetFileName(relative.Replace('\\', '/'));
        _openNamePopup = false;
        _focusName = true;
        Select(relative, isDirectory);
    }

    private void RequestDelete(string? relative, bool isDirectory)
    {
        if (string.IsNullOrEmpty(relative))
        {
            return;
        }

        _actionRelative = relative;
        _actionIsDirectory = isDirectory;
        _openDeletePopup = true;
    }

    private void HandleShortcuts(string? assetRoot)
    {
        if (!IsFocused
            || assetRoot is null
            || _root is null
            || _nameAction == NameAction.Rename
            || _deletePopupShown
            || ImGui.GetIO().WantTextInput
            || string.IsNullOrEmpty(_selectedRelative))
        {
            return;
        }

        if (ImGui.IsKeyPressed(ImGuiKey.Delete, repeat: false))
        {
            RequestDelete(_selectedRelative, _selectedIsDirectory);
        }

        if (ImGui.IsKeyPressed(ImGuiKey.F2, repeat: false))
        {
            BeginRename(_selectedRelative, _selectedIsDirectory);
        }
    }

    private void DrawInlineRename(EditorSceneState scene, string? assetRoot, EditorStatus status)
    {
        if (_focusName)
        {
            ImGui.SetKeyboardFocusHere();
            _focusName = false;
        }

        ImGui.SetNextItemWidth(MathF.Max(80f, ImGui.GetContentRegionAvail().X));
        bool submitted = ImGui.InputText(
            "##asset-rename",
            ref _nameBuffer,
            128,
            ImGuiInputTextFlags.EnterReturnsTrue | ImGuiInputTextFlags.AutoSelectAll);
        bool escape = ImGui.IsKeyPressed(ImGuiKey.Escape, repeat: false);
        if (escape)
        {
            _nameAction = NameAction.None;
            return;
        }

        if ((submitted || ImGui.IsItemDeactivatedAfterEdit()) && _nameAction == NameAction.Rename)
        {
            TryApplyNameAction(scene, assetRoot, status);
        }
    }

    private void OfferDrag(AssetBrowserNode node)
    {
        if (!ImGui.BeginDragDropSource())
        {
            return;
        }

        _dragRelative = node.RelativePath;
        _dragIsDirectory = node.IsDirectory;
        SetPayload();
        ImGui.TextUnformatted(node.Name);
        ImGui.EndDragDropSource();
    }

    private unsafe void SetPayload()
    {
        int dummy = 1;
        ImGui.SetDragDropPayload(DragPayload, (IntPtr)(&dummy), sizeof(int));
    }

    private unsafe void AcceptDrop(EditorSceneState scene, string? assetRoot, string destinationFolder, EditorStatus status)
    {
        if (!ImGui.BeginDragDropTarget())
        {
            return;
        }

        ImGuiPayloadPtr payload = ImGui.AcceptDragDropPayload(DragPayload);
        if (payload.NativePtr != null && _dragRelative is not null)
        {
            TryMoveDropped(scene, assetRoot, destinationFolder, status);
        }

        ImGui.EndDragDropTarget();
    }

    private void TryMoveDropped(EditorSceneState scene, string? assetRoot, string destinationFolder, EditorStatus status)
    {
        if (assetRoot is null || _dragRelative is null)
        {
            return;
        }

        string source = _dragRelative;
        bool sourceIsDirectory = _dragIsDirectory;
        _dragRelative = null;
        if (sourceIsDirectory
            && destinationFolder.StartsWith(source, StringComparison.OrdinalIgnoreCase)
            && (destinationFolder.Length == source.Length
                || destinationFolder[source.Length] == '/'))
        {
            status.Message = "move: cannot move a folder into itself";
            return;
        }

        if (!AssetBrowser.TryMove(assetRoot, source, destinationFolder, out string destination, out string error))
        {
            status.Message = error;
            return;
        }

        if (string.Equals(source, destination, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        ReportPathChange(scene, status, source, destination, sourceIsDirectory, "moved");
        Select(destination, sourceIsDirectory);
        Invalidate();
    }

    private bool IsSelected(AssetBrowserNode node) =>
        string.Equals(node.RelativePath, _selectedRelative ?? string.Empty, StringComparison.OrdinalIgnoreCase)
        && node.IsDirectory == _selectedIsDirectory;

    private void Select(string? relative, bool isDirectory)
    {
        _selectedRelative = relative;
        _selectedIsDirectory = isDirectory;
    }

    private void DrawNamePopup(EditorSceneState scene, string? assetRoot, EditorStatus status)
    {
        if (_openNamePopup && _nameAction is NameAction.CreateFolder or NameAction.CreateFile)
        {
            ImGui.OpenPopup("Asset name");
            _openNamePopup = false;
        }

        bool popupOpen = true;
        if (!ImGui.BeginPopupModal("Asset name", ref popupOpen, ImGuiWindowFlags.AlwaysAutoResize))
        {
            if (_namePopupShown)
            {
                _nameAction = NameAction.None;
                _namePopupShown = false;
            }

            return;
        }

        _namePopupShown = true;

        if (_focusName)
        {
            ImGui.SetKeyboardFocusHere();
            _focusName = false;
        }

        string label = _nameAction == NameAction.CreateFile ? "File name" : "Folder name";
        bool submitted = ImGui.InputText(label, ref _nameBuffer, 128, ImGuiInputTextFlags.EnterReturnsTrue);
        if ((ImGui.Button("Create") || submitted) && _nameAction != NameAction.None)
        {
            if (TryApplyNameAction(scene, assetRoot, status))
            {
                ImGui.CloseCurrentPopup();
            }
        }

        ImGui.SameLine();
        if (ImGui.Button("Cancel"))
        {
            _nameAction = NameAction.None;
            ImGui.CloseCurrentPopup();
        }

        ImGui.EndPopup();
    }

    private bool TryApplyNameAction(EditorSceneState scene, string? assetRoot, EditorStatus status)
    {
        NameAction action = _nameAction;
        if (assetRoot is null || action == NameAction.None)
        {
            return false;
        }

        if (action == NameAction.Rename)
        {
            if (_actionRelative is null)
            {
                status.Message = "rename: nothing selected";
                return false;
            }

            if (!AssetBrowser.TryRename(assetRoot, _actionRelative, _nameBuffer, out string renamed, out string renameError))
            {
                status.Message = renameError;
                _focusName = true;
                return false;
            }

            _nameAction = NameAction.None;
            if (string.Equals(_actionRelative, renamed, StringComparison.OrdinalIgnoreCase))
            {
                status.Message = $"renamed {renamed}";
            }
            else
            {
                ReportPathChange(scene, status, _actionRelative, renamed, _actionIsDirectory, "renamed");
            }

            Select(renamed, _actionIsDirectory);
            Invalidate();
            return true;
        }

        bool created = action == NameAction.CreateFolder
            ? AssetBrowser.TryCreateFolder(assetRoot, _createParent, _nameBuffer, out string relative, out string error)
            : AssetBrowser.TryCreateEmptyFile(assetRoot, _createParent, _nameBuffer, out relative, out error);
        if (!created)
        {
            status.Message = error;
            return false;
        }

        _nameAction = NameAction.None;
        status.Message = action == NameAction.CreateFolder ? $"folder {relative}" : $"file {relative}";
        Select(relative, action == NameAction.CreateFolder);
        Invalidate();
        return true;
    }

    private void DrawDeletePopup(string? assetRoot, EditorStatus status)
    {
        if (_openDeletePopup)
        {
            ImGui.OpenPopup("Delete asset");
            _openDeletePopup = false;
        }

        bool popupOpen = true;
        if (!ImGui.BeginPopupModal("Delete asset", ref popupOpen, ImGuiWindowFlags.AlwaysAutoResize))
        {
            if (_deletePopupShown)
            {
                _actionRelative = null;
                _deletePopupShown = false;
            }

            return;
        }

        _deletePopupShown = true;

        string target = _actionRelative ?? string.Empty;
        ImGui.TextUnformatted(_actionIsDirectory
            ? $"Delete folder '{target}' and everything inside?"
            : $"Delete '{target}'?");
        ImGui.Spacing();
        if (ImGui.Button("Delete") && assetRoot is not null && _actionRelative is not null)
        {
            if (AssetBrowser.TryDelete(assetRoot, _actionRelative, out string error))
            {
                status.Message = $"deleted {_actionRelative}";
                ClearSelectionIfRemoved(_actionRelative);
                Invalidate();
            }
            else
            {
                status.Message = error;
            }

            _actionRelative = null;
            ImGui.CloseCurrentPopup();
        }

        ImGui.SameLine();
        if (ImGui.Button("Cancel"))
        {
            _actionRelative = null;
            ImGui.CloseCurrentPopup();
        }

        ImGui.EndPopup();
    }

    private void ClearSelectionIfRemoved(string removed)
    {
        string selected = _selectedRelative ?? string.Empty;
        if (selected.Length == 0)
        {
            return;
        }

        if (string.Equals(selected, removed, StringComparison.OrdinalIgnoreCase)
            || selected.StartsWith(removed + "/", StringComparison.OrdinalIgnoreCase))
        {
            Select(relative: null, isDirectory: true);
        }
    }

    private static void ReportPathChange(
        EditorSceneState scene,
        EditorStatus status,
        string source,
        string destination,
        bool isDirectory,
        string verb)
    {
        int refs = scene.RetargetAssets(source, destination, isDirectory);
        status.Message = refs == 0
            ? $"{verb} {source} → {destination}"
            : $"{verb} {source} → {destination} ({refs} asset ref{(refs == 1 ? "" : "s")})";
    }

    private enum NameAction
    {
        None,
        CreateFolder,
        CreateFile,
        Rename
    }
}
