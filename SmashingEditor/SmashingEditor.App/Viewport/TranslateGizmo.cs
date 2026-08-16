using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace SmashingEditor.App;

public enum GizmoAxis
{
    None,
    X,
    Y,
    Z,
    All
}

public enum GizmoMode
{
    Translate,
    Rotate,
    Scale
}

/// <summary>
/// World-axis translate handles on the selection. Size tracks camera distance so the arrows stay
/// pickable when zoomed. Drawn without depth so a mesh cannot hide its own gizmo.
/// </summary>
public sealed class TranslateGizmo : IDisposable
{
    private static readonly Color ColorX = new(220, 56, 56);
    private static readonly Color ColorY = new(56, 196, 72);
    private static readonly Color ColorZ = new(64, 120, 232);
    private static readonly Color ColorCenter = new(230, 230, 236);

    private const int ConeSegments = 10;
    private const float ShaftStart = 0.12f;
    private const float ShaftEnd = 0.72f;
    private const float ShaftRadius = 0.03f;
    private const float ConeRadius = 0.09f;
    private const float PickRadius = 0.14f;
    private const float SizeOverDistance = 0.16f;
    private const float MinSize = 0.7f;
    private const float MaxSize = 10f;

    private readonly VertexBuffer _arrowVertices;
    private readonly IndexBuffer _arrowIndices;
    private readonly VertexBuffer _centerVertices;
    private readonly IndexBuffer _centerIndices;
    private readonly BasicEffect _effect;
    private readonly BasicEffect _lineEffect;
    private readonly int _arrowPrimitiveCount;
    private readonly int _centerPrimitiveCount;

    public TranslateGizmo(GraphicsDevice graphicsDevice)
    {
        BuildArrow(out VertexPositionNormalTexture[] arrowVerts, out short[] arrowInds);
        _arrowVertices = CreateVertexBuffer(graphicsDevice, arrowVerts);
        _arrowIndices = CreateIndexBuffer(graphicsDevice, arrowInds);
        _arrowPrimitiveCount = arrowInds.Length / 3;

        BuildCube(out VertexPositionNormalTexture[] cubeVerts, out short[] cubeInds, 0.06f);
        _centerVertices = CreateVertexBuffer(graphicsDevice, cubeVerts);
        _centerIndices = CreateIndexBuffer(graphicsDevice, cubeInds);
        _centerPrimitiveCount = cubeInds.Length / 3;

        _effect = new BasicEffect(graphicsDevice)
        {
            LightingEnabled = true,
            TextureEnabled = false,
            VertexColorEnabled = false
        };
        _effect.EnableDefaultLighting();
        _effect.AmbientLightColor = new Vector3(0.4f);

        _lineEffect = new BasicEffect(graphicsDevice)
        {
            LightingEnabled = false,
            TextureEnabled = false,
            VertexColorEnabled = true
        };
    }

    public GizmoMode Mode { get; set; } = GizmoMode.Translate;

    public GizmoAxis Hovered { get; private set; }

    public GizmoAxis Dragging { get; private set; }

    public static float SizeAt(Vector3 origin, Vector3 cameraPosition)
    {
        float distance = Vector3.Distance(origin, cameraPosition);
        return Math.Clamp(distance * SizeOverDistance, MinSize, MaxSize);
    }

    public static Vector3 AxisVector(GizmoAxis axis) => axis switch
    {
        GizmoAxis.X => Vector3.Right,
        GizmoAxis.Y => Vector3.Up,
        GizmoAxis.Z => Vector3.Backward, // (0,0,1) in MonoGame
        _ => Vector3.Zero
    };

    public GizmoAxis HitTest(Ray ray, Vector3 origin, Vector3 cameraPosition) => Mode switch
    {
        GizmoMode.Rotate => HitTestRotate(ray, origin, cameraPosition),
        GizmoMode.Scale => HitTestScale(ray, origin, cameraPosition),
        _ => HitTestTranslate(ray, origin, cameraPosition)
    };

