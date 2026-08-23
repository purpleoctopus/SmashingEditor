using System.Globalization;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace SmashingEditor.Assets;

/// <summary>
/// Wavefront OBJ reader. Positions, optional normals/UVs, triangle/n-gon faces, first map_Kd,
/// and MagicaVoxel <c>v x y z r g b</c> vertex colours (baked to a 1-tall PNG when no texture).
/// </summary>
public static class ObjModelLoader
{
    public const int MaxVertices = GltfModelLoader.MaxVertices;
    public const int MaxIndices = GltfModelLoader.MaxIndices;

    public static CpuMesh Load(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        string full = Path.GetFullPath(path);
        if (!File.Exists(full))
        {
            throw new FileNotFoundException("OBJ file not found.", full);
        }

        string directory = Path.GetDirectoryName(full) ?? string.Empty;
        List<Vector3> positions = [];
        List<Vector3?> colours = [];
        List<Vector2> texcoords = [];
        List<Vector3> normals = [];
        List<ObjFace> faces = [];
        List<string> materials = [];

        string? continued = null;
        foreach (string raw in File.ReadLines(full))
        {
            string line = raw.Trim();
            if (continued is not null)
            {
                line = continued + line;
                continued = null;
            }

            if (line.EndsWith('\\'))
            {
                continued = line[..^1].TrimEnd();
                continue;
            }

            int comment = line.IndexOf('#');
            if (comment >= 0)
            {
                line = line[..comment].TrimEnd();
            }

            if (line.Length == 0)
            {
                continue;
            }

            string[] tokens = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length == 0)
            {
                continue;
            }

            switch (tokens[0])
            {
                case "v":
                    if (positions.Count >= MaxVertices)
                    {
                        throw new InvalidDataException($"OBJ has {positions.Count} positions; cap is {MaxVertices}.");
                    }

                    positions.Add(ReadVec3(tokens, 1, "v"));
                    colours.Add(tokens.Length >= 7 ? ReadRgb(tokens, 4) : null);
                    break;
                case "vt":
                    texcoords.Add(ReadVec2(tokens, 1));
                    break;
                case "vn":
                    normals.Add(ReadVec3(tokens, 1, "vn"));
                    break;
                case "f":
                    if (tokens.Length >= 4)
                    {
                        faces.Add(ParseFace(tokens));
                    }

                    break;
                case "mtllib":
                    for (int i = 1; i < tokens.Length; i++)
                    {
                        materials.Add(tokens[i]);
                    }

                    break;
            }
        }

        if (faces.Count == 0 || positions.Count == 0)
        {
            throw new InvalidDataException("OBJ has no triangle mesh.");
        }

