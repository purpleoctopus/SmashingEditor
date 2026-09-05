using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace SmashingEditor.World.Runtime;

/// <summary>Unit cube, sphere, and sprite quad centered on the origin.</summary>
public sealed class PrimitiveMeshes : IDisposable
{
    public PrimitiveMeshes(GraphicsDevice device)
    {
        BuildCube(out VertexPositionNormalTexture[] cubeVerts, out short[] cubeInds);
        CubeVertices = CreateVertices(device, cubeVerts);
        CubeIndices = CreateIndices(device, cubeInds);
        CubePrimitives = cubeInds.Length / 3;

        BuildSphere(out VertexPositionNormalTexture[] sphereVerts, out short[] sphereInds);
        SphereVertices = CreateVertices(device, sphereVerts);
        SphereIndices = CreateIndices(device, sphereInds);
        SpherePrimitives = sphereInds.Length / 3;

        BuildQuad(out VertexPositionNormalTexture[] quadVerts, out short[] quadInds);
        QuadVertices = CreateVertices(device, quadVerts);
        QuadIndices = CreateIndices(device, quadInds);
        QuadPrimitives = quadInds.Length / 3;
    }

    public VertexBuffer CubeVertices { get; }
    public IndexBuffer CubeIndices { get; }
    public int CubePrimitives { get; }

    public VertexBuffer SphereVertices { get; }
    public IndexBuffer SphereIndices { get; }
    public int SpherePrimitives { get; }

    public VertexBuffer QuadVertices { get; }
    public IndexBuffer QuadIndices { get; }
    public int QuadPrimitives { get; }

    public void Dispose()
    {
        CubeVertices.Dispose();
        CubeIndices.Dispose();
        SphereVertices.Dispose();
        SphereIndices.Dispose();
        QuadVertices.Dispose();
        QuadIndices.Dispose();
    }

    private static VertexBuffer CreateVertices(GraphicsDevice device, VertexPositionNormalTexture[] vertices)
    {
        VertexBuffer buffer = new(device, VertexPositionNormalTexture.VertexDeclaration, vertices.Length, BufferUsage.WriteOnly);
        buffer.SetData(vertices);
        return buffer;
    }

    private static IndexBuffer CreateIndices(GraphicsDevice device, short[] indices)
    {
        IndexBuffer buffer = new(device, IndexElementSize.SixteenBits, indices.Length, BufferUsage.WriteOnly);
        buffer.SetData(indices);
        return buffer;
    }

    private static void BuildCube(out VertexPositionNormalTexture[] vertices, out short[] indices)
    {
        Vector3 lbf = new(-0.5f, -0.5f, 0.5f);
        Vector3 rbf = new(0.5f, -0.5f, 0.5f);
        Vector3 rtf = new(0.5f, 0.5f, 0.5f);
        Vector3 ltf = new(-0.5f, 0.5f, 0.5f);
        Vector3 lbb = new(-0.5f, -0.5f, -0.5f);
        Vector3 rbb = new(0.5f, -0.5f, -0.5f);
        Vector3 rtb = new(0.5f, 0.5f, -0.5f);
        Vector3 ltb = new(-0.5f, 0.5f, -0.5f);

        List<VertexPositionNormalTexture> verts = new(24);
        List<short> inds = new(36);
        AddFace(verts, inds, lbf, rbf, rtf, ltf, Vector3.Backward);
        AddFace(verts, inds, rbb, lbb, ltb, rtb, Vector3.Forward);
        AddFace(verts, inds, lbb, lbf, ltf, ltb, Vector3.Left);
        AddFace(verts, inds, rbf, rbb, rtb, rtf, Vector3.Right);
        AddFace(verts, inds, ltf, rtf, rtb, ltb, Vector3.Up);
        AddFace(verts, inds, lbb, rbb, rbf, lbf, Vector3.Down);
        vertices = [.. verts];
        indices = [.. inds];
    }

    private static void BuildSphere(out VertexPositionNormalTexture[] vertices, out short[] indices)
    {
        const int slices = 16;
        const int stacks = 12;
        const float radius = 0.5f;
        Vector3 center = Vector3.Zero;

        List<VertexPositionNormalTexture> verts = new((stacks + 1) * (slices + 1));
        List<short> inds = new(stacks * slices * 6);

        for (int stack = 0; stack <= stacks; stack++)
        {
            float v = stack / (float)stacks;
            float phi = MathF.PI * v;
            float y = MathF.Cos(phi);
            float ring = MathF.Sin(phi);
            for (int slice = 0; slice <= slices; slice++)
            {
                float u = slice / (float)slices;
                float theta = MathF.Tau * u;
                Vector3 normal = new(ring * MathF.Sin(theta), y, ring * MathF.Cos(theta));
                verts.Add(new VertexPositionNormalTexture(center + normal * radius, normal, new Vector2(u, v)));
            }
        }

        int stride = slices + 1;
        for (int stack = 0; stack < stacks; stack++)
        {
            for (int slice = 0; slice < slices; slice++)
            {
                short a = (short)(stack * stride + slice);
                short b = (short)(a + 1);
                short c = (short)(a + stride);
                short d = (short)(c + 1);
                inds.Add(a);
                inds.Add(c);
                inds.Add(b);
                inds.Add(b);
                inds.Add(c);
                inds.Add(d);
            }
        }

        vertices = [.. verts];
        indices = [.. inds];
    }

    private static void BuildQuad(out VertexPositionNormalTexture[] vertices, out short[] indices)
    {
        Vector3 n = Vector3.Forward;
        vertices =
        [
            new VertexPositionNormalTexture(new Vector3(-0.5f, -0.5f, 0f), n, new Vector2(0f, 1f)),
            new VertexPositionNormalTexture(new Vector3(0.5f, -0.5f, 0f), n, new Vector2(1f, 1f)),
            new VertexPositionNormalTexture(new Vector3(0.5f, 0.5f, 0f), n, new Vector2(1f, 0f)),
            new VertexPositionNormalTexture(new Vector3(-0.5f, 0.5f, 0f), n, new Vector2(0f, 0f))
        ];
        indices = [0, 1, 2, 0, 2, 3];
    }

    private static void AddFace(
        List<VertexPositionNormalTexture> vertices,
        List<short> indices,
        Vector3 a,
        Vector3 b,
        Vector3 c,
        Vector3 d,
        Vector3 normal)
    {
        short start = (short)vertices.Count;
        vertices.Add(new VertexPositionNormalTexture(a, normal, Vector2.Zero));
        vertices.Add(new VertexPositionNormalTexture(b, normal, Vector2.UnitX));
        vertices.Add(new VertexPositionNormalTexture(c, normal, Vector2.One));
        vertices.Add(new VertexPositionNormalTexture(d, normal, Vector2.UnitY));
        indices.Add(start);
        indices.Add((short)(start + 1));
        indices.Add((short)(start + 2));
        indices.Add(start);
        indices.Add((short)(start + 2));
        indices.Add((short)(start + 3));
    }
}
