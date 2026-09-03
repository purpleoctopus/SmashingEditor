using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace SmashingEditor.App;

/// <summary>
/// Packs several shadow casters into one square depth atlas (Unity URP additional-shadow style).
/// Point lights keep the existing 4×2 cubemap layout inside a 4×2 tile block. Spot and
/// directional lights occupy one tile. VRAM stays one map; leftover lights light without a tile.
/// </summary>
internal static class ShadowAtlas
{
    public const int MinTile = 256;

    public const int PointColumns = ShadowProjection.CubeAtlasColumns;

    public const int PointRows = 2;

    public static int PointBlockWidth(int tile) => tile * PointColumns;

    public static int PointBlockHeight(int tile) => tile * PointRows;

    /// <summary>
    /// Largest tile that packs as many lights as possible (count first, then tile size).
    /// </summary>
    public static int Pack(
        ReadOnlySpan<bool> isPoint,
        int atlasSize,
        Span<Rectangle> dest,
        out int tileSize)
    {
        tileSize = MinTile;
        if (atlasSize < MinTile || dest.Length == 0 || isPoint.Length == 0)
        {
            return 0;
        }

        int bestCount = 0;
        int bestTile = MinTile;
        Rectangle[] scratch = new Rectangle[dest.Length];
        int maxTile = atlasSize / PointColumns;
        for (int tile = maxTile; tile >= MinTile; tile /= 2)
        {
            if (PointBlockWidth(tile) > atlasSize || PointBlockHeight(tile) > atlasSize)
            {
                continue;
            }

            int n = TryPack(isPoint, atlasSize, tile, scratch);
            if (n > bestCount || (n == bestCount && n > 0 && tile > bestTile))
            {
                bestCount = n;
                bestTile = tile;
                for (int i = 0; i < n; i++)
                {
                    dest[i] = scratch[i];
                }
            }
        }

        tileSize = bestCount == 0 ? MinTile : bestTile;
        return bestCount;
    }

    public static int TryPack(ReadOnlySpan<bool> isPoint, int atlasSize, int tile, Span<Rectangle> dest)
    {
        int x = 0;
        int y = 0;
        int rowH = 0;
        int n = 0;
        for (int i = 0; i < isPoint.Length && n < dest.Length; i++)
        {
            int w = isPoint[i] ? PointBlockWidth(tile) : tile;
            int h = isPoint[i] ? PointBlockHeight(tile) : tile;
            if (w > atlasSize || h > atlasSize)
            {
                break;
            }

            if (x > 0 && x + w > atlasSize)
            {
                x = 0;
                y += rowH;
                rowH = 0;
            }

            if (y + h > atlasSize)
            {
                break;
            }

            dest[n++] = new Rectangle(x, y, w, h);
            x += w;
            rowH = Math.Max(rowH, h);
        }

        return n;
    }

    public static Vector4 ToUv(Rectangle rect, int atlasSize)
    {
        float a = Math.Max(atlasSize, 1);
        return new Vector4(rect.X / a, rect.Y / a, rect.Width / a, rect.Height / a);
    }

    /// <summary>
    /// Point-face size inside a packed 4×2 block, as a fraction of that block's UV.
    /// Matches HLSL <c>float2(0.25, 0.5) * rect.zw</c>. A square per-light map used
    /// 0.25 on both axes; a 4×2 pack must not.
    /// </summary>
    public static Vector2 FaceUvScale => new(1f / PointColumns, 1f / PointRows);

    public static Vector4 FaceUv(Vector4 blockUv, int face)
    {
        int index = Math.Clamp(face, 0, ShadowProjection.CubeFaceCount - 1);
        int col = index % PointColumns;
        int row = index / PointColumns;
        Vector2 size = new(FaceUvScale.X * blockUv.Z, FaceUvScale.Y * blockUv.W);
        return new Vector4(
            blockUv.X + col * size.X,
            blockUv.Y + row * size.Y,
            size.X,
            size.Y);
    }

    public static Viewport FaceViewport(Rectangle pointBlock, int face)
    {
        int size = Math.Max(pointBlock.Width / PointColumns, 1);
        int index = Math.Clamp(face, 0, ShadowProjection.CubeFaceCount - 1);
        int col = index % PointColumns;
        int row = index / PointColumns;
        return new Viewport(pointBlock.X + col * size, pointBlock.Y + row * size, size, size);
    }

    public static Viewport TileViewport(Rectangle tile) =>
        new(tile.X, tile.Y, Math.Max(tile.Width, 1), Math.Max(tile.Height, 1));

    /// <summary>
    /// Rows of <c>Transpose(viewProjection)</c> so a shader-built <c>float4x4</c> matches
    /// a MonoGame uniform (those are transposed on upload; a PS matrix is not).
    /// </summary>
    public static void PackTransposedRows(Matrix viewProjection, Span<Vector4> dest)
    {
        Matrix t = Matrix.Transpose(viewProjection);
        dest[0] = new Vector4(t.M11, t.M12, t.M13, t.M14);
        dest[1] = new Vector4(t.M21, t.M22, t.M23, t.M24);
        dest[2] = new Vector4(t.M31, t.M32, t.M33, t.M34);
        dest[3] = new Vector4(t.M41, t.M42, t.M43, t.M44);
    }
}
