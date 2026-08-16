using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace SmashingEditor.Assets;

/// <summary>
/// Minimal glTF 2.0 / GLB reader. Positions, indices, normals, UVs, and one base-color image only.
/// Animation, skinning, morph targets, and non-triangle primitives are refused.
/// </summary>
public static class GltfModelLoader
{
    public const int MaxVertices = 250_000;
    public const int MaxIndices = 750_000;

    private const uint GlbMagic = 0x46546C67;
    private const uint JsonChunk = 0x4E4F534A;
    private const uint BinChunk = 0x004E4942;
    private const int Triangles = 4;
    private const int UnsignedByte = 5121;
    private const int UnsignedShort = 5123;
    private const int UnsignedInt = 5125;
    private const int Float = 5126;

    public static CpuMesh Load(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        string full = Path.GetFullPath(path);
        string directory = Path.GetDirectoryName(full) ?? string.Empty;
        byte[]? glbBin = null;
        string json;
        if (full.EndsWith(".glb", StringComparison.OrdinalIgnoreCase))
        {
            (json, glbBin) = ReadGlb(File.ReadAllBytes(full));
        }
        else
        {
            json = File.ReadAllText(full);
        }

        GltfDocument document = JsonSerializer.Deserialize(json, AssetJsonContext.Default.GltfDocument)
                                ?? throw new InvalidDataException("glTF JSON was empty.");
        return BuildMesh(document, directory, glbBin);
    }

    public static CpuMesh LoadBytes(byte[] glbBytes) =>
        BuildMesh(ParseGlb(glbBytes), directory: string.Empty, ReadGlb(glbBytes).Bin);

