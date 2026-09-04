using System.Numerics;
using ImGuiNET;
using SmashingEditor.Assets;
using SmashingEditor.Core.Scenes;

namespace SmashingEditor.App;

/// <summary>ImGui inspector for the current selection. Edits go through <see cref="EditorSceneState"/>.</summary>
internal static class PropertyPanel
{
    private static readonly string[] KindNames = ["mesh", "sprite", "camera", "light"];
    private static readonly string[] FilterNames = ["point", "linear"];
    private static readonly string[] LightKindNames = ["directional", "point", "spot"];
    private static readonly string[] ShadowTypeNames = ["none", "hard", "soft"];
    private static readonly string[] ShadowResolutionNames = ["Low (1024)", "Medium (2048)", "High (4096)", "Very High (8192)"];

    public static bool Hovered { get; private set; }

    public static void Draw(EditorSceneState scene, ManifestSession manifest, EffectPreviewSession effects, ref bool open)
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

        ProjectProfile? profile = ProjectProfileStore.LoadBeside(
            scene.FilePath,
            scene.Project?.ProjectPath,
            out _);
        string? assetRoot = profile?.ResolvedAssetRoot;

        if (selected.Kind is not SceneObjectKind.Camera and not SceneObjectKind.Light)
        {
            AssetKind assetKind = selected.Kind == SceneObjectKind.Sprite ? AssetKind.Sprite : AssetKind.Model;
            List<string> assetIds = AssetBrowser.ListIds(assetRoot, profile, assetKind);
            if (DrawIdCombo("Asset", selected.Asset, assetIds, manifest.Entries, out string asset))
            {
                scene.TrySetSelectedAsset(asset);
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

        if (selected.Kind == SceneObjectKind.Camera)
        {
            DrawCamera(scene, selected);
        }
        else
        {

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

                List<string> effectIds = AssetBrowser.ListIds(assetRoot, profile, AssetKind.Effect);
                if (DrawIdCombo("Effect", selected.Render.Effect ?? string.Empty, effectIds, manifest: null, out string effect))
                {
                    scene.TrySetSelectedEffect(effect);
                }

                if (ImGui.IsItemHovered())
                {
                    ImGui.SetTooltip("Compiled .mgfxo under the asset root (or .fx). Missing files keep BasicEffect.");
                }

                DrawEffectInputs(scene, selected, assetRoot, profile, effects);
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

        ImGui.Separator();
        int shadowType = data.ShadowType switch
        {
            LightShadowType.None => 0,
            LightShadowType.Hard => 1,
            _ => 2
        };
        if (ImGui.Combo("Shadow Type", ref shadowType, ShadowTypeNames, ShadowTypeNames.Length))
        {
            LightShadowType next = shadowType switch
            {
                0 => LightShadowType.None,
                1 => LightShadowType.Hard,
                _ => LightShadowType.Soft
            };
            scene.TrySetSelectedLightShadowType(next);
        }

        if (data.ShadowType == LightShadowType.None)
        {
            return;
        }

        Vector3 shadowColor = ToNumerics(data.ShadowColor);
        if (ImGui.ColorEdit3("Shadow Color", ref shadowColor))
        {
            scene.TrySetSelectedLightShadowColor(FromNumerics(shadowColor), "inspector-light-shadow-color");
        }

        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            scene.Undo.EndCoalesce();
        }

        float shadowStrength = data.ShadowStrength;
        if (ImGui.SliderFloat("Shadow Strength", ref shadowStrength, 0f, 1f))
        {
            scene.TrySetSelectedLightShadowStrength(shadowStrength, "inspector-light-shadow-strength");
        }

        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            scene.Undo.EndCoalesce();
        }

        int resolutionIndex = Array.IndexOf(SceneShadows.Resolutions, SceneShadows.ClampResolution(data.ShadowResolution));
        if (resolutionIndex < 0)
        {
            resolutionIndex = Array.IndexOf(SceneShadows.Resolutions, SceneShadows.DefaultMapSize);
        }

        if (ImGui.Combo("Shadow Resolution", ref resolutionIndex, ShadowResolutionNames, ShadowResolutionNames.Length)
            && resolutionIndex >= 0
            && resolutionIndex < SceneShadows.Resolutions.Length)
        {
            scene.TrySetSelectedLightShadowResolution(SceneShadows.Resolutions[resolutionIndex]);
        }

        float bias = data.ShadowBias;
        if (ImGui.DragFloat("Shadow Bias", ref bias, 0.0001f, 0f, 0.1f, "%.4f"))
        {
            scene.TrySetSelectedLightShadowBias(bias, "inspector-light-shadow-bias");
        }

        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            scene.Undo.EndCoalesce();
        }

