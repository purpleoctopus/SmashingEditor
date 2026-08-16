using System.Text.Json;

namespace SmashingEditor.Assets;

/// <summary>
/// Files a model needs beside the main file. Only paths under the source file's directory tree.
/// Missing or escaping URIs are listed, not followed.
/// </summary>
public static class CompanionFiles
{
    public static void List(string sourcePath, List<string> existing, List<string> missing)
    {
        string full = Path.GetFullPath(sourcePath);
        string directory = Path.GetDirectoryName(full) ?? string.Empty;
        string ext = PipelineDefaults.Normalize(Path.GetExtension(full));
        if (ext is ".gltf" or ".glb")
        {
            ListGltf(full, directory, existing, missing);
            return;
        }

        if (ext == ".obj")
        {
            ListObj(full, directory, existing, missing);
        }
    }

    private static void ListGltf(string sourcePath, string directory, List<string> existing, List<string> missing)
    {
        string json;
        try
        {
            if (sourcePath.EndsWith(".glb", StringComparison.OrdinalIgnoreCase))
            {
                json = GltfModelLoader.ReadGlb(File.ReadAllBytes(sourcePath)).Json;
            }
            else
            {
                json = File.ReadAllText(sourcePath);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            missing.Add(Path.GetFileName(sourcePath) + " (" + exception.Message + ")");
            return;
        }

        GltfDocument? document;
        try
        {
            document = JsonSerializer.Deserialize(json, AssetJsonContext.Default.GltfDocument);
        }
        catch (JsonException exception)
        {
            missing.Add("glTF JSON (" + exception.Message + ")");
            return;
        }

        if (document is null)
        {
            return;
        }

        if (document.Buffers is not null)
        {
            foreach (GltfBuffer buffer in document.Buffers)
            {
                ConsiderUri(buffer.Uri, directory, existing, missing);
            }
        }

        if (document.Images is not null)
        {
            foreach (GltfImage image in document.Images)
            {
                ConsiderUri(image.Uri, directory, existing, missing);
            }
        }
    }

    private static void ListObj(string sourcePath, string directory, List<string> existing, List<string> missing)
    {
        foreach (string line in File.ReadLines(sourcePath))
        {
            string trimmed = line.Trim();
            if (trimmed.StartsWith("mtllib ", StringComparison.OrdinalIgnoreCase))
            {
                ConsiderUri(trimmed["mtllib ".Length..].Trim(), directory, existing, missing);
            }
        }

        for (int i = 0; i < existing.Count; i++)
        {
            string mtl = existing[i];
            if (!mtl.EndsWith(".mtl", StringComparison.OrdinalIgnoreCase) || !File.Exists(mtl))
            {
                continue;
            }

            foreach (string line in File.ReadLines(mtl))
            {
                string trimmed = line.Trim();
                if (trimmed.StartsWith("map_", StringComparison.OrdinalIgnoreCase)
                    || trimmed.StartsWith("bump ", StringComparison.OrdinalIgnoreCase)
                    || trimmed.StartsWith("disp ", StringComparison.OrdinalIgnoreCase)
                    || trimmed.StartsWith("norm ", StringComparison.OrdinalIgnoreCase))
                {
                    string[] parts = trimmed.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length >= 2)
                    {
                        ConsiderUri(parts[^1], Path.GetDirectoryName(mtl) ?? directory, existing, missing);
                    }
                }
            }
        }
    }

    private static void ConsiderUri(string? uri, string directory, List<string> existing, List<string> missing)
    {
        if (string.IsNullOrWhiteSpace(uri)
            || uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase)
            || uri.Contains("://", StringComparison.Ordinal))
        {
            return;
        }

        string combined = Path.GetFullPath(Path.Combine(directory, uri.Replace('/', Path.DirectorySeparatorChar)));
        if (!AssetPathSafety.IsInsideRoot(combined, directory))
        {
            missing.Add(uri + " (outside the source folder)");
            return;
        }

        if (File.Exists(combined))
        {
            if (!existing.Exists(path => string.Equals(path, combined, StringComparison.OrdinalIgnoreCase)))
            {
                existing.Add(combined);
            }

            return;
        }

        missing.Add(uri);
    }
}
