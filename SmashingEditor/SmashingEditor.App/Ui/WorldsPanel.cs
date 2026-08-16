using ImGuiNET;

namespace SmashingEditor.App;

/// <summary>Dockable list of world files in the open project. Click a row to switch.</summary>
internal sealed class WorldsPanel
{
    private string _newWorldName = string.Empty;
    private string _nameBuffer = string.Empty;
    private string? _renamePath;
    private string? _deletePath;
    private bool _openNewWorldPopup;
    private bool _openDeletePopup;
    private bool _deletePopupShown;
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

        ImGui.SetNextWindowSize(new System.Numerics.Vector2(220f, 280f), ImGuiCond.FirstUseEver);
        if (!ImGui.Begin(EditorDockSpace.WorldsWindow, ref open))
        {
            IsFocused = false;
            IsHovered = false;
            ImGui.End();
            return;
        }

        IsFocused = ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows);
        IsHovered = ImGui.IsWindowHovered(ImGuiHoveredFlags.RootAndChildWindows);

        ImGui.BeginDisabled(scene.Project is null);
        if (ImGui.Button("New World"))
        {
            BeginNewWorld();
        }

        ImGui.EndDisabled();
        if (scene.Project is null && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
        {
            ImGui.SetTooltip("Open a world project first.");
        }

        ImGui.Separator();

        IReadOnlyList<string> files = scene.WorldFiles;
        if (files.Count == 0)
        {
            ImGui.TextWrapped("No world project open.");
        }
        else
        {
            for (int i = 0; i < files.Count; i++)
            {
                DrawWorldRow(scene, status, files, i);
            }
        }

        System.Numerics.Vector2 rest = ImGui.GetContentRegionAvail();
        if (rest.Y < 8f)
        {
            rest.Y = 8f;
        }

        ImGui.InvisibleButton("##worlds-empty", new System.Numerics.Vector2(MathF.Max(1f, rest.X), rest.Y));
        OfferEmptyContext(scene);

        HandleShortcuts(scene, files);
        DrawNewWorldPopup(scene, status);
        DrawDeletePopup(scene, status);
        ImGui.End();
    }

    private void DrawWorldRow(EditorSceneState scene, EditorStatus status, IReadOnlyList<string> files, int index)
    {
        string path = files[index];
        bool current = scene.IsCurrentPath(path);
        bool renaming = string.Equals(path, _renamePath, StringComparison.OrdinalIgnoreCase);
        string name = Path.GetFileNameWithoutExtension(path);
        if (scene.IsWorldDirty(path) && !renaming)
        {
            name += "*";
        }

        ImGui.PushID(index);
        if (renaming)
        {
            DrawInlineRename(scene, status, path);
        }
        else
        {
            if (ImGui.Selectable($"{name}##world", current, ImGuiSelectableFlags.AllowDoubleClick) && !current)
            {
                status.Message = WorldFileCommands.SwitchToIndex(scene, index);
            }

            if (ImGui.IsItemHovered() && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left))
            {
                BeginRename(path);
            }

            OfferItemContext(scene, path, canDelete: files.Count > 1);
        }

        ImGui.PopID();
    }

    private void OfferEmptyContext(EditorSceneState scene)
    {
        if (!ImGui.BeginPopupContextItem("##empty"))
        {
            return;
        }

        ImGui.BeginDisabled(scene.Project is null);
        if (ImGui.MenuItem("New World"))
        {
            BeginNewWorld();
        }

        ImGui.EndDisabled();
        ImGui.EndPopup();
    }

    private void OfferItemContext(EditorSceneState scene, string path, bool canDelete)
    {
        if (!ImGui.BeginPopupContextItem("##item"))
        {
            return;
        }

        ImGui.BeginDisabled(scene.Project is null);
        if (ImGui.MenuItem("New World"))
        {
            BeginNewWorld();
        }

        ImGui.EndDisabled();
        ImGui.Separator();
        if (ImGui.MenuItem("Rename"))
        {
            BeginRename(path);
        }

        ImGui.BeginDisabled(!canDelete);
        if (ImGui.MenuItem("Delete"))
        {
            _deletePath = path;
            _openDeletePopup = true;
        }

        ImGui.EndDisabled();
        if (!canDelete && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
        {
            ImGui.SetTooltip("Cannot delete the last world in the project.");
        }

        ImGui.EndPopup();
    }

    private void BeginNewWorld()
    {
        _newWorldName = string.Empty;
        _openNewWorldPopup = true;
        _focusName = true;
        _renamePath = null;
    }

    private void BeginRename(string path)
    {
        _renamePath = path;
        _nameBuffer = Path.GetFileNameWithoutExtension(path);
        _focusName = true;
    }

    private void HandleShortcuts(EditorSceneState scene, IReadOnlyList<string> files)
    {
        if (!IsFocused
            || scene.Project is null
            || _renamePath is not null
            || _deletePopupShown
            || ImGui.GetIO().WantTextInput
            || scene.FilePath is null)
        {
            return;
        }

        if (ImGui.IsKeyPressed(ImGuiKey.Delete, repeat: false) && files.Count > 1)
        {
            _deletePath = scene.FilePath;
            _openDeletePopup = true;
        }

        if (ImGui.IsKeyPressed(ImGuiKey.F2, repeat: false))
        {
            BeginRename(scene.FilePath);
        }
    }

    private void DrawInlineRename(EditorSceneState scene, EditorStatus status, string path)
    {
        if (_focusName)
        {
            ImGui.SetKeyboardFocusHere();
            _focusName = false;
        }

        ImGui.SetNextItemWidth(MathF.Max(80f, ImGui.GetContentRegionAvail().X));
        bool submitted = ImGui.InputText(
            "##world-rename",
            ref _nameBuffer,
            64,
            ImGuiInputTextFlags.EnterReturnsTrue | ImGuiInputTextFlags.AutoSelectAll);
        if (ImGui.IsKeyPressed(ImGuiKey.Escape, repeat: false))
        {
            _renamePath = null;
            return;
        }

        if (!submitted && !ImGui.IsItemDeactivatedAfterEdit())
        {
            return;
        }

        string result = WorldFileCommands.RenameWorld(scene, path, _nameBuffer);
        status.Message = result;
        if (result.StartsWith("renamed ", StringComparison.Ordinal))
        {
            _renamePath = null;
        }
        else
        {
            _focusName = true;
        }
    }

    private void DrawNewWorldPopup(EditorSceneState scene, EditorStatus status)
    {
        if (_openNewWorldPopup)
        {
            ImGui.OpenPopup("New World##panel");
            _openNewWorldPopup = false;
        }

        bool popupOpen = true;
        if (!ImGui.BeginPopupModal("New World##panel", ref popupOpen, ImGuiWindowFlags.AlwaysAutoResize))
        {
            return;
        }

        if (_focusName)
        {
            ImGui.SetKeyboardFocusHere();
            _focusName = false;
        }

        bool submitted = ImGui.InputText("Name", ref _newWorldName, 64, ImGuiInputTextFlags.EnterReturnsTrue);
        if ((ImGui.Button("Create") || submitted) && !string.IsNullOrWhiteSpace(_newWorldName))
        {
            status.Message = WorldFileCommands.Execute(["newworld", _newWorldName.Trim()], scene);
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

    private void DrawDeletePopup(EditorSceneState scene, EditorStatus status)
    {
        if (_openDeletePopup)
        {
            ImGui.OpenPopup("Delete world");
            _openDeletePopup = false;
        }

        bool popupOpen = true;
        if (!ImGui.BeginPopupModal("Delete world", ref popupOpen, ImGuiWindowFlags.AlwaysAutoResize))
        {
            if (_deletePopupShown)
            {
                _deletePath = null;
                _deletePopupShown = false;
            }

            return;
        }

        _deletePopupShown = true;
        string name = Path.GetFileNameWithoutExtension(_deletePath ?? string.Empty);
        ImGui.TextUnformatted($"Delete world '{name}'?");
        ImGui.TextDisabled("The world file is removed from disk and the project.");
        ImGui.Spacing();
        if (ImGui.Button("Delete") && _deletePath is not null)
        {
            status.Message = WorldFileCommands.DeleteWorld(scene, _deletePath);
            _deletePath = null;
            ImGui.CloseCurrentPopup();
        }

        ImGui.SameLine();
        if (ImGui.Button("Cancel"))
        {
            _deletePath = null;
            ImGui.CloseCurrentPopup();
        }

        ImGui.EndPopup();
    }
}
