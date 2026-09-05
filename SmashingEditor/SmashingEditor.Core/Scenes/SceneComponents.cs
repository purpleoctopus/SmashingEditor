namespace SmashingEditor.Core.Scenes;

/// <summary>Which components an object currently has. The object itself has no type.</summary>
public static class SceneComponents
{
    public static bool HasLight(SceneObject obj) => obj.Light is not null;

    public static bool HasCamera(SceneObject obj) => obj.Camera is not null;

    public static bool HasSprite(SceneObject obj) => obj.Sprite is not null;

    public static bool HasMesh(SceneObject obj) => obj.Mesh is not null;

    public static bool HasPrimitiveMesh(SceneObject obj) =>
        obj.Mesh is not null && string.IsNullOrWhiteSpace(obj.Asset);

    public static bool HasImportedMesh(SceneObject obj) =>
        obj.Mesh is not null && !string.IsNullOrWhiteSpace(obj.Asset);

    public static bool HasRenderer(SceneObject obj) => obj.Mesh is not null || obj.Sprite is not null;

    /// <summary>Object is active and the drawable component is on.</summary>
    public static bool IsDrawable(SceneObject obj) =>
        obj.Render.Visible && HasRenderer(obj) && RendererEnabled(obj);

    /// <summary>Object is active and the light component is present and on.</summary>
    public static bool ContributesLight(SceneObject obj) =>
        obj.Render.Visible && obj.Light is { Enabled: true };

    public static bool RendererEnabled(SceneObject obj) =>
        obj.Sprite?.Enabled ?? obj.Mesh?.Enabled ?? obj.Render.Enabled;

    public static void SetRendererEnabled(SceneObject obj, bool enabled)
    {
        obj.Render.Enabled = enabled;
        if (obj.Mesh is not null)
        {
            obj.Mesh.Enabled = enabled;
        }

        if (obj.Sprite is not null)
        {
            obj.Sprite.Enabled = enabled;
        }
    }

    /// <summary>
    /// Older JSON/world files stored a single <see cref="SceneObjectKind"/>. Copy that onto
    /// components, then drop the tag so new writes have no object type.
    /// </summary>
    public static void MigrateLegacyKind(SceneObject obj)
    {
        switch (obj.Kind)
        {
            case SceneObjectKind.Sprite:
                obj.Sprite ??= new SpriteData { Enabled = obj.Render.Enabled };
                break;
            case SceneObjectKind.Mesh:
                obj.Mesh ??= new MeshData { Enabled = obj.Render.Enabled };
                break;
            case SceneObjectKind.Camera:
                obj.Camera ??= new CameraData();
                break;
            case SceneObjectKind.Light:
                obj.Light ??= new LightData();
                break;
        }

        obj.Kind = SceneObjectKind.None;
    }

    public static void MigrateLegacyKind(SceneData scene)
    {
        for (int i = 0; i < scene.Objects.Count; i++)
        {
            MigrateLegacyKind(scene.Objects[i]);
        }
    }
}
