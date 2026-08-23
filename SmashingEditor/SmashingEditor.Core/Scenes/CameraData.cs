using System.Text.Json.Serialization;

namespace SmashingEditor.Core.Scenes;

/// <summary>
/// Authored camera on a <see cref="SceneObjectKind.Camera"/> object. Eye is
/// <see cref="TransformData.Position"/>; aim is <see cref="TransformData.Rotation"/>
/// (identity looks along −Z). Default FOV is 45.
/// </summary>
public sealed class CameraData
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Main { get; set; }

    public float FovDegrees { get; set; } = 45f;

    public CameraData Clone() => new()
    {
        Main = Main,
        FovDegrees = FovDegrees
    };
}
