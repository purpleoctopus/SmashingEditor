using System.Numerics;
using ImGuiNET;
using SmashingEditor.Assets;
using SmashingEditor.Core.Scenes;

namespace SmashingEditor.App;

/// <summary>ImGui inspector for the current selection. Edits go through <see cref="EditorSceneState"/>.</summary>
internal static class PropertyPanel
{
    private static readonly string[] ShapeNames = ["cube", "sphere"];
    private static readonly string[] FilterNames = ["point", "linear"];
    private static readonly string[] LightKindNames = ["directional", "point", "spot"];
    private static readonly string[] ShadowTypeNames = ["none", "hard", "soft"];
    private static readonly string[] ShadowResolutionNames = ["Low (1024)", "Medium (2048)", "High (4096)", "Very High (8192)"];
    private static readonly string[] ColliderKindNames = ["box", "sphere"];
    private static readonly string[] Collider2DKindNames = ["box", "circle"];

    private static string _addComponentSearch = string.Empty;
    private static bool _focusAddComponentSearch;
    private static readonly (string Name, AddableComponent Component, string[] Aliases)[] AddableItems =
    [
        ("Primitive Mesh", AddableComponent.PrimitiveMesh, ["mesh", "cube", "sphere", "primitive"]),
        ("Mesh", AddableComponent.Mesh, ["model", "gltf", "imported"]),
        ("Sprite", AddableComponent.Sprite, ["quad", "billboard", "sprite"]),
        ("Light", AddableComponent.Light, ["lamp", "sun", "spot", "point"]),
        ("Camera", AddableComponent.Camera, ["view", "fov"]),
        ("Collider", AddableComponent.Collider, ["box", "sphere", "physics", "hit"]),
        ("Collider 2D", AddableComponent.Collider2D, ["box2d", "circle", "trigger", "footprint"]),
    ];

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

        bool active = selected.Render.Visible;
        if (ImGui.Checkbox("Active", ref active))
        {
            scene.TrySetSelectedVisible(active);
        }

        if (ImGui.IsItemHovered())
        {
            ImGui.SetTooltip("Object on/off (same as the eye in Objects). Each component has its own checkbox.");
        }

        DrawParent(scene, selected);

        string tags = string.Join(", ", selected.Tags);
        if (ImGui.InputText("Tags", ref tags, 512) && ImGui.IsItemDeactivatedAfterEdit())
        {
            scene.TrySetSelectedTags(ParseTags(tags));
        }

        ImGui.Spacing();
        DrawTransform(scene, selected);

        ProjectProfile? profile = ProjectProfileStore.LoadBeside(
            scene.FilePath,
            scene.Project?.ProjectPath,
            out _);
        string? assetRoot = profile?.ResolvedAssetRoot;
        foreach (Component component in selected.Components)
        {
            switch (component)
            {
                case MeshData when SceneComponents.HasPrimitiveMesh(selected):
                    DrawPrimitiveMesh(scene, selected, assetRoot, profile, effects);
                    break;
                case MeshData:
                    DrawMesh(scene, selected, assetRoot, profile, manifest, effects);
                    break;
                case SpriteData:
                    DrawSprite(scene, selected, assetRoot, profile, manifest, effects);
                    break;
                case LightData:
                    DrawLight(scene, selected);
                    break;
                case CameraData:
                    DrawCamera(scene, selected);
                    break;
                case ColliderData:
                    DrawCollider(scene, selected);
                    break;
                case Collider2DData:
                    DrawCollider2D(scene, selected);
                    break;
            }
        }

        DrawAddComponent(scene, selected);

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

    private static void DrawParent(EditorSceneState scene, SceneObject selected)
    {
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
    }

