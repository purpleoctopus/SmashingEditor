using System.Globalization;
using Microsoft.Xna.Framework;

namespace SmashingEditor.Assets;

/// <summary>Writes a unit cube centered on the origin as Wavefront OBJ, for tests.</summary>
public static class ObjSampleWriter
{
    public static void WriteCube(string directory, string name = "crate")
    {
        Directory.CreateDirectory(directory);
        using StringWriter obj = new(CultureInfo.InvariantCulture);
        obj.WriteLine("mtllib {0}.mtl", name);
        obj.WriteLine("o {0}", name);

        List<Vector3> positions = [];
        List<Vector3> normals = [];
        List<Vector2> uvs = [];
        List<int> indices = [];
        AddFace(positions, normals, uvs, indices, new(-0.5f, -0.5f, 0.5f), new(0.5f, -0.5f, 0.5f), new(0.5f, 0.5f, 0.5f), new(-0.5f, 0.5f, 0.5f), Vector3.Forward);
        AddFace(positions, normals, uvs, indices, new(0.5f, -0.5f, -0.5f), new(-0.5f, -0.5f, -0.5f), new(-0.5f, 0.5f, -0.5f), new(0.5f, 0.5f, -0.5f), Vector3.Backward);
        AddFace(positions, normals, uvs, indices, new(-0.5f, -0.5f, -0.5f), new(-0.5f, -0.5f, 0.5f), new(-0.5f, 0.5f, 0.5f), new(-0.5f, 0.5f, -0.5f), Vector3.Left);
        AddFace(positions, normals, uvs, indices, new(0.5f, -0.5f, 0.5f), new(0.5f, -0.5f, -0.5f), new(0.5f, 0.5f, -0.5f), new(0.5f, 0.5f, 0.5f), Vector3.Right);
        AddFace(positions, normals, uvs, indices, new(-0.5f, 0.5f, 0.5f), new(0.5f, 0.5f, 0.5f), new(0.5f, 0.5f, -0.5f), new(-0.5f, 0.5f, -0.5f), Vector3.Up);
        AddFace(positions, normals, uvs, indices, new(-0.5f, -0.5f, -0.5f), new(0.5f, -0.5f, -0.5f), new(0.5f, -0.5f, 0.5f), new(-0.5f, -0.5f, 0.5f), Vector3.Down);

        for (int i = 0; i < positions.Count; i++)
        {
            Vector3 p = positions[i];
            obj.WriteLine("v {0} {1} {2}", p.X, p.Y, p.Z);
        }

        for (int i = 0; i < uvs.Count; i++)
        {
            Vector2 uv = uvs[i];
            obj.WriteLine("vt {0} {1}", uv.X, uv.Y);
        }

        for (int i = 0; i < normals.Count; i++)
        {
            Vector3 n = normals[i];
            obj.WriteLine("vn {0} {1} {2}", n.X, n.Y, n.Z);
        }

        obj.WriteLine("usemtl palette");
        for (int i = 0; i < indices.Count; i += 3)
        {
            int a = indices[i] + 1;
            int b = indices[i + 1] + 1;
            int c = indices[i + 2] + 1;
            obj.WriteLine("f {0}/{0}/{0} {1}/{1}/{1} {2}/{2}/{2}", a, b, c);
        }

        File.WriteAllText(Path.Combine(directory, name + ".obj"), obj.ToString());
        File.WriteAllText(
            Path.Combine(directory, name + ".mtl"),
            $"newmtl palette{Environment.NewLine}Kd 1 1 1{Environment.NewLine}map_Kd {name}.png{Environment.NewLine}");
        PngSampleWriter.WriteRgba(
            Path.Combine(directory, name + ".png"),
            2,
            2,
            (x, y) => x == 0 && y == 0 ? ((byte)220, (byte)80, (byte)40, (byte)255) : ((byte)40, (byte)160, (byte)80, (byte)255));
    }

    public static void WriteMagicaQuad(string directory, string name = "voxel")
    {
        Directory.CreateDirectory(directory);
        const string obj =
            """
            # MagicaVoxel @ ephtracy
            v -0.5 0.0 -0.5 1 0 0
            v 0.5 0.0 -0.5 0 1 0
            v 0.5 1.0 -0.5 0 0 1
            v -0.5 1.0 -0.5 1 1 0
            f 1 2 3 4
            """;
        File.WriteAllText(Path.Combine(directory, name + ".obj"), obj);
    }

    private static void AddFace(
        List<Vector3> positions,
        List<Vector3> normals,
        List<Vector2> uvs,
        List<int> indices,
        Vector3 a,
        Vector3 b,
        Vector3 c,
        Vector3 d,
        Vector3 normal)
    {
        int start = positions.Count;
        positions.Add(a);
        positions.Add(b);
        positions.Add(c);
        positions.Add(d);
        normals.Add(normal);
        normals.Add(normal);
        normals.Add(normal);
        normals.Add(normal);
        uvs.Add(Vector2.Zero);
        uvs.Add(Vector2.UnitX);
        uvs.Add(Vector2.One);
        uvs.Add(Vector2.UnitY);
        indices.Add(start);
        indices.Add(start + 1);
        indices.Add(start + 2);
        indices.Add(start);
        indices.Add(start + 2);
        indices.Add(start + 3);
    }
}