        float normalBias = data.ShadowNormalBias;
        if (ImGui.DragFloat("Normal Bias", ref normalBias, 0.001f, 0f, 1f, "%.3f"))
        {
            scene.TrySetSelectedLightShadowNormalBias(normalBias, "inspector-light-shadow-normal");
        }

        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            scene.Undo.EndCoalesce();
        }

        float nearPlane = data.ShadowNearPlane;
        if (ImGui.DragFloat("Near Plane", ref nearPlane, 0.01f, 0.05f, 50f, "%.2f"))
        {
            scene.TrySetSelectedLightShadowNearPlane(nearPlane, "inspector-light-shadow-near");
        }

        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            scene.Undo.EndCoalesce();
        }
    }

    private static void LocalTransformTooltip(SceneObject selected)
    {
        if (selected.Parent is not null && ImGui.IsItemHovered())
        {
            ImGui.SetTooltip("Local to parent.");
        }
    }

    private static bool DrawIdCombo(
        string label,
        string current,
        IReadOnlyList<string> ids,
        IReadOnlyList<AssetManifestEntry>? manifest,
        out string next)
    {
        next = current;
        List<string> options = MergeIds(ids, manifest, current);
        string preview = string.IsNullOrEmpty(current) ? "(none)" : current;
        if (!ImGui.BeginCombo(label, preview))
        {
            return false;
        }

        bool changed = false;
        if (ImGui.Selectable("(none)", string.IsNullOrEmpty(current)))
        {
            next = string.Empty;
            changed = true;
        }

        if (string.IsNullOrEmpty(current))
        {
            ImGui.SetItemDefaultFocus();
        }

        foreach (string id in options)
        {
            bool isSelected = string.Equals(current, id, StringComparison.Ordinal);
            if (ImGui.Selectable(DisplayLabel(id, manifest), isSelected))
            {
                next = id;
                changed = true;
            }

            if (isSelected)
            {
                ImGui.SetItemDefaultFocus();
            }
        }

        ImGui.EndCombo();
        return changed && next != current;
    }

    private static List<string> MergeIds(
        IReadOnlyList<string> files,
        IReadOnlyList<AssetManifestEntry>? manifest,
        string current)
    {
        List<string> ids = [.. files];
        if (manifest is not null)
        {
            foreach (AssetManifestEntry entry in manifest)
            {
                if (string.IsNullOrWhiteSpace(entry.Id))
                {
                    continue;
                }

                string id = entry.Id.Trim();
                if (!ContainsId(ids, id))
                {
                    ids.Add(id);
                }
            }
        }

        if (!string.IsNullOrEmpty(current) && !ContainsId(ids, current))
        {
            ids.Add(current);
        }

        ids.Sort(StringComparer.OrdinalIgnoreCase);
        return ids;
    }

    private static bool ContainsId(List<string> ids, string id)
    {
        for (int i = 0; i < ids.Count; i++)
        {
            if (string.Equals(ids[i], id, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static string DisplayLabel(string id, IReadOnlyList<AssetManifestEntry>? manifest)
    {
        if (manifest is null)
        {
            return id;
        }

        foreach (AssetManifestEntry entry in manifest)
        {
            if (string.Equals(entry.Id, id, StringComparison.Ordinal)
                && !string.IsNullOrWhiteSpace(entry.Label)
                && !string.Equals(entry.Label, entry.Id, StringComparison.Ordinal))
            {
                return $"{id}  {entry.Label}";
            }
        }

        return id;
    }

    private static void DrawEffectInputs(
        EditorSceneState scene,
        SceneObject selected,
        string? assetRoot,
        ProjectProfile? profile,
        EffectPreviewSession effects)
    {
        IReadOnlyList<EffectParamInfo> catalog = effects.Describe(selected);
        if (catalog.Count == 0)
        {
            DrawMaps(scene, selected, assetRoot, profile);
            return;
        }

        List<string> textureIds = AssetBrowser.ListIds(assetRoot, profile, AssetKind.Sprite);
        ImGui.TextUnformatted("Effect params");
        List<EffectMapBinding> maps = selected.Render.Maps is { Count: > 0 }
            ? [.. selected.Render.Maps]
            : [];
        List<EffectParamBinding> parameters = selected.Render.Params is { Count: > 0 }
            ? [.. selected.Render.Params]
            : [];
        bool mapsChanged = false;
        bool paramsChanged = false;
        for (int i = 0; i < catalog.Count; i++)
        {
            EffectParamInfo info = catalog[i];
            ImGui.PushID(info.Name);
            if (info.Kind == EffectParamKind.Texture)
            {
                string current = FindMap(maps, info.Name);
                if (DrawIdCombo(info.Name, current, textureIds, manifest: null, out string picked))
                {
                    UpsertMap(maps, info.Name, picked);
                    mapsChanged = true;
                }
            }
            else if (DrawValueParam(info, parameters))
            {
                paramsChanged = true;
            }

            ImGui.PopID();
        }

        if (mapsChanged)
        {
            scene.TrySetSelectedMaps(maps);
        }

        if (paramsChanged)
        {
            scene.TrySetSelectedParams(parameters);
        }

        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            scene.Undo.EndCoalesce();
        }
    }

    private static bool DrawValueParam(EffectParamInfo info, List<EffectParamBinding> parameters)
    {
        float[] values = CurrentValues(parameters, info);
        bool changed = false;
        switch (info.Kind)
        {
            case EffectParamKind.Bool:
                bool flag = values[0] > 0.5f;
                if (ImGui.Checkbox(info.Name, ref flag))
                {
                    values[0] = flag ? 1f : 0f;
                    changed = true;
                }

                break;
            case EffectParamKind.Float:
                if (ImGui.DragFloat(info.Name, ref values[0], 0.01f))
                {
                    changed = true;
                }

                break;
            case EffectParamKind.Vector2:
                Vector2 xy = new(values[0], values[1]);
                if (ImGui.DragFloat2(info.Name, ref xy, 0.01f))
                {
                    values[0] = xy.X;
                    values[1] = xy.Y;
                    changed = true;
                }

                break;
            case EffectParamKind.Vector3:
                Vector3 xyz = new(values[0], values[1], values[2]);
                if (info.Name.Contains("Color", StringComparison.OrdinalIgnoreCase)
                    ? ImGui.ColorEdit3(info.Name, ref xyz, ImGuiColorEditFlags.Float | ImGuiColorEditFlags.HDR)
                    : ImGui.DragFloat3(info.Name, ref xyz, 0.01f))
                {
                    values[0] = xyz.X;
                    values[1] = xyz.Y;
                    values[2] = xyz.Z;
                    changed = true;
                }

                break;
            case EffectParamKind.Vector4:
                Vector4 xyzw = new(values[0], values[1], values[2], values[3]);
                if (info.Name.Contains("Color", StringComparison.OrdinalIgnoreCase)
                    ? ImGui.ColorEdit4(info.Name, ref xyzw, ImGuiColorEditFlags.Float | ImGuiColorEditFlags.HDR)
                    : ImGui.DragFloat4(info.Name, ref xyzw, 0.01f))
                {
                    values[0] = xyzw.X;
                    values[1] = xyzw.Y;
                    values[2] = xyzw.Z;
                    values[3] = xyzw.W;
                    changed = true;
                }

                break;
        }

        if (changed)
        {
            UpsertParam(parameters, info.Name, values);
        }

        return changed;
    }

    private static float[] CurrentValues(List<EffectParamBinding> parameters, EffectParamInfo info)
    {
        int count = info.Kind switch
        {
            EffectParamKind.Vector2 => 2,
            EffectParamKind.Vector3 => 3,
            EffectParamKind.Vector4 => 4,
            _ => 1
        };
        float[] values = new float[count];
        float[] source = info.Defaults.Length >= count ? info.Defaults : [];
        for (int i = 0; i < count && i < source.Length; i++)
        {
            values[i] = source[i];
        }

        EffectParamBinding? binding = parameters.Find(parameter =>
            string.Equals(parameter.Name, info.Name, StringComparison.OrdinalIgnoreCase));
        if (binding is not null)
        {
            for (int i = 0; i < count && i < binding.Value.Length; i++)
            {
                values[i] = binding.Value[i];
            }
        }

        return values;
    }

    private static string FindMap(List<EffectMapBinding> maps, string name)
    {
        for (int i = 0; i < maps.Count; i++)
        {
            if (string.Equals(maps[i].Parameter, name, StringComparison.OrdinalIgnoreCase))
            {
                return maps[i].Asset;
            }
        }

        return string.Empty;
    }

    private static void UpsertMap(List<EffectMapBinding> maps, string name, string asset)
    {
        for (int i = 0; i < maps.Count; i++)
        {
            if (string.Equals(maps[i].Parameter, name, StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrWhiteSpace(asset))
                {
                    maps.RemoveAt(i);
                }
                else
                {
                    maps[i] = new EffectMapBinding { Parameter = name, Asset = asset };
                }

                return;
            }
        }

        if (!string.IsNullOrWhiteSpace(asset))
        {
            maps.Add(new EffectMapBinding { Parameter = name, Asset = asset });
        }
    }

    private static void UpsertParam(List<EffectParamBinding> parameters, string name, float[] values)
    {
        for (int i = 0; i < parameters.Count; i++)
        {
            if (string.Equals(parameters[i].Name, name, StringComparison.OrdinalIgnoreCase))
            {
                parameters[i] = new EffectParamBinding { Name = name, Value = [.. values] };
                return;
            }
        }

        parameters.Add(new EffectParamBinding { Name = name, Value = [.. values] });
    }

    private static void DrawMaps(
        EditorSceneState scene,
        SceneObject selected,
        string? assetRoot,
        ProjectProfile? profile)
    {
        List<EffectMapBinding> maps = selected.Render.Maps is { Count: > 0 }
            ? [.. selected.Render.Maps]
            : [];
        List<string> textureIds = AssetBrowser.ListIds(assetRoot, profile, AssetKind.Sprite);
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
            if (DrawIdCombo("##asset", asset, textureIds, manifest: null, out string picked))
            {
                asset = picked;
                changed = true;
            }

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
