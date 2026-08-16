using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace SmashingEditor.App;

internal sealed class GpuMesh : IDisposable
{
    public GpuMesh(
        VertexBuffer vertices,
        IndexBuffer indices,
        int primitiveCount,
        Texture2D? diffuse,
        BoundingBox localBounds)
    {
        Vertices = vertices;
        Indices = indices;
        PrimitiveCount = primitiveCount;
        Diffuse = diffuse;
        LocalBounds = localBounds;
    }

    public VertexBuffer Vertices { get; }

    public IndexBuffer Indices { get; }

    public int PrimitiveCount { get; }

    public Texture2D? Diffuse { get; }

    public BoundingBox LocalBounds { get; }

    public void Dispose()
    {
        Vertices.Dispose();
        Indices.Dispose();
        Diffuse?.Dispose();
    }
}