    private static void DrawTransform(EditorSceneState scene, SceneObject selected)
    {
        if (!BeginComponent("Transform"))
        {
            return;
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
        EndComponent();
    }

    private static void DrawPrimitiveMesh(
        EditorSceneState scene,
        SceneObject selected,
        string? assetRoot,
        ProjectProfile? profile,
        EffectPreviewSession effects)
    {
        if (!BeginComponent(
            "Primitive Mesh",
            scene,
            AddableComponent.PrimitiveMesh,
            SceneComponents.RendererEnabled(selected),
            value => scene.TrySetSelectedRendererEnabled(value)))
        {
            return;
        }

        int shape = selected.Shape == MeshShape.Sphere ? 1 : 0;
        if (ImGui.Combo("Shape", ref shape, ShapeNames, ShapeNames.Length))
        {
            scene.TrySetSelectedShape(shape == 1 ? MeshShape.Sphere : MeshShape.Cube);
        }

        DrawLayer(scene, selected);
        DrawEffect(scene, selected, assetRoot, profile, effects);
        EndComponent();
    }

    private static void DrawMesh(
        EditorSceneState scene,
        SceneObject selected,
        string? assetRoot,
        ProjectProfile? profile,
        ManifestSession manifest,
        EffectPreviewSession effects)
    {
        if (!BeginComponent(
            "Mesh",
            scene,
            AddableComponent.Mesh,
            SceneComponents.RendererEnabled(selected),
            value => scene.TrySetSelectedRendererEnabled(value)))
        {
            return;
        }

        List<string> assetIds = AssetBrowser.ListIds(assetRoot, profile, AssetKind.Model);
        if (DrawIdCombo("Asset", selected.Asset, assetIds, manifest.Entries, out string asset))
        {
            scene.TrySetSelectedAsset(asset);
        }

        DrawLayer(scene, selected);
        DrawEffect(scene, selected, assetRoot, profile, effects);
        EndComponent();
    }

    private static void DrawSprite(
        EditorSceneState scene,
        SceneObject selected,
        string? assetRoot,
        ProjectProfile? profile,
        ManifestSession manifest,
        EffectPreviewSession effects)
    {
        if (!BeginComponent(
            "Sprite",
            scene,
            AddableComponent.Sprite,
            SceneComponents.RendererEnabled(selected),
            value => scene.TrySetSelectedRendererEnabled(value)))
        {
            return;
        }

        List<string> assetIds = AssetBrowser.ListIds(assetRoot, profile, AssetKind.Sprite);
        if (DrawIdCombo("Asset", selected.Asset, assetIds, manifest.Entries, out string asset))
        {
            scene.TrySetSelectedAsset(asset);
        }

        bool billboard = selected.Render.Billboard;
        if (ImGui.Checkbox("Billboard", ref billboard))
        {
            scene.TrySetSelectedBillboard(billboard);
        }

        int filter = selected.Render.Filter == SpriteFilter.Linear ? 1 : 0;
        if (ImGui.Combo("Filter", ref filter, FilterNames, FilterNames.Length))
        {
            scene.TrySetSelectedFilter(filter == 1 ? SpriteFilter.Linear : SpriteFilter.Point);
        }

        DrawLayer(scene, selected);
        DrawEffect(scene, selected, assetRoot, profile, effects);
        EndComponent();
    }

    private static void DrawCamera(EditorSceneState scene, SceneObject selected)
    {
        if (!BeginComponent(
            "Camera",
            scene,
            SceneCameras.IsMain(selected) ? null : AddableComponent.Camera,
            selected.Camera?.Enabled ?? true,
            value => scene.TrySetSelectedCameraEnabled(value)))
        {
            return;
        }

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

        EndComponent();
    }

    private static void DrawCollider(EditorSceneState scene, SceneObject selected)
    {
        if (!BeginComponent(
            "Collider",
            scene,
            AddableComponent.Collider,
            selected.Collider?.Enabled ?? true,
            value => scene.TrySetSelectedColliderEnabled(value)))
        {
            return;
        }

        ColliderData data = selected.Collider ?? new ColliderData();
        DrawColliderEditButton(scene, ColliderEditTarget.Collider);
        int kind = data.Kind == SceneColliderKind.Sphere ? 1 : 0;
        if (ImGui.Combo("Type", ref kind, ColliderKindNames, ColliderKindNames.Length))
        {
            scene.TrySetSelectedColliderKind(kind == 1 ? SceneColliderKind.Sphere : SceneColliderKind.Box);
        }

        Vector3 center = ToNumerics(data.Center);
        if (ImGui.DragFloat3("Center", ref center, 0.05f))
        {
            scene.TrySetSelectedColliderCenter(FromNumerics(center), "inspector-collider-center");
        }

        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            scene.Undo.EndCoalesce();
        }

        if (data.Kind == SceneColliderKind.Box)
        {
            Vector3 size = ToNumerics(data.Size);
            if (ImGui.DragFloat3("Size", ref size, 0.05f, 0.001f, 1000f))
            {
                scene.TrySetSelectedColliderSize(FromNumerics(size), "inspector-collider-size");
            }

            if (ImGui.IsItemDeactivatedAfterEdit())
            {
                scene.Undo.EndCoalesce();
            }
        }
        else
        {
            float radius = data.Radius;
            if (ImGui.DragFloat("Radius", ref radius, 0.05f, 0.001f, 1000f))
            {
                scene.TrySetSelectedColliderRadius(radius, "inspector-collider-radius");
            }

            if (ImGui.IsItemDeactivatedAfterEdit())
            {
                scene.Undo.EndCoalesce();
            }
        }

        bool trigger = data.IsTrigger;
        if (ImGui.Checkbox("Is Trigger", ref trigger))
        {
            scene.TrySetSelectedColliderIsTrigger(trigger);
        }

        EndComponent();
    }

