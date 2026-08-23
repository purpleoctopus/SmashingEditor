using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace SmashingEditor.App;

/// <summary>
/// Reference grid on the ground plane. Geometry is built once at construction; the ground height
/// is applied per draw through the world matrix so changing it never rebuilds the buffer.
/// </summary>
public sealed class GridRenderer : IDisposable
{
    private static readonly Color MinorLine = new(58, 58, 68);
    private static readonly Color MajorLine = new(92, 92, 106);
    private static readonly Color AxisX = new(168, 74, 74);
    private static readonly Color AxisZ = new(74, 96, 168);

    private const int MajorLineEvery = 5;

    public const int DefaultHalfExtentInCells = 24;

    public const float DefaultCellSize = 1f;

    public static float DefaultWidth => DefaultHalfExtentInCells * 2f * DefaultCellSize;

    /// <summary>Camera frustum marker depth: half of <see cref="DefaultWidth"/>.</summary>
    public static float CameraFrustumDepth => DefaultWidth * 0.5f;

    private readonly VertexBuffer _vertexBuffer;
    private readonly BasicEffect _effect;
    private readonly int _lineCount;

    public GridRenderer(GraphicsDevice graphicsDevice, int halfExtentInCells = DefaultHalfExtentInCells, float cellSize = DefaultCellSize)
    {
        CellSize = cellSize;

        float extent = halfExtentInCells * cellSize;
        List<VertexPositionColor> vertices = new((halfExtentInCells * 2 + 1) * 4);

        for (int cell = -halfExtentInCells; cell <= halfExtentInCells; cell++)
        {
            float offset = cell * cellSize;
            Color lineColor = cell % MajorLineEvery == 0 ? MajorLine : MinorLine;

            // Line parallel to Z; at x = 0 it is the Z axis itself.
            Color alongZ = cell == 0 ? AxisZ : lineColor;
            vertices.Add(new VertexPositionColor(new Vector3(offset, 0f, -extent), alongZ));
            vertices.Add(new VertexPositionColor(new Vector3(offset, 0f, extent), alongZ));

            // Line parallel to X; at z = 0 it is the X axis itself.
            Color alongX = cell == 0 ? AxisX : lineColor;
            vertices.Add(new VertexPositionColor(new Vector3(-extent, 0f, offset), alongX));
            vertices.Add(new VertexPositionColor(new Vector3(extent, 0f, offset), alongX));
        }

        _lineCount = vertices.Count / 2;

        _vertexBuffer = new VertexBuffer(
            graphicsDevice,
            VertexPositionColor.VertexDeclaration,
            vertices.Count,
            BufferUsage.WriteOnly);

        _vertexBuffer.SetData(vertices.ToArray());

        _effect = new BasicEffect(graphicsDevice)
        {
            VertexColorEnabled = true,
            LightingEnabled = false,
            TextureEnabled = false
        };
    }

    public float CellSize { get; }

    public void Draw(GraphicsDevice graphicsDevice, Matrix view, Matrix projection, float groundY)
    {
        graphicsDevice.DepthStencilState = DepthStencilState.Default;
        graphicsDevice.RasterizerState = RasterizerState.CullNone;
        graphicsDevice.BlendState = BlendState.Opaque;

        _effect.World = Matrix.CreateTranslation(0f, groundY, 0f);
        _effect.View = view;
        _effect.Projection = projection;

        graphicsDevice.SetVertexBuffer(_vertexBuffer);

        foreach (EffectPass pass in _effect.CurrentTechnique.Passes)
        {
            pass.Apply();
            graphicsDevice.DrawPrimitives(PrimitiveType.LineList, 0, _lineCount);
        }
    }

    public void Dispose()
    {
        _vertexBuffer.Dispose();
        _effect.Dispose();
    }
}
