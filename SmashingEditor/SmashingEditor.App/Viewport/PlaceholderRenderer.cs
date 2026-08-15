using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using SmashingEditor.Core.Scenes;

namespace SmashingEditor.App;

/// <summary>
/// Draws mesh cubes and sprite quads from shared buffers. Geometry is unit-sized and sits on
/// local y = 0; each object supplies its world matrix.
/// </summary>
public sealed class PlaceholderRenderer : IDisposable
{
    private static readonly Color MeshColor = new(214, 122, 64);
    private static readonly Color SpriteColor = new(72, 168, 196);
    private static readonly Color SelectionColor = new(250, 220, 80);

    private static readonly int[] BoxEdges =
    [
        0, 1, 1, 2, 2, 3, 3, 0,
        4, 5, 5, 6, 6, 7, 7, 4,
        0, 4, 1, 5, 2, 6, 3, 7
    ];

    private readonly VertexBuffer _cubeVertices;
    private readonly IndexBuffer _cubeIndices;
    private readonly VertexBuffer _sphereVertices;
    private readonly IndexBuffer _sphereIndices;
    private readonly int _spherePrimitives;
    private readonly VertexBuffer _quadVertices;
    private readonly IndexBuffer _quadIndices;
    private readonly BasicEffect _litEffect;
    private readonly BasicEffect _lineEffect;
    private readonly VertexPositionColor[] _selectionLines = new VertexPositionColor[24];
    private readonly List<SceneObject> _sprites = [];

    public PlaceholderRenderer(GraphicsDevice graphicsDevice)
    {
        BuildCube(out VertexPositionNormalTexture[] cubeVerts, out short[] cubeInds);
        _cubeVertices = CreateVertexBuffer(graphicsDevice, cubeVerts);
        _cubeIndices = CreateIndexBuffer(graphicsDevice, cubeInds);

        BuildSphere(out VertexPositionNormalTexture[] sphereVerts, out short[] sphereInds);
        _sphereVertices = CreateVertexBuffer(graphicsDevice, sphereVerts);
        _sphereIndices = CreateIndexBuffer(graphicsDevice, sphereInds);
        _spherePrimitives = sphereInds.Length / 3;

        BuildQuad(out VertexPositionNormalTexture[] quadVerts, out short[] quadInds);
        _quadVertices = CreateVertexBuffer(graphicsDevice, quadVerts);
        _quadIndices = CreateIndexBuffer(graphicsDevice, quadInds);

        _litEffect = new BasicEffect(graphicsDevice)
        {
            LightingEnabled = true,
            TextureEnabled = false,
            VertexColorEnabled = false,
            PreferPerPixelLighting = false
        };
        _litEffect.EnableDefaultLighting();
        _litEffect.AmbientLightColor = new Vector3(0.28f);

        _lineEffect = new BasicEffect(graphicsDevice)
        {
            LightingEnabled = false,
            TextureEnabled = false,
            VertexColorEnabled = true
        };
    }

    public void Draw(
        GraphicsDevice graphicsDevice,
        IReadOnlyList<SceneObject> objects,
        string? selectedId,
        Vector3 cameraPosition,
        Matrix view,
        Matrix projection)
    {
        graphicsDevice.DepthStencilState = DepthStencilState.Default;
        graphicsDevice.BlendState = BlendState.Opaque;
        graphicsDevice.SamplerStates[0] = SamplerState.LinearClamp;

        _litEffect.View = view;
        _litEffect.Projection = projection;
        _lineEffect.View = view;
        _lineEffect.Projection = projection;
        _lineEffect.World = Matrix.Identity;

        SceneObject? selected = null;
        _sprites.Clear();

        for (int i = 0; i < objects.Count; i++)
        {
            SceneObject obj = objects[i];
            if (!obj.Render.Visible)
            {
                continue;
            }

            if (obj.Id == selectedId)
            {
                selected = obj;
            }

            if (obj.Kind == SceneObjectKind.Sprite)
            {
                _sprites.Add(obj);
                continue;
            }

            _litEffect.World = ObjectTransform.WorldMatrix(obj, cameraPosition);
            _litEffect.DiffuseColor = MeshColor.ToVector3();
            graphicsDevice.RasterizerState = RasterizerState.CullCounterClockwise;
            if (obj.Shape == MeshShape.Sphere)
            {
                DrawIndexed(graphicsDevice, _litEffect, _sphereVertices, _sphereIndices, _spherePrimitives);
            }
            else
            {
                DrawIndexed(graphicsDevice, _litEffect, _cubeVertices, _cubeIndices, 12);
            }
        }

        Vector3Data camera = ObjectTransform.FromXna(cameraPosition);
        _sprites.Sort((left, right) => SpriteDrawOrder.Compare(left, right, camera));
        graphicsDevice.RasterizerState = RasterizerState.CullNone;
        _litEffect.DiffuseColor = SpriteColor.ToVector3();
        for (int i = 0; i < _sprites.Count; i++)
        {
            _litEffect.World = ObjectTransform.WorldMatrix(_sprites[i], cameraPosition);
            DrawIndexed(graphicsDevice, _litEffect, _quadVertices, _quadIndices, 2);
        }

        if (selected is not null)
        {
            DrawSelection(graphicsDevice, selected, cameraPosition);
        }
    }