    private static void DrawCollider2D(EditorSceneState scene, SceneObject selected)
    {
        if (!BeginComponent(
            "Collider 2D",
            scene,
            AddableComponent.Collider2D,
            selected.Collider2D?.Enabled ?? true,
            value => scene.TrySetSelectedCollider2DEnabled(value)))
        {
            return;
        }

        Collider2DData data = selected.Collider2D ?? new Collider2DData();
        DrawColliderEditButton(scene, ColliderEditTarget.Collider2D);
        int kind = data.Kind == SceneCollider2DKind.Circle ? 1 : 0;
        if (ImGui.Combo("Type", ref kind, Collider2DKindNames, Collider2DKindNames.Length))
        {
            scene.TrySetSelectedCollider2DKind(kind == 1 ? SceneCollider2DKind.Circle : SceneCollider2DKind.Box);
        }

        if (ImGui.IsItemHovered())
        {
            ImGui.SetTooltip("XZ ground plane. Y on Center/Size is ignored.");
        }

        Vector3 center = ToNumerics(data.Center);
        if (ImGui.DragFloat3("Center", ref center, 0.05f))
        {
            scene.TrySetSelectedCollider2DCenter(FromNumerics(center), "inspector-collider2d-center");
        }

        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            scene.Undo.EndCoalesce();
        }

        if (data.Kind == SceneCollider2DKind.Box)
        {
            Vector3 size = ToNumerics(data.Size);
            if (ImGui.DragFloat3("Size", ref size, 0.05f, 0.001f, 1000f))
            {
                scene.TrySetSelectedCollider2DSize(FromNumerics(size), "inspector-collider2d-size");
            }

            if (ImGui.IsItemDeactivatedAfterEdit())
            {
                scene.Undo.EndCoalesce();
            }
        }
        else
        {
            float radius = data.Radius;
            if (ImGui.DragFloat("Radius", ref radius, 0.05f, 0.001f, 1000f))
            {
                scene.TrySetSelectedCollider2DRadius(radius, "inspector-collider2d-radius");
            }

            if (ImGui.IsItemDeactivatedAfterEdit())
            {
                scene.Undo.EndCoalesce();
            }
        }

        bool trigger = data.IsTrigger;
        if (ImGui.Checkbox("Is Trigger", ref trigger))
        {
            scene.TrySetSelectedCollider2DIsTrigger(trigger);
        }

