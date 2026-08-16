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
}
