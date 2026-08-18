using System.Numerics;
using ImGuiNET;
using SmashingEditor.Core.Scenes;

namespace SmashingEditor.App;

/// <summary>Dockable list of objects in the current world. Select, hide, and rename ids.</summary>
internal sealed class ObjectsPanel
{
    private const string DragPayload = "SMASH_OBJECT";

    private readonly HashSet<string> _collapsedIds = new(StringComparer.Ordinal);
    private string _nameBuffer = string.Empty;
    private string? _renameId;
    private bool _focusName;
    private string? _dragId;

    public bool IsFocused { get; private set; }

    public bool IsHovered { get; private set; }

    public void Draw(EditorSceneState scene, EditorStatus status, ref bool open)
    {
        if (!open)
        {
            IsFocused = false;
            IsHovered = false;
            return;
        }

        ImGui.SetNextWindowSize(new Vector2(220f, 320f), ImGuiCond.FirstUseEver);
        if (!ImGui.Begin(EditorDockSpace.ObjectsWindow, ref open))
        {
            IsFocused = false;
            IsHovered = false;
            ImGui.End();
            return;
        }

        IsFocused = ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows);
        IsHovered = ImGui.IsWindowHovered(ImGuiHoveredFlags.RootAndChildWindows);

        IReadOnlyList<SceneObject> objects = scene.Objects;
        if (objects.Count == 0)
        {
            ImGui.TextDisabled("(empty)");
        }
        else
        {
            if (ImGui.Selectable("(scene)"))
            {
                scene.Select(null);
            }

            AcceptDrop(scene, status, parentId: null);
            if (ImGui.IsItemHovered())
            {
                ImGui.SetTooltip("Drop here to unparent.");
            }

            foreach (SceneObject root in SceneHierarchy.RootsInListOrder(objects))
            {
                DrawNode(scene, status, objects, root, depth: 0);
            }
        }

        Vector2 leftover = ImGui.GetContentRegionAvail();
        if (leftover.Y > 8f)
        {
            ImGui.Dummy(new Vector2(leftover.X, leftover.Y));
            AcceptDrop(scene, status, parentId: null);
        }

