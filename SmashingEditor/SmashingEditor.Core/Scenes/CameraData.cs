using System.Text.Json.Serialization;

namespace SmashingEditor.Core.Scenes;

/// <summary>
/// Authored camera on a <see cref="SceneObjectKind.Camera"/> object. Eye position is
/// <see cref="TransformData.Position"/>. Omit/default target is the origin; default FOV is 45.
/// </summary>
public sealed class CameraData
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Main { get; set; }

    public Vector3Data Target { get; set; }

    public float FovDegrees { get; set; } = 45f;

    public CameraData Clone() => new()
    {
        Main = Main,
        Target = Target,
        FovDegrees = FovDegrees
    };
}
