using System.Text;

namespace SmashingEditor.WorldCode;

public readonly struct WorldProjectTarget
{
    public required string Directory { get; init; }

    public required string ProjectPath { get; init; }

    public required string AssemblyName { get; init; }

    public required string NamespaceName { get; init; }

    public required string FirstWorldPath { get; init; }
}

public static class WorldScaffolder
{
    public const string TypesFileName = "WorldTypes.cs";

    public const string DefaultWorldFileName = "World.cs";

    public static string WorldFile(string namespaceName, string className, string newLine = "\n")
    {
        string ns = string.IsNullOrWhiteSpace(namespaceName) ? "World" : namespaceName;
        return """
            // The Objects list below is maintained by SmashingEditor. Keep it declarative: literal values only.
            // Comments and formatting outside the edited members are preserved across saves.
            using System.Numerics;
            using SmashingEditor.World;

            namespace __NS__;

            public static class __CLASS__
            {
                public static WorldSettings Settings { get; } = new()
                {
                    GroundY = 0f,
                };

                public static WorldObject[] Objects { get; } =
                [
                    new WorldObject
                    {
                        Id = "main",
                        HasCamera = true,
                        Position = new Vector3(0f, 5f, 10f),
                        Rotation = new Vector3(-26.565051f, 0f, 0f),
                        Main = true,
                    },
                ];
            }

            """
            .Replace("__NS__", ns, StringComparison.Ordinal)
            .Replace("__CLASS__", className, StringComparison.Ordinal)
            .Replace("\n", newLine, StringComparison.Ordinal);
    }

    public static string ProjectFile(
        string assemblyName,
        string namespaceName,
        string worldFileName = DefaultWorldFileName,
        string newLine = "\n")
    {
        string assembly = string.IsNullOrWhiteSpace(assemblyName) ? "World" : assemblyName;
        string ns = string.IsNullOrWhiteSpace(namespaceName) ? assembly : namespaceName;
        string world = string.IsNullOrWhiteSpace(worldFileName)
            ? DefaultWorldFileName
            : Path.GetFileName(worldFileName);
        return """
            <Project Sdk="Microsoft.NET.Sdk">
                <PropertyGroup>
                    <TargetFramework>net10.0</TargetFramework>
                    <Nullable>enable</Nullable>
                    <ImplicitUsings>enable</ImplicitUsings>
                    <RootNamespace>__NS__</RootNamespace>
                    <AssemblyName>__ASM__</AssemblyName>
                    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
                </PropertyGroup>
                <ItemGroup>
                    <Compile Include="__WORLD__">
                        <Category>Scene</Category>
                    </Compile>
                </ItemGroup>
                <ItemGroup>
                    <Reference Include="SmashingEditor.World">
                        <HintPath>lib\SmashingEditor.World.dll</HintPath>
                        <Private>true</Private>
                    </Reference>
                </ItemGroup>
            </Project>

            """
            .Replace("__NS__", ns, StringComparison.Ordinal)
            .Replace("__ASM__", assembly, StringComparison.Ordinal)
            .Replace("__WORLD__", world, StringComparison.Ordinal)
            .Replace("\n", newLine, StringComparison.Ordinal);
    }

    public static WorldProjectTarget ResolveProjectTarget(string path, string? namespaceName)
    {
        string full = Path.GetFullPath(path);
        string directory;
        string projectPath;
        string assemblyName;
        string firstWorldPath;

        if (full.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
        {
            projectPath = full;
            directory = Path.GetDirectoryName(full) ?? full;
            assemblyName = Path.GetFileNameWithoutExtension(full);
            firstWorldPath = Path.Combine(directory, DefaultWorldFileName);
        }
        else if (full.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
        {
            directory = Path.GetDirectoryName(full) ?? ".";
            assemblyName = FolderName(directory);
            projectPath = Path.Combine(directory, assemblyName + ".csproj");
            firstWorldPath = full;
        }
        else
        {
            directory = full;
            assemblyName = FolderName(directory);
            projectPath = Path.Combine(directory, assemblyName + ".csproj");
            firstWorldPath = Path.Combine(directory, DefaultWorldFileName);
        }

        if (string.IsNullOrWhiteSpace(assemblyName))
        {
            assemblyName = "World";
        }

        string ns = string.IsNullOrWhiteSpace(namespaceName)
            ? ToNamespace(assemblyName)
            : ToNamespace(namespaceName);

        return new WorldProjectTarget
        {
            Directory = directory,
            ProjectPath = projectPath,
            AssemblyName = assemblyName,
            NamespaceName = ns,
            FirstWorldPath = firstWorldPath,
        };
    }

    public static string ToTypeName(string raw)
    {
        string name = Path.GetFileNameWithoutExtension(raw);
        if (name.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
        {
            name = Path.GetFileNameWithoutExtension(name);
        }

        var builder = new StringBuilder(name.Length);
        foreach (char c in name)
        {
            if (char.IsLetterOrDigit(c) || c == '_')
            {
                builder.Append(c);
            }
        }

        if (builder.Length == 0)
        {
            return "World";
        }

        if (char.IsDigit(builder[0]))
        {
            builder.Insert(0, '_');
        }

        return builder.ToString();
    }

    public static bool TryValidateWorldName(string raw, out string identifier, out string error)
    {
        identifier = string.Empty;
        string trimmed = (raw ?? string.Empty).Trim();
        if (trimmed.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed[..^3];
        }

        if (trimmed.Length == 0)
        {
            error = "name is empty";
            return false;
        }

        if (trimmed.Contains('/') || trimmed.Contains('\\') || trimmed.Contains('.'))
        {
            error = "name must be a single C# identifier";
            return false;
        }

        identifier = ToTypeName(trimmed);
        if (!string.Equals(identifier, trimmed, StringComparison.Ordinal))
        {
            identifier = string.Empty;
            error = "name must be a C# identifier";
            return false;
        }

        if (string.Equals(identifier, Path.GetFileNameWithoutExtension(TypesFileName), StringComparison.OrdinalIgnoreCase)
            || string.Equals(identifier, WorldRuntimeScaffolder.FolderName, StringComparison.OrdinalIgnoreCase)
            || string.Equals(identifier, WorldRuntimeScaffolder.LibFolderName, StringComparison.OrdinalIgnoreCase))
        {
            identifier = string.Empty;
            error = "that name is reserved";
            return false;
        }

        error = string.Empty;
        return true;
    }

    public static string ToNamespace(string raw)
    {
        string[] parts = raw.Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        List<string> names = [];
        foreach (string part in parts)
        {
            string identifier = ToTypeName(part);
            if (identifier.Length > 0)
            {
                names.Add(identifier);
            }
        }

        return names.Count == 0 ? "World" : string.Join('.', names);
    }

    private static string FolderName(string directory)
    {
        string name = Path.GetFileName(directory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        return string.IsNullOrEmpty(name) ? "World" : name;
    }
}