    internal static (string Json, byte[]? Bin) ReadGlb(byte[] bytes)
    {
        if (bytes.Length < 12)
        {
            throw new InvalidDataException("GLB header is truncated.");
        }

        uint magic = BinaryPrimitives.ReadUInt32LittleEndian(bytes);
        uint version = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(4));
        uint length = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(8));
        if (magic != GlbMagic)
        {
            throw new InvalidDataException("Not a GLB file.");
        }

        if (version != 2)
        {
            throw new InvalidDataException($"Unsupported GLB version {version}.");
        }

        if (length > bytes.Length)
        {
            throw new InvalidDataException("GLB length exceeds the file.");
        }

        string? json = null;
        byte[]? bin = null;
        int offset = 12;
        while (offset + 8 <= length)
        {
            uint chunkLength = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset));
            uint chunkType = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset + 4));
            offset += 8;
            if (offset + chunkLength > length)
            {
                throw new InvalidDataException("GLB chunk is truncated.");
            }

            byte[] chunk = bytes.AsSpan(offset, (int)chunkLength).ToArray();
            offset += (int)chunkLength;
            if (chunkType == JsonChunk)
            {
                json = Encoding.UTF8.GetString(chunk).TrimEnd('\0');
            }
            else if (chunkType == BinChunk)
            {
                bin = chunk;
            }
        }

        if (json is null)
        {
            throw new InvalidDataException("GLB has no JSON chunk.");
        }

        return (json, bin);
    }

    private static GltfDocument ParseGlb(byte[] bytes)
    {
        (string json, _) = ReadGlb(bytes);
        return JsonSerializer.Deserialize(json, AssetJsonContext.Default.GltfDocument)
               ?? throw new InvalidDataException("glTF JSON was empty.");
    }

    private static CpuMesh BuildMesh(GltfDocument document, string directory, byte[]? glbBin)
    {
        List<byte[]> buffers = LoadBuffers(document, directory, glbBin);
        List<VertexPositionNormalTexture> vertices = [];
        List<int> indices = [];
        byte[]? diffuse = null;
        BoundingBox bounds = new(Vector3.Zero, Vector3.Zero);
        bool any = false;

        foreach (int nodeIndex in RootNodes(document))
        {
            WalkNode(document, nodeIndex, Matrix.Identity, buffers, directory, vertices, indices, ref diffuse, ref bounds, ref any);
        }

        if (!any || vertices.Count == 0 || indices.Count == 0)
        {
            throw new InvalidDataException("glTF has no triangle mesh.");
        }

        if (vertices.Count > MaxVertices)
        {
            throw new InvalidDataException($"glTF has {vertices.Count} vertices; cap is {MaxVertices}.");
        }

        if (indices.Count > MaxIndices)
        {
            throw new InvalidDataException($"glTF has {indices.Count} indices; cap is {MaxIndices}.");
        }

        return new CpuMesh
        {
            Vertices = [.. vertices],
            Indices = [.. indices],
            DiffuseImageBytes = diffuse,
            LocalBounds = bounds
        };
    }

    private static IEnumerable<int> RootNodes(GltfDocument document)
    {
        int sceneIndex = document.Scene ?? 0;
        if (document.Scenes is { Count: > 0 } scenes && sceneIndex >= 0 && sceneIndex < scenes.Count)
        {
            List<int>? nodes = scenes[sceneIndex].Nodes;
            if (nodes is { Count: > 0 })
            {
                return nodes;
            }
        }

        if (document.Nodes is { Count: > 0 })
        {
            return Enumerable.Range(0, document.Nodes.Count);
        }

        return [];
    }

    private static void WalkNode(
        GltfDocument document,
        int nodeIndex,
        Matrix parent,
        List<byte[]> buffers,
        string directory,
        List<VertexPositionNormalTexture> vertices,
        List<int> indices,
        ref byte[]? diffuse,
        ref BoundingBox bounds,
        ref bool any)
    {
        if (document.Nodes is null || nodeIndex < 0 || nodeIndex >= document.Nodes.Count)
        {
            throw new InvalidDataException($"glTF node {nodeIndex} is missing.");
        }

        GltfNode node = document.Nodes[nodeIndex];
        Matrix local = parent * NodeMatrix(node);
        if (node.Mesh is int meshIndex)
        {
            AppendMesh(document, meshIndex, local, buffers, directory, vertices, indices, ref diffuse, ref bounds, ref any);
        }

        if (node.Children is { Count: > 0 } children)
        {
            foreach (int child in children)
            {
                WalkNode(document, child, local, buffers, directory, vertices, indices, ref diffuse, ref bounds, ref any);
            }
        }
    }

    private static void AppendMesh(
        GltfDocument document,
        int meshIndex,
        Matrix world,
        List<byte[]> buffers,
        string directory,
        List<VertexPositionNormalTexture> vertices,
        List<int> indices,
        ref byte[]? diffuse,
        ref BoundingBox bounds,
        ref bool any)
    {
        if (document.Meshes is null || meshIndex < 0 || meshIndex >= document.Meshes.Count)
        {
            throw new InvalidDataException($"glTF mesh {meshIndex} is missing.");
        }

        GltfMeshJson mesh = document.Meshes[meshIndex];
        if (mesh.Primitives is not { Count: > 0 } primitives)
        {
            return;
        }

        Matrix inverseTranspose = Matrix.Transpose(Matrix.Invert(world));
        foreach (GltfPrimitive primitive in primitives)
        {
            int mode = primitive.Mode ?? Triangles;
            if (mode != Triangles)
            {
                throw new InvalidDataException($"glTF primitive mode {mode} is not triangles.");
            }

            if (primitive.Attributes is null
                || !primitive.Attributes.TryGetValue("POSITION", out int positionAccessor))
            {
                throw new InvalidDataException("glTF primitive has no POSITION attribute.");
            }

            Vector3[] positions = ReadVec3(document, buffers, positionAccessor);
            Vector3[] normals = primitive.Attributes.TryGetValue("NORMAL", out int normalAccessor)
                ? ReadVec3(document, buffers, normalAccessor)
                : [];
            Vector2[] uvs = primitive.Attributes.TryGetValue("TEXCOORD_0", out int uvAccessor)
                ? ReadVec2(document, buffers, uvAccessor)
                : [];

            int[] primIndices = primitive.Indices is int indexAccessor
                ? ReadIndices(document, buffers, indexAccessor)
                : Enumerable.Range(0, positions.Length).ToArray();

            if (primIndices.Length % 3 != 0)
            {
                throw new InvalidDataException("glTF index count is not a multiple of 3.");
            }

            int baseVertex = vertices.Count;
            for (int i = 0; i < positions.Length; i++)
            {
                Vector3 position = Vector3.Transform(positions[i], world);
                Vector3 normal = i < normals.Length
                    ? Vector3.TransformNormal(normals[i], inverseTranspose)
                    : Vector3.Up;
                if (normal.LengthSquared() > 1e-12f)
                {
                    normal.Normalize();
                }

                Vector2 uv = i < uvs.Length ? uvs[i] : Vector2.Zero;
                vertices.Add(new VertexPositionNormalTexture(position, normal, uv));
                bounds = any ? BoundingBox.CreateMerged(bounds, new BoundingBox(position, position))
                    : new BoundingBox(position, position);
                any = true;
            }

            foreach (int index in primIndices)
            {
                if ((uint)index >= (uint)positions.Length)
                {
                    throw new InvalidDataException("glTF index is out of range.");
                }

                indices.Add(baseVertex + index);
            }

            diffuse ??= TryLoadDiffuse(document, primitive.Material, buffers, directory);
        }
    }

    private static byte[]? TryLoadDiffuse(GltfDocument document, int? materialIndex, List<byte[]> buffers, string directory)
    {
        if (materialIndex is not int mi
            || document.Materials is null
            || mi < 0
            || mi >= document.Materials.Count)
        {
            return null;
        }

        GltfTextureInfo? info = document.Materials[mi].PbrMetallicRoughness?.BaseColorTexture;
        if (info is null
            || document.Textures is null
            || info.Index < 0
            || info.Index >= document.Textures.Count)
        {
            return null;
        }

        int? source = document.Textures[info.Index].Source;
        if (source is not int imageIndex
            || document.Images is null
            || imageIndex < 0
            || imageIndex >= document.Images.Count)
        {
            return null;
        }

        GltfImage image = document.Images[imageIndex];
        if (image.BufferView is int view)
        {
            return ReadBufferView(document, buffers, view);
        }

        if (string.IsNullOrWhiteSpace(image.Uri))
        {
            return null;
        }

        if (image.Uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            int comma = image.Uri.IndexOf(',');
            if (comma < 0)
            {
                throw new InvalidDataException("glTF data URI is malformed.");
            }

            return Convert.FromBase64String(image.Uri[(comma + 1)..]);
        }

        string path = Path.GetFullPath(Path.Combine(directory, image.Uri.Replace('/', Path.DirectorySeparatorChar)));
        if (!File.Exists(path))
        {
            throw new InvalidDataException($"glTF image missing: {path}");
        }

        return File.ReadAllBytes(path);
    }

    private static List<byte[]> LoadBuffers(GltfDocument document, string directory, byte[]? glbBin)
    {
        List<byte[]> loaded = [];
        if (document.Buffers is not { Count: > 0 } buffers)
        {
            if (glbBin is not null)
            {
                loaded.Add(glbBin);
            }

            return loaded;
        }

        for (int i = 0; i < buffers.Count; i++)
        {
            GltfBuffer buffer = buffers[i];
            if (string.IsNullOrEmpty(buffer.Uri))
            {
                if (i == 0 && glbBin is not null)
                {
                    loaded.Add(glbBin);
                    continue;
                }

                throw new InvalidDataException($"glTF buffer {i} has no URI.");
            }

            if (buffer.Uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                int comma = buffer.Uri.IndexOf(',');
                if (comma < 0)
                {
                    throw new InvalidDataException("glTF buffer data URI is malformed.");
                }

                loaded.Add(Convert.FromBase64String(buffer.Uri[(comma + 1)..]));
                continue;
            }

            string path = Path.GetFullPath(Path.Combine(directory, buffer.Uri.Replace('/', Path.DirectorySeparatorChar)));
            loaded.Add(File.ReadAllBytes(path));
        }

        return loaded;
    }

    private static Vector3[] ReadVec3(GltfDocument document, List<byte[]> buffers, int accessorIndex)
    {
        (GltfAccessor accessor, byte[] buffer, int start, int stride) =
            AccessorSpan(document, buffers, accessorIndex, "VEC3", Float, 12);
        Vector3[] values = new Vector3[accessor.Count];
        for (int i = 0; i < accessor.Count; i++)
        {
            int o = start + i * stride;
            values[i] = new Vector3(
                BitConverter.ToSingle(buffer, o),
                BitConverter.ToSingle(buffer, o + 4),
                BitConverter.ToSingle(buffer, o + 8));
        }

        return values;
    }

    private static Vector2[] ReadVec2(GltfDocument document, List<byte[]> buffers, int accessorIndex)
    {
        (GltfAccessor accessor, byte[] buffer, int start, int stride) =
            AccessorSpan(document, buffers, accessorIndex, "VEC2", Float, 8);
        Vector2[] values = new Vector2[accessor.Count];
        for (int i = 0; i < accessor.Count; i++)
        {
            int o = start + i * stride;
            values[i] = new Vector2(BitConverter.ToSingle(buffer, o), BitConverter.ToSingle(buffer, o + 4));
        }

        return values;
    }

    private static int[] ReadIndices(GltfDocument document, List<byte[]> buffers, int accessorIndex)
    {
        GltfAccessor accessor = GetAccessor(document, accessorIndex);
        if (!string.Equals(accessor.Type, "SCALAR", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"glTF index accessor type '{accessor.Type}' is not SCALAR.");
        }

        byte[] buffer = AccessorBytes(document, buffers, accessor, out int start, out int stride);
        int[] indices = new int[accessor.Count];
        for (int i = 0; i < accessor.Count; i++)
        {
            int o = start + i * stride;
            indices[i] = accessor.ComponentType switch
            {
                UnsignedByte => buffer[o],
                UnsignedShort => BitConverter.ToUInt16(buffer, o),
                UnsignedInt => unchecked((int)BitConverter.ToUInt32(buffer, o)),
                _ => throw new InvalidDataException(
                    $"glTF index componentType {accessor.ComponentType.ToString(CultureInfo.InvariantCulture)} is unsupported.")
            };
        }

        return indices;
    }

    private static (GltfAccessor Accessor, byte[] Buffer, int Start, int Stride) AccessorSpan(
        GltfDocument document,
        List<byte[]> buffers,
        int accessorIndex,
        string type,
        int componentType,
        int elementSize)
    {
        GltfAccessor accessor = GetAccessor(document, accessorIndex);
        if (!string.Equals(accessor.Type, type, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"glTF accessor type '{accessor.Type}' is not {type}.");
        }

        if (accessor.ComponentType != componentType)
        {
            throw new InvalidDataException($"glTF accessor componentType {accessor.ComponentType} is unsupported.");
        }

        byte[] buffer = AccessorBytes(document, buffers, accessor, out int start, out int stride);
        if (stride < elementSize)
        {
            throw new InvalidDataException("glTF accessor stride is too small.");
        }

        return (accessor, buffer, start, stride);
    }

    private static byte[] AccessorBytes(
        GltfDocument document,
        List<byte[]> buffers,
        GltfAccessor accessor,
        out int start,
        out int stride)
    {
        if (accessor.BufferView is not int viewIndex)
        {
            throw new InvalidDataException("glTF accessor has no bufferView.");
        }

        if (document.BufferViews is null || viewIndex < 0 || viewIndex >= document.BufferViews.Count)
        {
            throw new InvalidDataException($"glTF bufferView {viewIndex} is missing.");
        }

        GltfBufferView view = document.BufferViews[viewIndex];
        if (view.Buffer < 0 || view.Buffer >= buffers.Count)
        {
            throw new InvalidDataException($"glTF buffer {view.Buffer} is missing.");
        }

        byte[] buffer = buffers[view.Buffer];
        start = view.ByteOffset + accessor.ByteOffset;
        int elementSize = accessor.Type switch
        {
            "SCALAR" => ComponentSize(accessor.ComponentType),
            "VEC2" => ComponentSize(accessor.ComponentType) * 2,
            "VEC3" => ComponentSize(accessor.ComponentType) * 3,
            _ => throw new InvalidDataException($"glTF accessor type '{accessor.Type}' is unsupported.")
        };
        stride = view.ByteStride ?? elementSize;
        int needed = start + (accessor.Count - 1) * stride + elementSize;
        if (needed > buffer.Length || start < 0)
        {
            throw new InvalidDataException("glTF accessor reads past the end of its buffer.");
        }

        return buffer;
    }

    private static byte[] ReadBufferView(GltfDocument document, List<byte[]> buffers, int viewIndex)
    {
        if (document.BufferViews is null || viewIndex < 0 || viewIndex >= document.BufferViews.Count)
        {
            throw new InvalidDataException($"glTF bufferView {viewIndex} is missing.");
        }

        GltfBufferView view = document.BufferViews[viewIndex];
        byte[] buffer = buffers[view.Buffer];
        if (view.ByteOffset < 0 || view.ByteLength < 0 || view.ByteOffset + view.ByteLength > buffer.Length)
        {
            throw new InvalidDataException("glTF bufferView is out of range.");
        }

        return buffer.AsSpan(view.ByteOffset, view.ByteLength).ToArray();
    }

    private static GltfAccessor GetAccessor(GltfDocument document, int index)
    {
        if (document.Accessors is null || index < 0 || index >= document.Accessors.Count)
        {
            throw new InvalidDataException($"glTF accessor {index} is missing.");
        }

        return document.Accessors[index];
    }

    private static int ComponentSize(int componentType) => componentType switch
    {
        UnsignedByte => 1,
        UnsignedShort => 2,
        UnsignedInt => 4,
        Float => 4,
        _ => throw new InvalidDataException($"glTF componentType {componentType} is unsupported.")
    };

    private static Matrix NodeMatrix(GltfNode node)
    {
        if (node.Matrix is { Length: 16 } m)
        {
            return new Matrix(
                m[0], m[1], m[2], m[3],
                m[4], m[5], m[6], m[7],
                m[8], m[9], m[10], m[11],
                m[12], m[13], m[14], m[15]);
        }

        Vector3 translation = node.Translation is { Length: 3 } t
            ? new Vector3(t[0], t[1], t[2])
            : Vector3.Zero;
        Quaternion rotation = node.Rotation is { Length: 4 } r
            ? new Quaternion(r[0], r[1], r[2], r[3])
            : Quaternion.Identity;
        Vector3 scale = node.Scale is { Length: 3 } s
            ? new Vector3(s[0], s[1], s[2])
            : Vector3.One;
        return Matrix.CreateScale(scale)
               * Matrix.CreateFromQuaternion(rotation)
               * Matrix.CreateTranslation(translation);
    }
}
