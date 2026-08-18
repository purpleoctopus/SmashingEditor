using System.Numerics;
using ImGuiNET;
using SmashingEditor.Core.Scenes;

namespace SmashingEditor.App;

/// <summary>ImGui inspector for the current selection. Edits go through <see cref="EditorSceneState"/>.</summary>
internal static class PropertyPanel
{
    private static readonly string[] KindNames = ["mesh", "sprite", "camera", "light"];
    private static readonly string[] FilterNames = ["point", "linear"];
    private static readonly string[] LightKindNames = ["directional", "point", "spot"];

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

        int kind = selected.Kind switch
        {
            SceneObjectKind.Sprite => 1,
            SceneObjectKind.Camera => 2,
            SceneObjectKind.Light => 3,
            _ => 0
        };
        bool lockKind = SceneCameras.IsMain(selected);
        if (lockKind)
        {
            ImGui.BeginDisabled();
        }

        if (ImGui.Combo("Kind", ref kind, KindNames, KindNames.Length) && !lockKind)
        {
            SceneObjectKind next = kind switch
            {
                1 => SceneObjectKind.Sprite,
                2 => SceneObjectKind.Camera,
                3 => SceneObjectKind.Light,
                _ => SceneObjectKind.Mesh
            };
            scene.TrySetSelectedKind(next);
        }

        if (lockKind)
        {
            ImGui.EndDisabled();
            if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            {
                ImGui.SetTooltip("Main Camera cannot change kind. Add another camera and make it Main first.");
            }
        }

        if (selected.Kind is not SceneObjectKind.Camera and not SceneObjectKind.Light)
        {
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
        }

        string parent = selected.Parent ?? string.Empty;
        string parentPreview = string.IsNullOrEmpty(parent) ? "(none)" : parent;
        if (ImGui.BeginCombo("Parent", parentPreview))
        {
            if (ImGui.Selectable("(none)", string.IsNullOrEmpty(parent)))
            {
                scene.TrySetSelectedParent(null);
            }

            foreach (SceneObject obj in scene.Objects)
            {
                if (string.Equals(obj.Id, selected.Id, StringComparison.Ordinal))
                {
                    continue;
                }

                bool isSelected = string.Equals(parent, obj.Id, StringComparison.Ordinal);
                if (ImGui.Selectable(obj.Id, isSelected))
                {
                    scene.TrySetSelectedParent(obj.Id);
                }

                if (isSelected)
                {
                    ImGui.SetItemDefaultFocus();
                }
            }

            ImGui.EndCombo();
        }

