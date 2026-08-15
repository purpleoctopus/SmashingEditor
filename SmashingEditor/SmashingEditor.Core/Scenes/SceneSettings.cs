namespace SmashingEditor.Core.Scenes;

/// <summary>Scene-wide settings. <see cref="GroundY"/> is the plane objects are placed on.</summary>
public sealed class SceneSettings
{
    public float GroundY { get; set; }

    public CameraSettings? Camera { get; set; }
}