    public void Dispose()
    {
        _cubeVertices.Dispose();
        _cubeIndices.Dispose();
        _sphereVertices.Dispose();
        _sphereIndices.Dispose();
        _quadVertices.Dispose();
        _quadIndices.Dispose();
        _litEffect.Dispose();
        _lineEffect.Dispose();
    }

    private void DrawSelection(GraphicsDevice graphicsDevice, SceneObject selected, Vector3 cameraPosition)
    {
        // WorldCorners applies scale and rotation from WorldMatrix, so the wireframe matches
        // non-uniformly scaled and rotated objects rather than a unit box at the origin.
        Vector3[] corners = ObjectTransform.WorldCorners(selected, cameraPosition);
        for (int i = 0; i < BoxEdges.Length; i++)
        {
            _selectionLines[i] = new VertexPositionColor(corners[BoxEdges[i]], SelectionColor);
        }

        graphicsDevice.RasterizerState = RasterizerState.CullNone;
        graphicsDevice.DepthStencilState = DepthStencilState.Default;

        foreach (EffectPass pass in _lineEffect.CurrentTechnique.Passes)
        {
            pass.Apply();
            graphicsDevice.DrawUserPrimitives(PrimitiveType.LineList, _selectionLines, 0, 12);
        }
    }

    private static void DrawIndexed(
        GraphicsDevice graphicsDevice,
        BasicEffect effect,
        VertexBuffer vertices,
        IndexBuffer indices,
        int primitiveCount)
    {
        graphicsDevice.SetVertexBuffer(vertices);
        graphicsDevice.Indices = indices;

        foreach (EffectPass pass in effect.CurrentTechnique.Passes)
        {
            pass.Apply();
            graphicsDevice.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, primitiveCount);
        }
    }

    private static VertexBuffer CreateVertexBuffer(GraphicsDevice graphicsDevice, VertexPositionNormalTexture[] vertices)
    {
        VertexBuffer buffer = new(
            graphicsDevice,
            VertexPositionNormalTexture.VertexDeclaration,
            vertices.Length,
            BufferUsage.WriteOnly);
        buffer.SetData(vertices);
        return buffer;
    }

    private static IndexBuffer CreateIndexBuffer(GraphicsDevice graphicsDevice, short[] indices)
    {
        IndexBuffer buffer = new(graphicsDevice, IndexElementSize.SixteenBits, indices.Length, BufferUsage.WriteOnly);
        buffer.SetData(indices);
        return buffer;
    }

    private static void BuildCube(out VertexPositionNormalTexture[] vertices, out short[] indices)
    {
        // Bottom on y = 0, extent 1 on each axis, centered on x/z.
        Vector3 lbf = new(-0.5f, 0f, 0.5f);
        Vector3 rbf = new(0.5f, 0f, 0.5f);
        Vector3 rtf = new(0.5f, 1f, 0.5f);
        Vector3 ltf = new(-0.5f, 1f, 0.5f);
        Vector3 lbb = new(-0.5f, 0f, -0.5f);
        Vector3 rbb = new(0.5f, 0f, -0.5f);
        Vector3 rtb = new(0.5f, 1f, -0.5f);
        Vector3 ltb = new(-0.5f, 1f, -0.5f);

        List<VertexPositionNormalTexture> verts = new(24);
        List<short> inds = new(36);

        AddFace(verts, inds, lbf, rbf, rtf, ltf, Vector3.Forward);
        AddFace(verts, inds, rbb, lbb, ltb, rtb, Vector3.Backward);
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
        Vector3 center = new(0f, 0.5f, 0f);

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
        List<VertexPositionNormalTexture> verts = new(4);
        List<short> inds = new(6);
        AddFace(
            verts,
            inds,
            new Vector3(-0.5f, 0f, 0f),
            new Vector3(0.5f, 0f, 0f),
            new Vector3(0.5f, 1f, 0f),
            new Vector3(-0.5f, 1f, 0f),
            Vector3.Forward);

        vertices = [.. verts];
        indices = [.. inds];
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