        if (ImGui.IsItemHovered())
        {
            ImGui.SetTooltip("Local transform follows this object. Empty is world.");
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

        LocalTransformTooltip(selected);

        if (selected.Kind == SceneObjectKind.Camera)
        {
            DrawCamera(scene, selected);
        }
        else
        {
            Vector3 rotation = ToNumerics(selected.Transform.Rotation);
            if (ImGui.DragFloat3("Rotation", ref rotation, 0.5f))
            {
                scene.TrySetSelectedRotation(FromNumerics(rotation), "inspector-rotation");
            }

            if (ImGui.IsItemDeactivatedAfterEdit())
            {
                scene.Undo.EndCoalesce();
            }

            LocalTransformTooltip(selected);

            Vector3 scale = ToNumerics(selected.Transform.Scale);
            if (ImGui.DragFloat3("Scale", ref scale, 0.01f))
            {
                scene.TrySetSelectedScale(FromNumerics(scale), "inspector-scale");
            }

            if (ImGui.IsItemDeactivatedAfterEdit())
            {
                scene.Undo.EndCoalesce();
            }

            LocalTransformTooltip(selected);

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

            if (selected.Kind == SceneObjectKind.Light)
            {
                DrawLight(scene, selected);
            }
            else
            {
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

                string effect = selected.Render.Effect ?? string.Empty;
                if (ImGui.InputText("Effect", ref effect, 256) && effect != (selected.Render.Effect ?? string.Empty))
                {
                    scene.TrySetSelectedEffect(effect, "inspector-effect");
                }

                if (ImGui.IsItemDeactivatedAfterEdit())
                {
                    scene.Undo.EndCoalesce();
                }

                if (ImGui.IsItemHovered())
                {
                    ImGui.SetTooltip("Asset-root id of a compiled .mgfxo (or .fx). Missing files keep BasicEffect.");
                }

                DrawMaps(scene, selected);
            }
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

    private static void DrawCamera(EditorSceneState scene, SceneObject selected)
    {
        CameraData data = selected.Camera ?? new CameraData();
        Vector3 target = ToNumerics(data.Target);
        if (ImGui.DragFloat3("Look at", ref target, 0.05f))
        {
            scene.TrySetSelectedCameraTarget(FromNumerics(target), "inspector-camera-target");
        }

        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            scene.Undo.EndCoalesce();
        }

        float fov = data.FovDegrees;
        if (ImGui.DragFloat("FOV", ref fov, 0.25f, 1f, 179f))
        {
            scene.TrySetSelectedFov(fov, "inspector-fov");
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

        bool main = data.Main;
        if (main)
        {
            ImGui.BeginDisabled();
            ImGui.Checkbox("Main Camera", ref main);
            ImGui.EndDisabled();
        }
        else if (ImGui.Checkbox("Main Camera", ref main) && main)
        {
            scene.TrySetMainCamera(selected.Id);
        }
    }

    private static void DrawLight(EditorSceneState scene, SceneObject selected)
    {
        LightData data = selected.Light ?? new LightData();
        int kind = data.Kind switch
        {
            SceneLightKind.Point => 1,
            SceneLightKind.Spot => 2,
            _ => 0
        };
        if (ImGui.Combo("Light", ref kind, LightKindNames, LightKindNames.Length))
        {
            SceneLightKind next = kind switch
            {
                1 => SceneLightKind.Point,
                2 => SceneLightKind.Spot,
                _ => SceneLightKind.Directional
            };
            scene.TrySetSelectedLightKind(next);
        }

        Vector3 color = ToNumerics(data.Color);
        if (ImGui.ColorEdit3("Color", ref color))
        {
            scene.TrySetSelectedLightColor(FromNumerics(color), "inspector-light-color");
        }

        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            scene.Undo.EndCoalesce();
        }

        float intensity = data.Intensity;
        if (ImGui.DragFloat("Intensity", ref intensity, 0.05f, 0f, 16f))
        {
            scene.TrySetSelectedLightIntensity(intensity, "inspector-light-intensity");
        }

        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            scene.Undo.EndCoalesce();
        }

        if (data.Kind != SceneLightKind.Directional)
        {
            float range = data.Range;
            if (ImGui.DragFloat("Range", ref range, 0.1f, 0.1f, 200f))
            {
                scene.TrySetSelectedLightRange(range, "inspector-light-range");
            }

            if (ImGui.IsItemDeactivatedAfterEdit())
            {
                scene.Undo.EndCoalesce();
            }
        }

        if (data.Kind == SceneLightKind.Spot)
        {
            float inner = data.InnerConeDegrees;
            float outer = data.OuterConeDegrees;
            if (ImGui.DragFloat("Inner cone", ref inner, 0.5f, 0.1f, 80f))
            {
                scene.TrySetSelectedLightInnerCone(inner, "inspector-light-inner");
            }

            if (ImGui.IsItemDeactivatedAfterEdit())
            {
                scene.Undo.EndCoalesce();
            }

            if (ImGui.DragFloat("Outer cone", ref outer, 0.5f, 0.1f, 89f))
            {
                scene.TrySetSelectedLightOuterCone(outer, "inspector-light-outer");
            }

            if (ImGui.IsItemDeactivatedAfterEdit())
            {
                scene.Undo.EndCoalesce();
            }
        }
    }

    private static void LocalTransformTooltip(SceneObject selected)
    {
        if (selected.Parent is not null && ImGui.IsItemHovered())
        {
            ImGui.SetTooltip("Local to parent.");
        }
    }

    private static void DrawMaps(EditorSceneState scene, SceneObject selected)
    {
        List<EffectMapBinding> maps = selected.Render.Maps is { Count: > 0 }
            ? [.. selected.Render.Maps]
            : [];
        ImGui.TextUnformatted("Maps");
        int remove = -1;
        for (int i = 0; i < maps.Count; i++)
        {
            ImGui.PushID(i);
            string parameter = maps[i].Parameter;
            string asset = maps[i].Asset;
            ImGui.SetNextItemWidth(110f);
            bool changed = ImGui.InputText("##param", ref parameter, 64);
            ImGui.SameLine();
            ImGui.SetNextItemWidth(110f);
            changed = ImGui.InputText("##asset", ref asset, 128) || changed;
            ImGui.SameLine();
            if (ImGui.Button("X"))
            {
                remove = i;
            }

            if (changed)
            {
                maps[i] = new EffectMapBinding { Parameter = parameter, Asset = asset };
                scene.TrySetSelectedMaps(maps);
            }

            if (ImGui.IsItemDeactivatedAfterEdit())
            {
                scene.Undo.EndCoalesce();
            }

            ImGui.PopID();
        }

        if (remove >= 0)
        {
            maps.RemoveAt(remove);
            scene.TrySetSelectedMaps(maps);
        }

        if (ImGui.Button("Add map"))
        {
            maps.Add(new EffectMapBinding { Parameter = "MaskTexture", Asset = string.Empty });
            scene.TrySetSelectedMaps(maps);
        }
    }
}