        byte[]? diffuse = TryLoadDiffuse(full, directory, materials);
        return BuildMesh(positions, colours, texcoords, normals, faces, diffuse);
    }

    private static CpuMesh BuildMesh(
        List<Vector3> positions,
        List<Vector3?> colours,
        List<Vector2> texcoords,
        List<Vector3> normals,
        List<ObjFace> faces,
        byte[]? diffuse)
    {
        List<VertexPositionNormalTexture> vertices = [];
        List<int> indices = [];
        List<Color> baked = [];
        Dictionary<VertKey, int> weld = [];
        BoundingBox bounds = default;
        bool any = false;
        bool anyColour = false;
        int faceIndex = 0;

        foreach (ObjFace face in faces)
        {
            if (face.Corners.Length < 3)
            {
                continue;
            }

            int[] vertexIndex = new int[face.Corners.Length];
            Vector3[] facePositions = new Vector3[face.Corners.Length];
            for (int i = 0; i < face.Corners.Length; i++)
            {
                vertexIndex[i] = Resolve(face.Corners[i].Vertex, positions.Count, "v");
                facePositions[i] = positions[vertexIndex[i]];
            }

            Vector3 faceNormal = FaceNormal(facePositions);
            int[] faceVerts = new int[face.Corners.Length];
            for (int i = 0; i < face.Corners.Length; i++)
            {
                ObjCorner corner = face.Corners[i];
                int texIndex = corner.Tex is int ti ? Resolve(ti, texcoords.Count, "vt") : int.MinValue;
                int normalIndex = corner.Normal is int ni ? Resolve(ni, normals.Count, "vn") : int.MinValue;
                VertKey key = new(vertexIndex[i], texIndex, normalIndex, corner.Normal is null ? faceIndex : 0);
                if (weld.TryGetValue(key, out int existing))
                {
                    faceVerts[i] = existing;
                    continue;
                }

                Vector3 position = facePositions[i];
                Vector3 normal = normalIndex == int.MinValue ? faceNormal : normals[normalIndex];
                if (normal.LengthSquared() > 1e-12f)
                {
                    normal.Normalize();
                }

                Vector2 uv = texIndex == int.MinValue ? Vector2.Zero : texcoords[texIndex];
                int added = vertices.Count;
                vertices.Add(new VertexPositionNormalTexture(position, normal, uv));
                Vector3? colour = colours[vertexIndex[i]];
                if (colour is Vector3 rgb)
                {
                    anyColour = true;
                    baked.Add(new Color(rgb.X, rgb.Y, rgb.Z));
                }
                else
                {
                    baked.Add(Color.White);
                }

                bounds = any ? BoundingBox.CreateMerged(bounds, new BoundingBox(position, position))
                    : new BoundingBox(position, position);
                any = true;
                weld[key] = added;
                faceVerts[i] = added;
            }

            for (int i = 1; i < face.Corners.Length - 1; i++)
            {
                indices.Add(faceVerts[0]);
                indices.Add(faceVerts[i]);
                indices.Add(faceVerts[i + 1]);
            }

            if (vertices.Count > MaxVertices)
            {
                throw new InvalidDataException($"OBJ has {vertices.Count} vertices; cap is {MaxVertices}.");
            }

            if (indices.Count > MaxIndices)
            {
                throw new InvalidDataException($"OBJ has {indices.Count} indices; cap is {MaxIndices}.");
            }

            faceIndex++;
        }

        if (!any || vertices.Count == 0 || indices.Count == 0)
        {
            throw new InvalidDataException("OBJ has no triangle mesh.");
        }

        VertexPositionNormalTexture[] packed = [.. vertices];
        if (diffuse is null && anyColour)
        {
            diffuse = BakeVertexColours(packed, baked);
        }

        return new CpuMesh
        {
            Vertices = packed,
            Indices = [.. indices],
            DiffuseImageBytes = diffuse,
            LocalBounds = bounds
        };
    }

    private static byte[]? BakeVertexColours(VertexPositionNormalTexture[] vertices, List<Color> colours)
    {
        Dictionary<int, int> unique = [];
        int[] slot = new int[colours.Count];
        List<Color> palette = [];
        for (int i = 0; i < colours.Count; i++)
        {
            Color c = colours[i];
            int key = (c.R << 16) | (c.G << 8) | c.B;
            if (!unique.TryGetValue(key, out int index))
            {
                if (palette.Count >= 1024)
                {
                    return null;
                }

                index = palette.Count;
                unique[key] = index;
                palette.Add(c);
            }

            slot[i] = index;
        }

        int width = palette.Count;
        byte[] png = PngSampleWriter.Encode(width, 1, (x, _) =>
        {
            Color c = palette[x];
            return (c.R, c.G, c.B, 255);
        });

        float scale = 1f / width;
        for (int i = 0; i < vertices.Length; i++)
        {
            VertexPositionNormalTexture v = vertices[i];
            vertices[i] = new VertexPositionNormalTexture(
                v.Position,
                v.Normal,
                new Vector2((slot[i] + 0.5f) * scale, 0.5f));
        }

        return png;
    }

    private static byte[]? TryLoadDiffuse(string objPath, string directory, List<string> materials)
    {
        foreach (string name in materials)
        {
            string? mtl = ResolveUnder(directory, name);
            if (mtl is null || !File.Exists(mtl))
            {
                continue;
            }

            foreach (string raw in File.ReadLines(mtl))
            {
                string line = StripComment(raw);
                string[] tokens = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                if (tokens.Length < 2)
                {
                    continue;
                }

                if (!tokens[0].Equals("map_Kd", StringComparison.OrdinalIgnoreCase)
                    && !tokens[0].Equals("map_Ka", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string? image = ResolveUnder(Path.GetDirectoryName(mtl) ?? directory, tokens[^1]);
                if (image is not null && File.Exists(image))
                {
                    return File.ReadAllBytes(image);
                }
            }
        }

        string sidecar = Path.Combine(directory, Path.GetFileNameWithoutExtension(objPath) + ".png");
        if (File.Exists(sidecar) && AssetPathSafety.IsInsideRoot(sidecar, directory))
        {
            return File.ReadAllBytes(sidecar);
        }

        return null;
    }

    private static string? ResolveUnder(string directory, string uri)
    {
        if (string.IsNullOrWhiteSpace(uri)
            || uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase)
            || uri.Contains("://", StringComparison.Ordinal))
        {
            return null;
        }

        string combined = Path.GetFullPath(Path.Combine(directory, uri.Replace('/', Path.DirectorySeparatorChar)));
        return AssetPathSafety.IsInsideRoot(combined, directory) ? combined : null;
    }

    private static ObjFace ParseFace(string[] tokens)
    {
        ObjCorner[] corners = new ObjCorner[tokens.Length - 1];
        for (int i = 1; i < tokens.Length; i++)
        {
            corners[i - 1] = ParseCorner(tokens[i]);
        }

        return new ObjFace(corners);
    }

    private static ObjCorner ParseCorner(string token)
    {
        string[] parts = token.Split('/');
        int vertex = ParseIndex(parts[0], "f");
        int? tex = parts.Length > 1 && parts[1].Length > 0 ? ParseIndex(parts[1], "vt") : null;
        int? normal = parts.Length > 2 && parts[2].Length > 0 ? ParseIndex(parts[2], "vn") : null;
        return new ObjCorner(vertex, tex, normal);
    }

    private static int Resolve(int index, int count, string kind)
    {
        int resolved = index > 0 ? index - 1 : index < 0 ? count + index : -1;
        if ((uint)resolved >= (uint)count)
        {
            throw new InvalidDataException($"OBJ {kind} index {index} is out of range.");
        }

        return resolved;
    }

    private static int ParseIndex(string token, string kind)
    {
        if (!int.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out int index) || index == 0)
        {
            throw new InvalidDataException($"OBJ {kind} index '{token}' is invalid.");
        }

        return index;
    }

    private static Vector3 ReadVec3(string[] tokens, int start, string kind)
    {
        if (tokens.Length < start + 3)
        {
            throw new InvalidDataException($"OBJ {kind} needs three components.");
        }

        return new Vector3(ParseFloat(tokens[start], kind), ParseFloat(tokens[start + 1], kind), ParseFloat(tokens[start + 2], kind));
    }

    private static Vector2 ReadVec2(string[] tokens, int start)
    {
        if (tokens.Length < start + 1)
        {
            throw new InvalidDataException("OBJ vt needs a U coordinate.");
        }

        float u = ParseFloat(tokens[start], "vt");
        float v = tokens.Length > start + 1 ? ParseFloat(tokens[start + 1], "vt") : 0f;
        return new Vector2(u, v);
    }

    private static Vector3 ReadRgb(string[] tokens, int start) =>
        new(
            Math.Clamp(ParseFloat(tokens[start], "v"), 0f, 1f),
            Math.Clamp(ParseFloat(tokens[start + 1], "v"), 0f, 1f),
            Math.Clamp(ParseFloat(tokens[start + 2], "v"), 0f, 1f));

    private static float ParseFloat(string token, string kind)
    {
        if (!float.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out float value) || !float.IsFinite(value))
        {
            throw new InvalidDataException($"OBJ {kind} component '{token}' is invalid.");
        }

        return value;
    }

    private static Vector3 FaceNormal(Vector3[] pts)
    {
        for (int i = 0; i < pts.Length - 2; i++)
        {
            Vector3 n = Vector3.Cross(pts[i + 1] - pts[i], pts[i + 2] - pts[i]);
            if (n.LengthSquared() > 1e-12f)
            {
                n.Normalize();
                return n;
            }
        }

        return Vector3.Up;
    }

    private static string StripComment(string raw)
    {
        int comment = raw.IndexOf('#');
        string line = comment >= 0 ? raw[..comment] : raw;
        return line.Trim();
    }

    private readonly record struct VertKey(int Vertex, int Tex, int Normal, int Face);

    private readonly record struct ObjCorner(int Vertex, int? Tex, int? Normal);

    private readonly record struct ObjFace(ObjCorner[] Corners);
}
