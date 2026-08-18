using System.Numerics;
using ImGuiNET;
using SmashingEditor.Core.Scenes;

namespace SmashingEditor.App;

/// <summary>Dockable list of objects in the current world. Select, hide, and rename ids.</summary>
internal sealed class ObjectsPanel
{
    private string _nameBuffer = string.Empty;
    private string? _renameId;
    private bool _focusName;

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
            for (int i = 0; i < objects.Count; i++)
            {
                DrawRow(scene, status, objects[i]);
            }
        }

        HandleShortcuts(scene, status);
        ImGui.End();
    }

    private void DrawRow(EditorSceneState scene, EditorStatus status, SceneObject obj)
    {
        bool renaming = string.Equals(_renameId, obj.Id, StringComparison.Ordinal);
        ImGui.PushID(obj.Id);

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
