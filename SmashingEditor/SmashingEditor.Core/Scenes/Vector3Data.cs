namespace SmashingEditor.Core.Scenes;

/// <summary>
/// Three-component value used for positions, Euler rotations (degrees), and scales.
/// Deliberately independent of any engine vector type so Core stays free of MonoGame;
/// consumers convert at their own boundary.
/// </summary>
public readonly record struct Vector3Data(float X, float Y, float Z)
{
    public static Vector3Data Zero => new(0f, 0f, 0f);

    public static Vector3Data One => new(1f, 1f, 1f);
}