        EndComponent();
    }

    private static void DrawColliderEditButton(EditorSceneState scene, ColliderEditTarget target)
    {
        bool editing = scene.ColliderEdit == target;
        if (ImGui.Button(editing ? "Done" : "Edit"))
        {
            scene.TrySetColliderEdit(editing ? ColliderEditTarget.None : target);
        }

        if (ImGui.IsItemHovered())
        {
            ImGui.SetTooltip(
                editing
                    ? "Return the gizmo to the object transform."
                    : "Move and scale this collider with the viewport gizmo. Rotate does nothing.");
        }
    }

    private static void DrawLight(EditorSceneState scene, SceneObject selected)
    {
        if (!BeginComponent(
            "Light",
            scene,
            AddableComponent.Light,
            selected.Light?.Enabled ?? true,
            value => scene.TrySetSelectedLightEnabled(value)))
        {
            return;
        }

        DrawLayerIfNoRenderer(scene, selected);
        LightData data = selected.Light ?? new LightData();
        int kind = data.Kind switch
        {
            SceneLightKind.Point => 1,
            SceneLightKind.Spot => 2,
            _ => 0
        };
        if (ImGui.Combo("Type", ref kind, LightKindNames, LightKindNames.Length))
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

        if (ImGui.CollapsingHeader("Shadows", ImGuiTreeNodeFlags.DefaultOpen))
        {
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

            if (data.ShadowType != LightShadowType.None)
            {
                DrawLightShadows(scene, data);
            }
        }

        EndComponent();
    }

    private static void DrawLightShadows(EditorSceneState scene, LightData data)
    {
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

    private static bool BeginComponent(
        string name,
        EditorSceneState? scene = null,
        AddableComponent? removable = null,
        bool? enabled = null,
        Action<bool>? setEnabled = null)
    {
        ImGui.PushID(name);
        bool hasEnabled = enabled is not null && setEnabled is not null;
        ImGuiTreeNodeFlags flags = ImGuiTreeNodeFlags.DefaultOpen | ImGuiTreeNodeFlags.SpanAvailWidth;
        if (hasEnabled)
        {
            flags |= ImGuiTreeNodeFlags.AllowOverlap;
            ImGui.SetNextItemAllowOverlap();
        }

        bool open = ImGui.CollapsingHeader(name, flags);
        Vector2 afterHeader = default;
        Vector2 headerMin = default;
        Vector2 headerMax = default;
        if (hasEnabled)
        {
            afterHeader = ImGui.GetCursorPos();
            headerMin = ImGui.GetItemRectMin();
            headerMax = ImGui.GetItemRectMax();
        }
        if (scene is not null && ImGui.BeginPopupContextItem("##component-menu"))
        {
            if (removable is AddableComponent component)
            {
                if (ImGui.MenuItem("Remove Component"))
                {
                    scene.TryRemoveComponent(component);
                }
            }
            else
            {
                ImGui.BeginDisabled();
                ImGui.MenuItem("Remove Component");
                ImGui.EndDisabled();
                if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                {
                    ImGui.SetTooltip("Main Camera cannot remove Camera. Add another camera and make it Main first.");
                }
            }

            ImGui.EndPopup();
        }

        if (enabled is bool on && setEnabled is not null)
        {
            float size = ImGui.GetFrameHeight();
            float pad = ImGui.GetStyle().FramePadding.X;
            ImGui.SetCursorScreenPos(new Vector2(
                headerMax.X - size - pad,
                headerMin.Y + ((headerMax.Y - headerMin.Y - size) * 0.5f)));
            bool value = on;
            if (ImGui.Checkbox("##enabled", ref value) && value != on)
            {
                setEnabled(value);
            }

            ImGui.SetCursorPos(afterHeader);
        }

        if (!open)
        {
            ImGui.PopID();
            return false;
        }

        ImGui.Indent();
        return true;
    }

    private static void EndComponent()
    {
        ImGui.Unindent();
        ImGui.PopID();
    }

    private static void DrawLayerIfNoRenderer(EditorSceneState scene, SceneObject selected)
    {
        if (!SceneComponents.HasRenderer(selected))
        {
            DrawLayer(scene, selected);
        }
    }

    private static void DrawAddComponent(EditorSceneState scene, SceneObject selected)
    {
        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();
        if (ImGui.Button("Add Component", new Vector2(-1f, 0f)))
        {
            _addComponentSearch = string.Empty;
            _focusAddComponentSearch = true;
            ImGui.OpenPopup("##add-component");
        }

        const float menuWidth = 260f;
        ImGui.SetNextWindowSizeConstraints(new Vector2(menuWidth, 120f), new Vector2(menuWidth, 320f));
        if (!ImGui.BeginPopup("##add-component"))
        {
            return;
        }

        if (_focusAddComponentSearch)
        {
            ImGui.SetKeyboardFocusHere();
            _focusAddComponentSearch = false;
        }

        ImGui.PushItemWidth(menuWidth - ImGui.GetStyle().WindowPadding.X * 2f);
        ImGui.InputTextWithHint("##add-search", "Search...", ref _addComponentSearch, 64);
        ImGui.PopItemWidth();
        ImGui.Spacing();

        bool any = false;
        foreach ((string name, AddableComponent component, string[] aliases) in AddableItems)
        {
            if (!CanAdd(selected, component) || !MatchesAddSearch(name, aliases, _addComponentSearch))
            {
                continue;
            }

            any = true;
            if (ImGui.Selectable(name))
            {
                scene.TryAddComponent(component);
                ImGui.CloseCurrentPopup();
            }
        }

        if (!any)
        {
            ImGui.TextDisabled("No matching components.");
        }

        ImGui.EndPopup();
    }

    private static bool CanAdd(SceneObject selected, AddableComponent component) => component switch
    {
        AddableComponent.PrimitiveMesh or AddableComponent.Mesh or AddableComponent.Sprite
            => !SceneComponents.HasRenderer(selected),
        AddableComponent.Light => selected.Light is null,
        AddableComponent.Camera => selected.Camera is null,
        AddableComponent.Collider => selected.Collider is null,
        AddableComponent.Collider2D => selected.Collider2D is null,
        _ => false
    };

    private static bool MatchesAddSearch(string name, string[] aliases, string search)
    {
        if (string.IsNullOrWhiteSpace(search))
        {
            return true;
        }

        if (name.Contains(search, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        for (int i = 0; i < aliases.Length; i++)
        {
            if (aliases[i].Contains(search, StringComparison.OrdinalIgnoreCase)
                || search.Contains(aliases[i], StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static void DrawLayer(EditorSceneState scene, SceneObject selected)
    {
        int layer = selected.Render.Layer;
        if (ImGui.InputInt("Layer", ref layer))
        {
            scene.TrySetSelectedLayer(layer, "inspector-layer");
        }

        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            scene.Undo.EndCoalesce();
        }
    }

    private static void DrawEffect(
        EditorSceneState scene,
        SceneObject selected,
        string? assetRoot,
        ProjectProfile? profile,
        EffectPreviewSession effects)
    {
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