    private GizmoAxis HitTestTranslate(Ray ray, Vector3 origin, Vector3 cameraPosition)
    {
        float size = SizeAt(origin, cameraPosition);
        float radius = PickRadius * size;
        float best = float.MaxValue;
        GizmoAxis hit = GizmoAxis.None;

        TryAxis(GizmoAxis.X);
        TryAxis(GizmoAxis.Y);
        TryAxis(GizmoAxis.Z);
        return hit;

        void TryAxis(GizmoAxis axis)
        {
            Vector3 direction = AxisVector(axis);
            Vector3 start = origin + direction * (ShaftStart * size);
            Vector3 end = origin + direction * size;
            if (!TryRaySegmentDistance(ray, start, end, out float distSq, out _))
            {
                return;
            }

            if (distSq <= radius * radius && distSq < best)
            {
                best = distSq;
                hit = axis;
            }
        }
    }

    public bool TryContinueRotate(Ray ray, Vector3 origin, out float degreesFromStart)
    {
        degreesFromStart = 0f;
        if (Dragging is GizmoAxis.None or GizmoAxis.All)
        {
            return false;
        }

        if (!TryRingAngle(ray, origin, AxisVector(Dragging), out float angle))
        {
            return false;
        }

        degreesFromStart = MathHelper.ToDegrees(angle - _dragParameter);
        return float.IsFinite(degreesFromStart);
    }

    public bool TryContinueScale(Ray ray, Vector3 origin, Vector3 cameraPosition, out float factor)
    {
        factor = 1f;
        if (Dragging == GizmoAxis.None)
        {
            return false;
        }

        if (Dragging == GizmoAxis.All)
        {
            if (!TryViewPlaneHit(ray, origin, cameraPosition, out Vector3 hit))
            {
                return false;
            }

            float now = Vector3.Distance(hit, origin);
            if (_dragParameter < 1e-4f)
            {
                return false;
            }

            factor = Math.Clamp(now / _dragParameter, 0.05f, 20f);
            return true;
        }

        Vector3 axis = AxisVector(Dragging);
        if (!TryAxisParameter(ray, origin, axis, out float t))
        {
            return false;
        }

        float size = SizeAt(origin, cameraPosition);
        float delta = t - _dragParameter;
        factor = Math.Clamp(1f + delta / size, 0.05f, 20f);
        return true;
    }

    public bool TryBeginDrag(Ray ray, Vector3 origin, Vector3 cameraPosition, out float axisParameter)
    {
        axisParameter = 0f;
        GizmoAxis axis = HitTest(ray, origin, cameraPosition);
        if (axis == GizmoAxis.None)
        {
            Hovered = GizmoAxis.None;
            return false;
        }

        if (Mode == GizmoMode.Rotate)
        {
            if (!TryRingAngle(ray, origin, AxisVector(axis), out axisParameter))
            {
                return false;
            }
        }
        else if (Mode == GizmoMode.Scale && axis == GizmoAxis.All)
        {
            if (!TryViewPlaneHit(ray, origin, cameraPosition, out Vector3 hit))
            {
                return false;
            }

            axisParameter = Vector3.Distance(hit, origin);
            if (axisParameter < 1e-4f)
            {
                return false;
            }
        }
        else if (!TryAxisParameter(ray, origin, AxisVector(axis), out axisParameter))
        {
            return false;
        }

        Dragging = axis;
        Hovered = axis;
        return true;
    }

    public bool TryContinueDrag(Ray ray, Vector3 dragOrigin, out Vector3 position)
    {
        position = dragOrigin;
        if (Dragging == GizmoAxis.None)
        {
            return false;
        }

        Vector3 axis = AxisVector(Dragging);
        if (!TryAxisParameter(ray, dragOrigin, axis, out float t))
        {
            return false;
        }

        position = dragOrigin + axis * (t - _dragParameter);
        return true;
    }

    public void CaptureDragParameter(float axisParameter) => _dragParameter = axisParameter;

    public void EndDrag() => Dragging = GizmoAxis.None;

    public void SetHover(GizmoAxis axis)
    {
        if (Dragging == GizmoAxis.None)
        {
            Hovered = axis;
        }
    }

