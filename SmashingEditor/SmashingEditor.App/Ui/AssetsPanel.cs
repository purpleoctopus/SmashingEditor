using System.Numerics;
using ImGuiNET;
using SmashingEditor.Assets;

namespace SmashingEditor.App;

/// <summary>Dockable tree of the project <c>assetRoot</c>. Create, rename, delete, and move; does not write the world file.</summary>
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
    private bool _focusName;
    private string? _dragRelative;
    private bool _dragIsDirectory;

    public void Invalidate() => _dirty = true;

    public void Draw(EditorSceneState scene, EditorStatus status, ref bool open)
    {
        if (!open)
        {
            return;
        }

        ImGui.SetNextWindowSize(new Vector2(640f, 220f), ImGuiCond.FirstUseEver);
        if (!ImGui.Begin(EditorDockSpace.AssetsWindow, ref open))
        {
            ImGui.End();
            return;
        }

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
            AcceptDrop(assetRoot, destinationFolder: string.Empty, status);
            OfferContextMenu(assetRoot, relative: null, isDirectory: true);
        }
        else
        {
            foreach (AssetBrowserNode child in _root.Children)
            {
                DrawNode(child, assetRoot, status);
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

        AcceptDrop(assetRoot, destinationFolder: string.Empty, status);
        OfferContextMenu(assetRoot, relative: null, isDirectory: true);

        DrawNamePopup(assetRoot, status);
        DrawDeletePopup(assetRoot, status);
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

    private void DrawNode(AssetBrowserNode node, string? assetRoot, EditorStatus status)
    {
        ImGuiTreeNodeFlags flags = ImGuiTreeNodeFlags.SpanAvailWidth | ImGuiTreeNodeFlags.OpenOnArrow;
        if (!node.IsDirectory)
        {
            flags |= ImGuiTreeNodeFlags.Leaf | ImGuiTreeNodeFlags.NoTreePushOnOpen;
        }

        if (IsSelected(node))
        {
            flags |= ImGuiTreeNodeFlags.Selected;
        }

        bool opened = ImGui.TreeNodeEx(node.RelativePath, flags, node.Name);
        if (ImGui.IsItemClicked() || ImGui.IsItemClicked(ImGuiMouseButton.Right))
        {
            Select(node.RelativePath, node.IsDirectory);
        }

        OfferDrag(node);
        string dropFolder = node.IsDirectory
            ? node.RelativePath
            : AssetBrowser.ParentDirectory(node.RelativePath, isDirectory: false);
        AcceptDrop(assetRoot, dropFolder, status);
        OfferContextMenu(assetRoot, node.RelativePath, node.IsDirectory);

        if (node.IsDirectory && opened)
        {
            foreach (AssetBrowserNode child in node.Children)
            {
                DrawNode(child, assetRoot, status);
            }

            ImGui.TreePop();
        }
    }

    private void OfferContextMenu(string? assetRoot, string? relative, bool isDirectory)
    {
        if (!ImGui.BeginPopupContextItem())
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
            BeginNameAction(NameAction.Rename, createParent, relative, isDirectory, Path.GetFileName(relative!.Replace('\\', '/')));
        }

        if (ImGui.MenuItem("Delete"))
        {
            _actionRelative = relative;
            _actionIsDirectory = isDirectory;
            _openDeletePopup = true;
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

    private unsafe void AcceptDrop(string? assetRoot, string destinationFolder, EditorStatus status)
    {
        if (!ImGui.BeginDragDropTarget())
        {
            return;
        }

        ImGuiPayloadPtr payload = ImGui.AcceptDragDropPayload(DragPayload);
        if (payload.NativePtr != null && _dragRelative is not null)
        {
            TryMoveDropped(assetRoot, destinationFolder, status);
        }

        ImGui.EndDragDropTarget();
    }

    private void TryMoveDropped(string? assetRoot, string destinationFolder, EditorStatus status)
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

        status.Message = $"moved {source} → {destination}";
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

    private void DrawNamePopup(string? assetRoot, EditorStatus status)
    {
        if (_openNamePopup)
        {
            ImGui.OpenPopup("Asset name");
            _openNamePopup = false;
        }

        bool popupOpen = true;
        if (!ImGui.BeginPopupModal("Asset name", ref popupOpen, ImGuiWindowFlags.AlwaysAutoResize))
        {
            if (!popupOpen)
            {
                _nameAction = NameAction.None;
            }

            return;
        }

        if (_focusName)
        {
            ImGui.SetKeyboardFocusHere();
            _focusName = false;
        }

        string label = _nameAction switch
        {
            NameAction.CreateFolder => "Folder name",
            NameAction.CreateFile => "File name",
            _ => "Name"
        };
        bool submitted = ImGui.InputText(label, ref _nameBuffer, 128, ImGuiInputTextFlags.EnterReturnsTrue);
        string confirm = _nameAction == NameAction.Rename ? "Rename" : "Create";
        if ((ImGui.Button(confirm) || submitted) && _nameAction != NameAction.None)
        {
            if (TryApplyNameAction(assetRoot, status))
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

    private bool TryApplyNameAction(string? assetRoot, EditorStatus status)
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
                return false;
            }

            _nameAction = NameAction.None;
            status.Message = string.Equals(_actionRelative, renamed, StringComparison.OrdinalIgnoreCase)
                ? $"renamed {renamed}"
                : $"renamed {_actionRelative} → {renamed}";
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
            if (!popupOpen)
            {
                _actionRelative = null;
            }

            return;
        }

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

    private enum NameAction
    {
        None,
        CreateFolder,
        CreateFile,
        Rename
    }
}
