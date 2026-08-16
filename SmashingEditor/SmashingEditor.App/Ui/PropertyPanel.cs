using System.Numerics;
using ImGuiNET;
using SmashingEditor.Core.Scenes;

namespace SmashingEditor.App;

/// <summary>ImGui inspector for the current selection. Edits go through <see cref="EditorSceneState"/>.</summary>
internal static class PropertyPanel
{
    private static readonly string[] KindNames = ["mesh", "sprite"];
    private static readonly string[] FilterNames = ["point", "linear"];

    public static bool Hovered { get; private set; }

    public static void Draw(EditorSceneState scene, ManifestSession manifest, ref bool open)
    {
        if (!open)
        {
            Hovered = false;
            return;
        }

        ImGuiIOPtr io = ImGui.GetIO();
        ImGui.SetNextWindowPos(new Vector2(MathF.Max(8f, io.DisplaySize.X - 328f), 40f), ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowSize(new Vector2(320f, 400f), ImGuiCond.FirstUseEver);

        if (!ImGui.Begin(EditorDockSpace.InspectorWindow, ref open))
        {
            Hovered = false;
            ImGui.End();
            return;
        }

        Hovered = ImGui.IsWindowHovered(ImGuiHoveredFlags.RootAndChildWindows);

        SceneObject? selected = scene.SelectedObject;
        if (selected is null)
        {
            ImGui.TextUnformatted("Nothing selected.");
            ImGui.End();
            return;
        }

        if (scene.SelectionCount > 1)
        {
            ImGui.TextUnformatted($"{selected.Id} + {scene.SelectionCount - 1} more");
        }
        else
        {
            ImGui.TextUnformatted(selected.Id);
        }
        ImGui.Separator();

        int kind = selected.Kind == SceneObjectKind.Sprite ? 1 : 0;
        if (ImGui.Combo("Kind", ref kind, KindNames, KindNames.Length))
        {
            scene.TrySetSelectedKind(kind == 1 ? SceneObjectKind.Sprite : SceneObjectKind.Mesh);
        }

        string asset = selected.Asset;
        if (ImGui.InputText("Asset", ref asset, 256) && asset != selected.Asset)
        {
            scene.TrySetSelectedAsset(asset, "inspector-asset");
        }

        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            scene.Undo.EndCoalesce();
        }

        if (manifest.Entries.Count > 0 && ImGui.BeginCombo("Manifest", string.IsNullOrEmpty(selected.Asset) ? "(pick)" : selected.Asset))
        {
            foreach (AssetManifestEntry entry in manifest.Entries)
            {
                bool isSelected = selected.Asset == entry.Id;
                string label = string.Equals(entry.Label, entry.Id, StringComparison.Ordinal)
                    ? entry.Id
                    : $"{entry.Id}  {entry.Label}";
                if (ImGui.Selectable(label, isSelected))
                {
                    scene.TrySetSelectedAsset(entry.Id);
                }

                if (isSelected)
                {
                    ImGui.SetItemDefaultFocus();
                }
            }

            ImGui.EndCombo();
        }

        Vector3 position = ToNumerics(selected.Transform.Position);
        if (ImGui.DragFloat3("Position", ref position, 0.05f))
        {
            scene.TrySetSelectedPosition(FromNumerics(position), "inspector-position");
        }

        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            scene.Undo.EndCoalesce();
        }

        Vector3 rotation = ToNumerics(selected.Transform.Rotation);
        if (ImGui.DragFloat3("Rotation", ref rotation, 0.5f))
        {
            scene.TrySetSelectedRotation(FromNumerics(rotation), "inspector-rotation");
        }

        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            scene.Undo.EndCoalesce();
        }

        Vector3 scale = ToNumerics(selected.Transform.Scale);
        if (ImGui.DragFloat3("Scale", ref scale, 0.01f))
        {
            scene.TrySetSelectedScale(FromNumerics(scale), "inspector-scale");
        }

        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            scene.Undo.EndCoalesce();
        }

        int layer = selected.Render.Layer;
        if (ImGui.InputInt("Layer", ref layer))
        {
            scene.TrySetSelectedLayer(layer, "inspector-layer");
        }

        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            scene.Undo.EndCoalesce();
        }

        bool visible = selected.Render.Visible;
        if (ImGui.Checkbox("Visible", ref visible))
        {
            scene.TrySetSelectedVisible(visible);
        }

        bool billboard = selected.Render.Billboard;
        if (selected.Kind != SceneObjectKind.Sprite)
        {
            ImGui.BeginDisabled();
            ImGui.Checkbox("Billboard", ref billboard);
            ImGui.EndDisabled();
        }
        else if (ImGui.Checkbox("Billboard", ref billboard))
        {
            scene.TrySetSelectedBillboard(billboard);
        }

        int filter = selected.Render.Filter == SpriteFilter.Linear ? 1 : 0;
        if (selected.Kind != SceneObjectKind.Sprite)
        {
            ImGui.BeginDisabled();
            ImGui.Combo("Filter", ref filter, FilterNames, FilterNames.Length);
            ImGui.EndDisabled();
        }
        else if (ImGui.Combo("Filter", ref filter, FilterNames, FilterNames.Length))
        {
            scene.TrySetSelectedFilter(filter == 1 ? SpriteFilter.Linear : SpriteFilter.Point);
        }

        string tags = string.Join(", ", selected.Tags);
        if (ImGui.InputText("Tags", ref tags, 512) && ImGui.IsItemDeactivatedAfterEdit())
        {
            scene.TrySetSelectedTags(ParseTags(tags));
        }

        ImGui.End();
    }

    private static Vector3 ToNumerics(Vector3Data value) => new(value.X, value.Y, value.Z);

    private static Vector3Data FromNumerics(Vector3 value) => new(value.X, value.Y, value.Z);

    private static List<string> ParseTags(string text)
    {
        List<string> tags = [];
        foreach (string part in text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (!tags.Contains(part, StringComparer.Ordinal))
            {
                tags.Add(part);
            }
        }

        return tags;
    }
}