    public void Draw(
        GraphicsDevice graphicsDevice,
        Vector3 origin,
        Vector3 cameraPosition,
        Matrix view,
        Matrix projection)
    {
        float size = SizeAt(origin, cameraPosition);

        graphicsDevice.DepthStencilState = DepthStencilState.None;
        graphicsDevice.BlendState = BlendState.Opaque;
        graphicsDevice.RasterizerState = RasterizerState.CullCounterClockwise;

        _effect.View = view;
        _effect.Projection = projection;

        if (Mode == GizmoMode.Translate)
        {
            DrawArrow(graphicsDevice, origin, size, GizmoAxis.X, ColorX);
            DrawArrow(graphicsDevice, origin, size, GizmoAxis.Y, ColorY);
            DrawArrow(graphicsDevice, origin, size, GizmoAxis.Z, ColorZ);
            _effect.World = Matrix.CreateScale(size) * Matrix.CreateTranslation(origin);
            _effect.DiffuseColor = ColorCenter.ToVector3();
            DrawIndexed(graphicsDevice, _centerVertices, _centerIndices, _centerPrimitiveCount);
        }
        else if (Mode == GizmoMode.Rotate)
        {
            DrawRing(graphicsDevice, origin, size, GizmoAxis.X, ColorX, view, projection);
            DrawRing(graphicsDevice, origin, size, GizmoAxis.Y, ColorY, view, projection);
            DrawRing(graphicsDevice, origin, size, GizmoAxis.Z, ColorZ, view, projection);
        }
        else
        {
            DrawScaleHandle(graphicsDevice, origin, size, GizmoAxis.X, ColorX);
            DrawScaleHandle(graphicsDevice, origin, size, GizmoAxis.Y, ColorY);
            DrawScaleHandle(graphicsDevice, origin, size, GizmoAxis.Z, ColorZ);
            bool highlight = Hovered == GizmoAxis.All || Dragging == GizmoAxis.All;
            _effect.DiffuseColor = highlight
                ? Vector3.Lerp(ColorCenter.ToVector3(), Vector3.One, 0.45f)
                : ColorCenter.ToVector3();
            float cube = highlight ? size * 1.12f : size;
            _effect.World = Matrix.CreateScale(cube) * Matrix.CreateTranslation(origin);
            DrawIndexed(graphicsDevice, _centerVertices, _centerIndices, _centerPrimitiveCount);
        }
    }

    public void Dispose()
    {
        _arrowVertices.Dispose();
        _arrowIndices.Dispose();
        _centerVertices.Dispose();
        _centerIndices.Dispose();
        _effect.Dispose();
        _lineEffect.Dispose();
    }

    private float _dragParameter;

    private const float RingRadius = 0.82f;
    private const int RingSegments = 48;

    private GizmoAxis HitTestRotate(Ray ray, Vector3 origin, Vector3 cameraPosition)
    {
        float size = SizeAt(origin, cameraPosition);
        float radius = RingRadius * size;
        float thickness = PickRadius * size;
        float best = float.MaxValue;
        GizmoAxis hit = GizmoAxis.None;
        TryRing(GizmoAxis.X);
        TryRing(GizmoAxis.Y);
        TryRing(GizmoAxis.Z);
        return hit;

        void TryRing(GizmoAxis axis)
        {
            Vector3 normal = AxisVector(axis);
            if (!TryPlaneHit(ray, origin, normal, out Vector3 point, out float rayT))
            {
                return;
            }

            float error = MathF.Abs(Vector3.Distance(point, origin) - radius);
            if (error <= thickness && error < best)
            {
                best = error;
                hit = axis;
                _ = rayT;
            }
        }
    }

    private GizmoAxis HitTestScale(Ray ray, Vector3 origin, Vector3 cameraPosition)
    {
        float size = SizeAt(origin, cameraPosition);
        float handle = PickRadius * size;
        float best = float.MaxValue;
        GizmoAxis hit = GizmoAxis.None;

        TryHandle(GizmoAxis.All, origin);
        TryHandle(GizmoAxis.X, origin + AxisVector(GizmoAxis.X) * (ShaftEnd * size));
        TryHandle(GizmoAxis.Y, origin + AxisVector(GizmoAxis.Y) * (ShaftEnd * size));
        TryHandle(GizmoAxis.Z, origin + AxisVector(GizmoAxis.Z) * (ShaftEnd * size));
        return hit;

        void TryHandle(GizmoAxis axis, Vector3 position)
        {
            BoundingSphere sphere = new(position, handle);
            float? distance = ray.Intersects(sphere);
            if (distance is float d && d < best)
            {
                best = d;
                hit = axis;
            }
        }
    }

