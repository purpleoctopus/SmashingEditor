namespace SmashingEditor.Core.Scenes;

/// <summary>
/// Placement of a scene object. Rotation is Euler degrees (yaw Y, pitch X, roll Z).
/// When <see cref="SceneObject.Parent"/> is set these values are local to that parent;
/// otherwise they are world-space.
/// </summary>
public sealed class TransformData
{
    public Vector3Data Position { get; set; } = Vector3Data.Zero;

    public Vector3Data Rotation { get; set; } = Vector3Data.Zero;

    public Vector3Data Scale { get; set; } = Vector3Data.One;
}
