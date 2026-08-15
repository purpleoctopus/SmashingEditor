namespace SmashingEditor.Core.Scenes;

/// <summary>World-space placement of a scene object. Rotation is Euler degrees.</summary>
public sealed class TransformData
{
    public Vector3Data Position { get; set; } = Vector3Data.Zero;

    public Vector3Data Rotation { get; set; } = Vector3Data.Zero;

    public Vector3Data Scale { get; set; } = Vector3Data.One;
}