        HandleShortcuts(scene, status);
        ImGui.End();
    }

    private void DrawNode(
        EditorSceneState scene,
        EditorStatus status,
        IReadOnlyList<SceneObject> objects,
        SceneObject obj,
        int depth)
    {
        if (depth >= SceneHierarchy.MaxDepth)
        {
            return;
        }

        List<SceneObject> children = SceneHierarchy.DirectChildren(objects, obj.Id);
        float tab = ImGui.GetStyle().IndentSpacing;
        if (depth > 0)
        {
            ImGui.Indent(tab * depth);
        }

        DrawRow(scene, status, obj, hasChildren: children.Count > 0);

        if (depth > 0)
        {
            ImGui.Unindent(tab * depth);
        }

        if (children.Count == 0 || _collapsedIds.Contains(obj.Id))
        {
            return;
        }

        foreach (SceneObject child in children)
        {
            DrawNode(scene, status, objects, child, depth + 1);
        }
    }

    private void DrawRow(EditorSceneState scene, EditorStatus status, SceneObject obj, bool hasChildren)
    {
        bool renaming = string.Equals(_renameId, obj.Id, StringComparison.Ordinal);
        ImGui.PushID(obj.Id);

        float arrow = ImGui.GetFrameHeight();
        if (hasChildren)
        {
            bool expanded = !_collapsedIds.Contains(obj.Id);
            if (ImGui.ArrowButton("##exp", expanded ? ImGuiDir.Down : ImGuiDir.Right))
            {
                if (expanded)
                {
                    _collapsedIds.Add(obj.Id);
                }
                else
                {
                    _collapsedIds.Remove(obj.Id);
                }
            }

            if (ImGui.IsItemHovered())
            {
                ImGui.SetTooltip(expanded ? "Collapse" : "Expand");
            }
        }
        else
        {
            ImGui.Dummy(new Vector2(arrow, arrow));
        }

        ImGui.SameLine();

        bool visible = obj.Render.Visible;
        if (ImGui.Checkbox("##vis", ref visible) && visible != obj.Render.Visible)
        {
            scene.TrySetVisible(obj.Id, visible);
        }

        if (ImGui.IsItemHovered())
        {
            ImGui.SetTooltip(visible ? "Hide" : "Show");
        }

        ImGui.SameLine();

        if (renaming)
        {
            DrawInlineRename(scene, status, obj.Id);
            ImGui.PopID();
            return;
        }

        bool selected = scene.IsSelected(obj.Id);
        string label = SceneCameras.IsMain(obj) ? $"{obj.Id}  (main)" : obj.Id;
        if (ImGui.Selectable(label, selected, ImGuiSelectableFlags.AllowDoubleClick))
        {
            ApplyClick(scene, obj.Id);
        }

        if (ImGui.IsItemHovered() && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left))
        {
            BeginRename(obj.Id);
        }

        OfferDrag(obj.Id);
        AcceptDrop(scene, status, obj.Id);

        ImGui.PopID();
    }

    private void ApplyClick(EditorSceneState scene, string id)
    {
        ImGuiIOPtr io = ImGui.GetIO();
        if (io.KeyCtrl)
        {
            scene.ToggleSelection(id);
            return;
        }

        if (io.KeyShift)
        {
            scene.AddToSelection(id);
            return;
        }

        scene.Select(id);
    }

    private void OfferDrag(string id)
    {
        if (!ImGui.BeginDragDropSource())
        {
            return;
        }

        _dragId = id;
        unsafe
        {
            int dummy = 1;
            ImGui.SetDragDropPayload(DragPayload, (IntPtr)(&dummy), sizeof(int));
        }

        ImGui.TextUnformatted(id);
        ImGui.EndDragDropSource();
    }

    private unsafe void AcceptDrop(EditorSceneState scene, EditorStatus status, string? parentId)
    {
        if (!ImGui.BeginDragDropTarget())
        {
            return;
        }

        ImGuiPayloadPtr payload = ImGui.AcceptDragDropPayload(DragPayload);
        if (payload.NativePtr != null && _dragId is string childId)
        {
            if (scene.TrySetObjectParent(childId, parentId))
            {
                status.Message = parentId is null ? $"unparented {childId}" : $"{childId} → {parentId}";
            }
            else
            {
                status.Message = "parent: would cycle, is self, or target is missing";
            }
        }

        ImGui.EndDragDropTarget();
    }

    private void HandleShortcuts(EditorSceneState scene, EditorStatus status)
    {
        if (!IsFocused
            || _renameId is not null
            || ImGui.GetIO().WantTextInput)
        {
            return;
        }

        if (ImGui.IsKeyPressed(ImGuiKey.Delete, repeat: false) && scene.SelectionCount > 0)
        {
            scene.RemoveSelected();
            status.Message = "deleted";
        }

        if (ImGui.IsKeyPressed(ImGuiKey.F2, repeat: false) && scene.SelectedId is string id)
        {
            BeginRename(id);
        }
    }

    private void BeginRename(string id)
    {
        _renameId = id;
        _nameBuffer = id;
        _focusName = true;
    }

    private void DrawInlineRename(EditorSceneState scene, EditorStatus status, string id)
    {
        if (_focusName)
        {
            ImGui.SetKeyboardFocusHere();
            _focusName = false;
        }

        ImGui.SetNextItemWidth(MathF.Max(80f, ImGui.GetContentRegionAvail().X));
        bool submitted = ImGui.InputText(
            "##obj-rename",
            ref _nameBuffer,
            128,
            ImGuiInputTextFlags.EnterReturnsTrue | ImGuiInputTextFlags.AutoSelectAll);
        if (ImGui.IsKeyPressed(ImGuiKey.Escape, repeat: false))
        {
            _renameId = null;
            return;
        }

        if (!submitted && !ImGui.IsItemDeactivatedAfterEdit())
        {
            return;
        }

        if (scene.TryRenameObject(id, _nameBuffer))
        {
            status.Message = $"id {_nameBuffer.Trim()}";
            _renameId = null;
            return;
        }

        status.Message = "rename: empty, duplicate, or invalid id";
        _focusName = true;
    }
}