    private void DrawRing(
        GraphicsDevice graphicsDevice,
        Vector3 origin,
        float size,
        GizmoAxis axis,
        Color color,
        Matrix view,
        Matrix projection)
    {
        Vector3 normal = AxisVector(axis);
        Vector3 tangent = StableTangent(normal);
        Vector3 binormal = Vector3.Cross(normal, tangent);
        float radius = RingRadius * size;
        bool highlight = Hovered == axis || Dragging == axis;
        Color draw = highlight ? Color.Lerp(color, Color.White, 0.45f) : color;
        VertexPositionColor[] verts = new VertexPositionColor[RingSegments + 1];
        for (int i = 0; i <= RingSegments; i++)
        {
            float a = i * MathHelper.TwoPi / RingSegments;
            Vector3 p = origin + (tangent * MathF.Cos(a) + binormal * MathF.Sin(a)) * radius;
            verts[i] = new VertexPositionColor(p, draw);
        }

        _lineEffect.View = view;
        _lineEffect.Projection = projection;
        _lineEffect.World = Matrix.Identity;
        foreach (EffectPass pass in _lineEffect.CurrentTechnique.Passes)
        {
            pass.Apply();
            graphicsDevice.DrawUserPrimitives(PrimitiveType.LineStrip, verts, 0, RingSegments);
        }
    }

    private void DrawScaleHandle(GraphicsDevice graphicsDevice, Vector3 origin, float size, GizmoAxis axis, Color color)
    {
        bool highlight = Hovered == axis || Dragging == axis;
        Vector3 tip = origin + AxisVector(axis) * (ShaftEnd * size);
        _effect.DiffuseColor = highlight ? Vector3.Lerp(color.ToVector3(), Vector3.One, 0.45f) : color.ToVector3();
        float scale = highlight ? size * 1.15f : size;
        _effect.World = Matrix.CreateScale(scale) * Matrix.CreateTranslation(tip);
        DrawIndexed(graphicsDevice, _centerVertices, _centerIndices, _centerPrimitiveCount);
    }

    private static bool TryRingAngle(Ray ray, Vector3 origin, Vector3 axis, out float angle)
    {
        angle = 0f;
        if (!TryPlaneHit(ray, origin, axis, out Vector3 point, out _))
        {
            return false;
        }

        Vector3 radial = point - origin;
        if (radial.LengthSquared() < 1e-10f)
        {
            return false;
        }

        Vector3 tangent = StableTangent(axis);
        Vector3 binormal = Vector3.Cross(axis, tangent);
        angle = MathF.Atan2(Vector3.Dot(radial, binormal), Vector3.Dot(radial, tangent));
        return float.IsFinite(angle);
    }

    private static bool TryViewPlaneHit(Ray ray, Vector3 origin, Vector3 cameraPosition, out Vector3 point)
    {
        Vector3 normal = cameraPosition - origin;
        if (normal.LengthSquared() < 1e-10f)
        {
            point = origin;
            return false;
        }

        return TryPlaneHit(ray, origin, Vector3.Normalize(normal), out point, out _);
    }

    private static bool TryPlaneHit(Ray ray, Vector3 origin, Vector3 normal, out Vector3 point, out float rayT)
    {
        point = origin;
        rayT = 0f;
        float denom = Vector3.Dot(ray.Direction, normal);
        if (MathF.Abs(denom) < 1e-5f)
        {
            return false;
        }

        rayT = Vector3.Dot(origin - ray.Position, normal) / denom;
        if (rayT < 0f)
        {
            return false;
        }

        point = ray.Position + ray.Direction * rayT;
        return true;
    }

