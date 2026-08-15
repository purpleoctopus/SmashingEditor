namespace SmashingEditor.Core.Scenes;

/// <summary>
/// Optional authoring camera preset. The editor uses it as a "game view" preset; consumers may
/// adopt it as a default gameplay camera or ignore it entirely.
/// </summary>
public sealed class CameraSettings
{
    public Vector3Data Position { get; set; } = Vector3Data.Zero;

    public Vector3Data Target { get; set; } = Vector3Data.Zero;

    public float FovDegrees { get; set; } = 45f;
}
