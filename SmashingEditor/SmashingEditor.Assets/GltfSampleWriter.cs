using System.Buffers.Binary;
using System.Text;
using Microsoft.Xna.Framework;

namespace SmashingEditor.Assets;

/// <summary>Writes a unit cube centered on the origin as GLB or glTF+bin for tests and the sample world.</summary>
public static class GltfSampleWriter
{
    public static byte[] WriteCubeGlb()
    {
        (byte[] json, byte[] bin) = BuildCube();
        json = PadToFour(json, padByte: 0x20);
        bin = PadToFour(bin, padByte: 0);
        int length = 12 + 8 + json.Length + 8 + bin.Length;
        byte[] glb = new byte[length];
        BinaryPrimitives.WriteUInt32LittleEndian(glb, 0x46546C67);
        BinaryPrimitives.WriteUInt32LittleEndian(glb.AsSpan(4), 2);
        BinaryPrimitives.WriteUInt32LittleEndian(glb.AsSpan(8), (uint)length);
        BinaryPrimitives.WriteUInt32LittleEndian(glb.AsSpan(12), (uint)json.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(glb.AsSpan(16), 0x4E4F534A);
        json.CopyTo(glb, 20);
        int binAt = 20 + json.Length;
        BinaryPrimitives.WriteUInt32LittleEndian(glb.AsSpan(binAt), (uint)bin.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(glb.AsSpan(binAt + 4), 0x004E4942);
        bin.CopyTo(glb, binAt + 8);
        return glb;
    }

    public static void WriteCubeGltf(string directory, string name = "crate")
    {
        Directory.CreateDirectory(directory);
        (byte[] json, byte[] bin) = BuildCube(bufferUri: name + ".bin");
        File.WriteAllBytes(Path.Combine(directory, name + ".bin"), bin);
        File.WriteAllBytes(Path.Combine(directory, name + ".gltf"), json);
    }

    public static void WriteCubeGlbFile(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllBytes(path, WriteCubeGlb());
    }

    private static (byte[] Json, byte[] Bin) BuildCube(string? bufferUri = null)
    {
        List<Vector3> positions = [];
        List<Vector3> normals = [];
        List<Vector2> uvs = [];
        List<ushort> indices = [];
        AddFace(positions, normals, uvs, indices, new(-0.5f, -0.5f, 0.5f), new(0.5f, -0.5f, 0.5f), new(0.5f, 0.5f, 0.5f), new(-0.5f, 0.5f, 0.5f), Vector3.Forward);
        AddFace(positions, normals, uvs, indices, new(0.5f, -0.5f, -0.5f), new(-0.5f, -0.5f, -0.5f), new(-0.5f, 0.5f, -0.5f), new(0.5f, 0.5f, -0.5f), Vector3.Backward);
        AddFace(positions, normals, uvs, indices, new(-0.5f, -0.5f, -0.5f), new(-0.5f, -0.5f, 0.5f), new(-0.5f, 0.5f, 0.5f), new(-0.5f, 0.5f, -0.5f), Vector3.Left);
        AddFace(positions, normals, uvs, indices, new(0.5f, -0.5f, 0.5f), new(0.5f, -0.5f, -0.5f), new(0.5f, 0.5f, -0.5f), new(0.5f, 0.5f, 0.5f), Vector3.Right);
        AddFace(positions, normals, uvs, indices, new(-0.5f, 0.5f, 0.5f), new(0.5f, 0.5f, 0.5f), new(0.5f, 0.5f, -0.5f), new(-0.5f, 0.5f, -0.5f), Vector3.Up);
        AddFace(positions, normals, uvs, indices, new(-0.5f, -0.5f, -0.5f), new(0.5f, -0.5f, -0.5f), new(0.5f, -0.5f, 0.5f), new(-0.5f, -0.5f, 0.5f), Vector3.Down);

        using MemoryStream bin = new();
        using BinaryWriter writer = new(bin);
        foreach (Vector3 p in positions)
        {
            writer.Write(p.X);
            writer.Write(p.Y);
            writer.Write(p.Z);
        }

        foreach (Vector3 n in normals)
        {
            writer.Write(n.X);
            writer.Write(n.Y);
            writer.Write(n.Z);
        }

        foreach (Vector2 uv in uvs)
        {
            writer.Write(uv.X);
            writer.Write(uv.Y);
        }

        foreach (ushort index in indices)
        {
            writer.Write(index);
        }

        writer.Flush();
        byte[] bytes = bin.ToArray();
        int posLen = positions.Count * 12;
        int nrmLen = normals.Count * 12;
        int uvLen = uvs.Count * 8;
        int idxLen = indices.Count * 2;
        string uriJson = bufferUri is null ? string.Empty : $""", "uri": "{bufferUri}" """;
        string json =
            $$"""
            {"asset":{"version":"2.0","generator":"SmashingEditor.GltfSampleWriter"},"scene":0,"scenes":[{"nodes":[0]}],"nodes":[{"mesh":0}],"meshes":[{"primitives":[{"attributes":{"POSITION":0,"NORMAL":1,"TEXCOORD_0":2},"indices":3,"mode":4}]}],"accessors":[{"bufferView":0,"componentType":5126,"count":{{positions.Count}},"type":"VEC3","min":[-0.5,-0.5,-0.5],"max":[0.5,0.5,0.5]},{"bufferView":1,"componentType":5126,"count":{{normals.Count}},"type":"VEC3"},{"bufferView":2,"componentType":5126,"count":{{uvs.Count}},"type":"VEC2"},{"bufferView":3,"componentType":5123,"count":{{indices.Count}},"type":"SCALAR"}],"bufferViews":[{"buffer":0,"byteOffset":0,"byteLength":{{posLen}}},{"buffer":0,"byteOffset":{{posLen}},"byteLength":{{nrmLen}}},{"buffer":0,"byteOffset":{{posLen + nrmLen}},"byteLength":{{uvLen}}},{"buffer":0,"byteOffset":{{posLen + nrmLen + uvLen}},"byteLength":{{idxLen}}}],"buffers":[{"byteLength":{{bytes.Length}}{{uriJson}}}]}
            """;
        return (Encoding.UTF8.GetBytes(json), bytes);
    }

    private static void AddFace(
        List<Vector3> positions,
        List<Vector3> normals,
        List<Vector2> uvs,
        List<ushort> indices,
        Vector3 a,
        Vector3 b,
        Vector3 c,
        Vector3 d,
        Vector3 normal)
    {
        ushort start = (ushort)positions.Count;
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
        indices.Add((ushort)(start + 1));
        indices.Add((ushort)(start + 2));
        indices.Add(start);
        indices.Add((ushort)(start + 2));
        indices.Add((ushort)(start + 3));
    }

    private static byte[] PadToFour(byte[] data, byte padByte)
    {
        int pad = (4 - data.Length % 4) % 4;
        if (pad == 0)
        {
            return data;
        }

        byte[] padded = new byte[data.Length + pad];
        data.CopyTo(padded, 0);
        Array.Fill(padded, padByte, data.Length, pad);
        return padded;
    }
}