    private static Vector3 StableTangent(Vector3 axis)
    {
        Vector3 up = MathF.Abs(Vector3.Dot(axis, Vector3.Up)) > 0.9f ? Vector3.Right : Vector3.Up;
        return Vector3.Normalize(Vector3.Cross(up, axis));
    }

    private void DrawArrow(GraphicsDevice graphicsDevice, Vector3 origin, float size, GizmoAxis axis, Color color)
    {
        bool highlight = Hovered == axis || Dragging == axis;
        float scale = highlight ? size * 1.08f : size;
        _effect.DiffuseColor = highlight ? Vector3.Lerp(color.ToVector3(), Vector3.One, 0.45f) : color.ToVector3();
        _effect.World = Matrix.CreateScale(scale) * AxisRotation(axis) * Matrix.CreateTranslation(origin);
        DrawIndexed(graphicsDevice, _arrowVertices, _arrowIndices, _arrowPrimitiveCount);
    }

    private void DrawIndexed(GraphicsDevice graphicsDevice, VertexBuffer vertices, IndexBuffer indices, int primitiveCount)
    {
        graphicsDevice.SetVertexBuffer(vertices);
        graphicsDevice.Indices = indices;
        foreach (EffectPass pass in _effect.CurrentTechnique.Passes)
        {
            pass.Apply();
            graphicsDevice.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, primitiveCount);
        }
    }

    private static Matrix AxisRotation(GizmoAxis axis) => axis switch
    {
        GizmoAxis.X => Matrix.CreateRotationZ(-MathHelper.PiOver2),
        GizmoAxis.Z => Matrix.CreateRotationX(MathHelper.PiOver2),
        _ => Matrix.Identity
    };

    /// <summary>
    /// Parameter <c>t</c> on the infinite line <c>origin + t * axis</c> closest to the ray.
    /// Fails when the ray is nearly parallel to the axis, so a head-on drag does not jump.
    /// </summary>
    public static bool TryAxisParameter(Ray ray, Vector3 origin, Vector3 axis, out float t)
    {
        t = 0f;
        Vector3 w0 = origin - ray.Position;
        float b = Vector3.Dot(axis, ray.Direction);
        float c = Vector3.Dot(ray.Direction, ray.Direction);
        float denom = c - b * b;
        if (denom < 1e-6f)
        {
            return false;
        }

        float d = Vector3.Dot(axis, w0);
        float e = Vector3.Dot(ray.Direction, w0);
        t = (b * e - c * d) / denom;
        return float.IsFinite(t);
    }

    private static bool TryRaySegmentDistance(Ray ray, Vector3 a, Vector3 b, out float distanceSquared, out float rayT)
    {
        Vector3 u = b - a;
        Vector3 v = ray.Direction;
        Vector3 w = a - ray.Position;
        float uu = Vector3.Dot(u, u);
        float uv = Vector3.Dot(u, v);
        float vv = Vector3.Dot(v, v);
        float wu = Vector3.Dot(w, u);
        float wv = Vector3.Dot(w, v);
        float denom = uu * vv - uv * uv;

        float s;
        float t;
        if (denom < 1e-10f)
        {
            s = 0f;
            t = wv > 0f ? wv / vv : 0f;
        }
        else
        {
            s = (uv * wv - vv * wu) / denom;
            t = (uu * wv - uv * wu) / denom;
        }

        s = Math.Clamp(s, 0f, 1f);
        t = MathF.Max(t, 0f);
        Vector3 closestSeg = a + u * s;
        Vector3 closestRay = ray.Position + v * t;
        distanceSquared = Vector3.DistanceSquared(closestSeg, closestRay);
        rayT = t;
        return true;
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

    private static void BuildArrow(out VertexPositionNormalTexture[] vertices, out short[] indices)
    {
        List<VertexPositionNormalTexture> verts = [];
        List<short> inds = [];

        AddPrism(verts, inds, ShaftStart, ShaftEnd, ShaftRadius);
        AddCone(verts, inds, ShaftEnd, 1f, ConeRadius);

        vertices = [.. verts];
        indices = [.. inds];
    }

    private static void BuildCube(out VertexPositionNormalTexture[] vertices, out short[] indices, float half)
    {
        List<VertexPositionNormalTexture> verts = [];
        List<short> inds = [];
        Vector3 lbf = new(-half, -half, half);
        Vector3 rbf = new(half, -half, half);
        Vector3 rtf = new(half, half, half);
        Vector3 ltf = new(-half, half, half);
        Vector3 lbb = new(-half, -half, -half);
        Vector3 rbb = new(half, -half, -half);
        Vector3 rtb = new(half, half, -half);
        Vector3 ltb = new(-half, half, -half);
        AddFace(verts, inds, lbf, rbf, rtf, ltf, Vector3.Forward);
        AddFace(verts, inds, rbb, lbb, ltb, rtb, Vector3.Backward);
        AddFace(verts, inds, lbb, lbf, ltf, ltb, Vector3.Left);
        AddFace(verts, inds, rbf, rbb, rtb, rtf, Vector3.Right);
        AddFace(verts, inds, ltf, rtf, rtb, ltb, Vector3.Up);
        AddFace(verts, inds, lbb, rbb, rbf, lbf, Vector3.Down);
        vertices = [.. verts];
        indices = [.. inds];
    }

    private static void AddPrism(List<VertexPositionNormalTexture> verts, List<short> inds, float y0, float y1, float radius)
    {
        for (int i = 0; i < 4; i++)
        {
            float a0 = i * MathHelper.PiOver2;
            float a1 = (i + 1) * MathHelper.PiOver2;
            Vector3 n = Vector3.Normalize(new Vector3(MathF.Cos(a0 + MathHelper.PiOver4), 0f, MathF.Sin(a0 + MathHelper.PiOver4)));
            Vector3 p00 = new(MathF.Cos(a0) * radius, y0, MathF.Sin(a0) * radius);
            Vector3 p10 = new(MathF.Cos(a1) * radius, y0, MathF.Sin(a1) * radius);
            Vector3 p11 = new(MathF.Cos(a1) * radius, y1, MathF.Sin(a1) * radius);
            Vector3 p01 = new(MathF.Cos(a0) * radius, y1, MathF.Sin(a0) * radius);
            AddFace(verts, inds, p00, p10, p11, p01, n);
        }
    }

    private static void AddCone(List<VertexPositionNormalTexture> verts, List<short> inds, float yBase, float yTip, float radius)
    {
        Vector3 tip = new(0f, yTip, 0f);
        for (int i = 0; i < ConeSegments; i++)
        {
            float a0 = i * MathHelper.TwoPi / ConeSegments;
            float a1 = (i + 1) * MathHelper.TwoPi / ConeSegments;
            Vector3 p0 = new(MathF.Cos(a0) * radius, yBase, MathF.Sin(a0) * radius);
            Vector3 p1 = new(MathF.Cos(a1) * radius, yBase, MathF.Sin(a1) * radius);
            Vector3 n = Vector3.Normalize(Vector3.Cross(p0 - tip, p1 - tip));
            short start = (short)verts.Count;
            verts.Add(new VertexPositionNormalTexture(tip, n, Vector2.Zero));
            verts.Add(new VertexPositionNormalTexture(p0, n, Vector2.UnitX));
            verts.Add(new VertexPositionNormalTexture(p1, n, Vector2.One));
            inds.Add(start);
            inds.Add((short)(start + 1));
            inds.Add((short)(start + 2));
        }
    }

    private static void AddFace(
        List<VertexPositionNormalTexture> verts,
        List<short> inds,
        Vector3 a,
        Vector3 b,
        Vector3 c,
        Vector3 d,
        Vector3 normal)
    {
        short start = (short)verts.Count;
        verts.Add(new VertexPositionNormalTexture(a, normal, Vector2.Zero));
        verts.Add(new VertexPositionNormalTexture(b, normal, Vector2.UnitX));
        verts.Add(new VertexPositionNormalTexture(c, normal, Vector2.One));
        verts.Add(new VertexPositionNormalTexture(d, normal, Vector2.UnitY));
        inds.Add(start);
        inds.Add((short)(start + 1));
        inds.Add((short)(start + 2));
        inds.Add(start);
        inds.Add((short)(start + 2));
        inds.Add((short)(start + 3));
    }
}
