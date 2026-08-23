namespace SmashingEditor.Assets;

/// <summary>Picks the glTF or OBJ reader from the file extension.</summary>
public static class ModelLoader
{
    public static CpuMesh Load(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        string ext = PipelineDefaults.Normalize(Path.GetExtension(path));
        return ext == ".obj" ? ObjModelLoader.Load(path) : GltfModelLoader.Load(path);
    }
}
