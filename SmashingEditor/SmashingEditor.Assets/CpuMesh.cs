using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace SmashingEditor.Assets;

/// <summary>
/// CPU-side mesh after a glTF or OBJ load. No materials, animation, skinning, or morph targets.
/// </summary>
public sealed class CpuMesh
{
    public required VertexPositionNormalTexture[] Vertices { get; init; }

    public required int[] Indices { get; init; }

    public byte[]? DiffuseImageBytes { get; init; }

    public BoundingBox LocalBounds { get; init; }
}
