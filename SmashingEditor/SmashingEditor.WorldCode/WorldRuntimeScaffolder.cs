namespace SmashingEditor.WorldCode;

/// <summary>
/// Copies the shared world assemblies next to a game world project so the authored
/// class library can reference <c>SmashingEditor.World.dll</c> without Runtime source.
/// </summary>
public static class WorldRuntimeScaffolder
{
    public const string FolderName = "Runtime";

    public const string LibFolderName = "lib";

    public const string WorldAssemblyFileName = "SmashingEditor.World.dll";

    public const string RuntimeAssemblyFileName = "SmashingEditor.World.Runtime.dll";

    public static void Ensure(string projectDirectory, string namespaceName, string worldProjectFileName)
    {
        _ = namespaceName;
        _ = worldProjectFileName;
        string directory = Path.GetFullPath(projectDirectory);
        string libDir = Path.Combine(directory, LibFolderName);
        Directory.CreateDirectory(libDir);
        CopyAssembly(WorldAssemblyFileName, libDir);
        CopyAssembly(RuntimeAssemblyFileName, libDir);
    }

    public static string WorldAssemblyPath(string projectDirectory) =>
        Path.Combine(Path.GetFullPath(projectDirectory), LibFolderName, WorldAssemblyFileName);

    public static string RuntimeAssemblyPath(string projectDirectory) =>
        Path.Combine(Path.GetFullPath(projectDirectory), LibFolderName, RuntimeAssemblyFileName);

    private static void CopyAssembly(string fileName, string libDir)
    {
        string source = Path.Combine(AppContext.BaseDirectory, fileName);
        if (!File.Exists(source))
        {
            throw new WorldCodeFormatException(
                source,
                0,
                $"Shared assembly '{fileName}' was not found next to the editor. Build SmashingEditor.World before creating a world project.");
        }

        File.Copy(source, Path.Combine(libDir, fileName), overwrite: true);
    }
}
