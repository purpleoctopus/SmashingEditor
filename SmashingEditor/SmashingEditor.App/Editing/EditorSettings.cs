namespace SmashingEditor.App;

/// <summary>Persisted editor preferences. Defaults contain no game-specific paths.</summary>
public sealed class EditorSettings
{
    public const float DefaultGridCellSize = 1f;
    public const float DefaultCameraOrbitSpeed = 0.007f;

    public float GridCellSize { get; set; } = DefaultGridCellSize;

    /// <summary>Orbit radians per pixel of mouse travel. Independent of frame rate.</summary>
    public float CameraOrbitSpeed { get; set; } = DefaultCameraOrbitSpeed;

    public string? LastOpenedFolder { get; set; }

    public string? LastOpenedWorld { get; set; }

    public bool ShowInspector { get; set; } = true;

    public bool ShowAssets { get; set; } = true;

    public bool ShowWorlds { get; set; } = true;

    public bool ShowObjects { get; set; } = true;

    /// <summary>
    /// When true, the viewport applies lighting and shadow maps. When false, meshes draw unlit.
    /// Light gizmos still draw so lights can be placed.
    /// </summary>
    public bool RenderLights { get; set; } = true;

    /// <summary>
    /// Edge length requested in Settings. Low/Medium point atlases are 4× this
    /// (see <see cref="SceneShadows.PointAtlasSize"/>). Matches Unity Quality
    /// steps (Low 1024, Medium 2048, High 4096, Very High 8192).
    /// </summary>
    public int ShadowResolution { get; set; } = SceneShadows.DefaultMapSize;

    /// <summary>
    /// How dark shadowed regions are (0 = no shadows, 1 = full). Unity Light shadow strength.
    /// </summary>
    public float ShadowStrength { get; set; } = 1f;
}
