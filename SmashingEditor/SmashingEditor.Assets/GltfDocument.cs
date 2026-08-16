using System.Text.Json.Serialization;

namespace SmashingEditor.Assets;

/// <summary>
/// Minimal glTF 2.0 document. Unknown properties are ignored. Animation, skinning, morph targets,
/// and materials beyond a single base-color texture are not read.
/// </summary>
internal sealed class GltfDocument
{
    public GltfAssetInfo? Asset { get; set; }

    public int? Scene { get; set; }

    public List<GltfScene>? Scenes { get; set; }

    public List<GltfNode>? Nodes { get; set; }

    public List<GltfMeshJson>? Meshes { get; set; }

    public List<GltfAccessor>? Accessors { get; set; }

    public List<GltfBufferView>? BufferViews { get; set; }

    public List<GltfBuffer>? Buffers { get; set; }

    public List<GltfMaterial>? Materials { get; set; }

    public List<GltfTexture>? Textures { get; set; }

    public List<GltfImage>? Images { get; set; }
}

internal sealed class GltfAssetInfo
{
    public string? Version { get; set; }

    public string? Generator { get; set; }
}

internal sealed class GltfScene
{
    public List<int>? Nodes { get; set; }
}

internal sealed class GltfNode
{
    public int? Mesh { get; set; }

    public List<int>? Children { get; set; }

    public float[]? Translation { get; set; }

    public float[]? Rotation { get; set; }

    public float[]? Scale { get; set; }

    public float[]? Matrix { get; set; }
}

internal sealed class GltfMeshJson
{
    public List<GltfPrimitive>? Primitives { get; set; }
}

internal sealed class GltfPrimitive
{
    public Dictionary<string, int>? Attributes { get; set; }

    public int? Indices { get; set; }

    public int? Material { get; set; }

    /// <summary>4 = TRIANGLES (default). Any other mode is refused.</summary>
    public int? Mode { get; set; }
}

internal sealed class GltfAccessor
{
    public int? BufferView { get; set; }

    public int ByteOffset { get; set; }

    public int ComponentType { get; set; }

    public int Count { get; set; }

    public string? Type { get; set; }

    public float[]? Min { get; set; }

    public float[]? Max { get; set; }
}

internal sealed class GltfBufferView
{
    public int Buffer { get; set; }

    public int ByteOffset { get; set; }

    public int ByteLength { get; set; }

    public int? ByteStride { get; set; }
}

internal sealed class GltfBuffer
{
    public int ByteLength { get; set; }

    public string? Uri { get; set; }
}

internal sealed class GltfMaterial
{
    public GltfPbr? PbrMetallicRoughness { get; set; }
}

internal sealed class GltfPbr
{
    public GltfTextureInfo? BaseColorTexture { get; set; }
}

internal sealed class GltfTextureInfo
{
    public int Index { get; set; }
}

internal sealed class GltfTexture
{
    public int? Source { get; set; }
}

internal sealed class GltfImage
{
    public string? Uri { get; set; }

    public int? BufferView { get; set; }

    public string? MimeType { get; set; }
}

