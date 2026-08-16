using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using SmashingEditor.Core.Scenes;

namespace SmashingEditor.App;

/// <summary>
/// Draws mesh cubes and sprite quads from shared buffers. Geometry is unit-sized and sits on
/// local y = 0; each object supplies its world matrix.
/// </summary>
internal sealed class PlaceholderRenderer : IDisposable
{
    private static readonly Color MeshColor = new(214, 122, 64);
    private static readonly Color SpriteColor = new(72, 168, 196);
    private static readonly Color SelectionColor = new(250, 220, 80);
    private static readonly Color MissingColor = new(220, 64, 96);
    private static readonly Color PendingColor = new(160, 160, 168);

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
        IReadOnlyList<string> selectedIds,
        Vector3 cameraPosition,
        Matrix view,
        Matrix projection,
        Func<SceneObject, PreviewSlot>? preview = null,
        float pixelsPerUnit = 100f)
    {
        graphicsDevice.DepthStencilState = DepthStencilState.Default;
        graphicsDevice.BlendState = BlendState.Opaque;
        graphicsDevice.SamplerStates[0] = SamplerState.LinearClamp;

        _litEffect.View = view;
        _litEffect.Projection = projection;
        _lineEffect.View = view;
        _lineEffect.Projection = projection;
        _lineEffect.World = Matrix.Identity;

        List<SceneObject> selected = [];
        _sprites.Clear();

        for (int i = 0; i < objects.Count; i++)
        {
            SceneObject obj = objects[i];
            if (!obj.Render.Visible)
            {
                continue;
            }

            if (ContainsId(selectedIds, obj.Id))
            {
                selected.Add(obj);
            }

            if (obj.Kind == SceneObjectKind.Sprite)
            {
                _sprites.Add(obj);
                continue;
            }

            PreviewSlot slot = preview?.Invoke(obj) ?? PreviewSlot.Unassigned;
            DrawMesh(graphicsDevice, obj, slot, cameraPosition);
        }

        Vector3Data camera = ObjectTransform.FromXna(cameraPosition);
        _sprites.Sort((left, right) => SpriteDrawOrder.Compare(left, right, camera));
        graphicsDevice.RasterizerState = RasterizerState.CullNone;
        graphicsDevice.DepthStencilState = DepthStencilState.DepthRead;
        graphicsDevice.BlendState = BlendState.AlphaBlend;
        for (int i = 0; i < _sprites.Count; i++)
        {
            graphicsDevice.SamplerStates[0] = SamplerFor(_sprites[i].Render.Filter);
            PreviewSlot slot = preview?.Invoke(_sprites[i]) ?? PreviewSlot.Unassigned;
            DrawSprite(graphicsDevice, _sprites[i], slot, cameraPosition, pixelsPerUnit);
        }

        graphicsDevice.BlendState = BlendState.Opaque;
        graphicsDevice.DepthStencilState = DepthStencilState.Default;
        for (int i = 0; i < selected.Count; i++)
        {
            PreviewSlot selectedSlot = preview?.Invoke(selected[i]) ?? PreviewSlot.Unassigned;
            DrawSelection(graphicsDevice, selected[i], selectedSlot, cameraPosition, pixelsPerUnit);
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

    private void DrawMesh(GraphicsDevice graphicsDevice, SceneObject obj, PreviewSlot slot, Vector3 cameraPosition)
    {
        graphicsDevice.RasterizerState = RasterizerState.CullCounterClockwise;
        graphicsDevice.BlendState = BlendState.Opaque;
        graphicsDevice.DepthStencilState = DepthStencilState.Default;
        _litEffect.World = ObjectTransform.WorldMatrix(
            obj,
            cameraPosition,
            ObjectTransform.VisualScale(obj, null, 1f, slot.PipelineScale));
        _litEffect.LightingEnabled = true;

        if (slot.Status == PreviewStatus.Ready && slot.Mesh is GpuMesh mesh)
        {
            _litEffect.TextureEnabled = mesh.Diffuse is not null;
            _litEffect.Texture = mesh.Diffuse;
            _litEffect.DiffuseColor = Vector3.One;
            DrawIndexed(graphicsDevice, _litEffect, mesh.Vertices, mesh.Indices, mesh.PrimitiveCount);
            _litEffect.Texture = null;
            _litEffect.TextureEnabled = false;
            return;
        }

        _litEffect.TextureEnabled = false;
        _litEffect.DiffuseColor = PlaceholderTint(slot, MeshColor).ToVector3();
        if (obj.Shape == MeshShape.Sphere)
        {
            DrawIndexed(graphicsDevice, _litEffect, _sphereVertices, _sphereIndices, _spherePrimitives);
        }
        else
        {
            DrawIndexed(graphicsDevice, _litEffect, _cubeVertices, _cubeIndices, 12);
        }
    }

    private void DrawSprite(
        GraphicsDevice graphicsDevice,
        SceneObject obj,
        PreviewSlot slot,
        Vector3 cameraPosition,
        float pixelsPerUnit)
    {
        Vector3 scale = ObjectTransform.VisualScale(
            obj,
            slot.Status == PreviewStatus.Ready ? slot.PixelSize : null,
            pixelsPerUnit);
        _litEffect.World = ObjectTransform.WorldMatrix(obj, cameraPosition, scale);
        _litEffect.LightingEnabled = false;

        if (slot.Status == PreviewStatus.Ready && slot.Texture is Texture2D texture)
        {
            _litEffect.TextureEnabled = true;
            _litEffect.Texture = texture;
            _litEffect.DiffuseColor = Vector3.One;
            DrawIndexed(graphicsDevice, _litEffect, _quadVertices, _quadIndices, 2);
            _litEffect.Texture = null;
            _litEffect.TextureEnabled = false;
            _litEffect.LightingEnabled = true;
            return;
        }

        _litEffect.TextureEnabled = false;
        _litEffect.DiffuseColor = PlaceholderTint(slot, SpriteColor).ToVector3();
        DrawIndexed(graphicsDevice, _litEffect, _quadVertices, _quadIndices, 2);
        _litEffect.LightingEnabled = true;
    }

    private static Color PlaceholderTint(PreviewSlot slot, Color assignedEmpty) => slot.Status switch
    {
        PreviewStatus.Failed => MissingColor,
        PreviewStatus.Pending => PendingColor,
        _ => assignedEmpty
    };

    private static SamplerState SamplerFor(SpriteFilter filter) =>
        filter == SpriteFilter.Linear ? SamplerState.LinearClamp : SamplerState.PointClamp;

    private void DrawSelection(
        GraphicsDevice graphicsDevice,
        SceneObject selected,
        PreviewSlot slot,
        Vector3 cameraPosition,
        float pixelsPerUnit)
    {
        Vector3 scale = ObjectTransform.VisualScale(
            selected,
            slot.Status == PreviewStatus.Ready ? slot.PixelSize : null,
            pixelsPerUnit,
            slot.PipelineScale);
        Vector3[] corners = ObjectTransform.WorldCorners(selected, cameraPosition, scale, slot.LocalBounds);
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
        // Quad in XY, facing local −Z (MonoGame Forward). V = 0 is the top of the texture.
        Vector3 n = Vector3.Forward;
        vertices =
        [
            new VertexPositionNormalTexture(new Vector3(-0.5f, 0f, 0f), n, new Vector2(0f, 1f)),
            new VertexPositionNormalTexture(new Vector3(0.5f, 0f, 0f), n, new Vector2(1f, 1f)),
            new VertexPositionNormalTexture(new Vector3(0.5f, 1f, 0f), n, new Vector2(1f, 0f)),
            new VertexPositionNormalTexture(new Vector3(-0.5f, 1f, 0f), n, new Vector2(0f, 0f))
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

    private static bool ContainsId(IReadOnlyList<string> ids, string id)
    {
        for (int i = 0; i < ids.Count; i++)
        {
            if (ids[i] == id)
            {
                return true;
            }
        }

        return false;
    }
}
