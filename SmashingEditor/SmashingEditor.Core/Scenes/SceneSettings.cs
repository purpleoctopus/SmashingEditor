using System.Text.Json.Serialization;

namespace SmashingEditor.Core.Scenes;

/// <summary>Scene-wide settings. <see cref="GroundY"/> is the plane objects are placed on.</summary>
public sealed class SceneSettings
{
    public float GroundY { get; set; }

    public CameraSettings? Camera { get; set; }

    /// <summary>
    /// Legacy authored lights. Loaders promote these into <see cref="SceneObjectKind.Light"/>
    /// objects and clear the list. New files omit the field.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<SceneLight>? Lights { get; set; }
}
