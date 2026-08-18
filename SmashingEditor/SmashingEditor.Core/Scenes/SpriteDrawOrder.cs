namespace SmashingEditor.Core.Scenes;

/// <summary>
/// Sprite preview/draw order used by the editor. Consumers that want parity should sort the same way.
/// Meshes are not ordered by this rule; they should be drawn before sprites.
/// </summary>
public static class SpriteDrawOrder
{
    /// <summary>
    /// Ascending <see cref="RenderData.Layer"/>, then far-to-near by Euclidean distance from
    /// <paramref name="cameraPosition"/> to each sprite's world origin.
    /// </summary>
    public static int Compare(SceneObject a, SceneObject b, Vector3Data cameraPosition) =>
        Compare(a, b, cameraPosition, a.Transform.Position, b.Transform.Position);

    /// <summary>
    /// Same as <see cref="Compare(SceneObject, SceneObject, Vector3Data)"/> but with authored
    /// world origins (parent chain applied). Use this when objects may be parented.
    /// </summary>
    public static int Compare(
        SceneObject a,
        SceneObject b,
        Vector3Data cameraPosition,
        Vector3Data worldA,
        Vector3Data worldB)
    {
        int layer = a.Render.Layer.CompareTo(b.Render.Layer);
        if (layer != 0)
        {
            return layer;
        }

        float distanceA = DistanceSquared(worldA, cameraPosition);
        float distanceB = DistanceSquared(worldB, cameraPosition);
        return distanceB.CompareTo(distanceA);
    }

    private static float DistanceSquared(Vector3Data a, Vector3Data b)
    {
        float dx = a.X - b.X;
        float dy = a.Y - b.Y;
        float dz = a.Z - b.Z;
        return dx * dx + dy * dy + dz * dz;
    }
}
