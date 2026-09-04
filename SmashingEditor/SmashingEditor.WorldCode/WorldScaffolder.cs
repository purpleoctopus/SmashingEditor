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
                        Kind = WorldObjectKind.Camera,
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

    public static string TypesFile(string namespaceName, string newLine = "\n")
    {
        string ns = string.IsNullOrWhiteSpace(namespaceName) ? "World" : namespaceName;
        return """
            using System.Numerics;

            namespace __NS__;

            public enum WorldObjectKind { Mesh, Sprite, Camera, Light }

            public enum WorldMeshShape { Cube, Sphere }

            public enum WorldTextureFilter { Point, Linear }

            public sealed class WorldSettings
            {
                public float GroundY { get; init; }
                public CameraSettings? Camera { get; init; }
                public WorldLight[] Lights { get; init; } = [];
            }

            public sealed class CameraSettings
            {
                public Vector3 Position { get; init; }
                public Vector3 Target { get; init; }
                public float FovDegrees { get; init; } = 45f;
            }

            public enum WorldLightKind { Directional, Point, Spot }

            public enum WorldShadowType { None, Hard, Soft }

            public sealed class WorldLight
            {
                public required string Id { get; init; }
                public WorldLightKind Kind { get; init; }
                public bool Enabled { get; init; } = true;
                public Vector3 Color { get; init; } = Vector3.One;
                public float Intensity { get; init; } = 1f;
                public Vector3 Direction { get; init; } = new(0f, -1f, 0f);
                public Vector3 Position { get; init; }
                public float Range { get; init; } = 10f;
                public float InnerConeDegrees { get; init; } = 20f;
                public float OuterConeDegrees { get; init; } = 30f;
            }

            public sealed class WorldEffectMap
            {
                public required string Parameter { get; init; }
                public string Asset { get; init; } = string.Empty;
            }

            public sealed class WorldEffectParam
            {
                public required string Name { get; init; }
                public float[] Value { get; init; } = [];
            }

            public sealed class WorldObject
            {
                public required string Id { get; init; }
                public WorldObjectKind Kind { get; init; }
                public WorldMeshShape Shape { get; init; }
                public string Asset { get; init; } = string.Empty;
                public string Parent { get; init; } = string.Empty;
                public Vector3 Position { get; init; }
                public Vector3 Rotation { get; init; }
                public Vector3 Scale { get; init; } = Vector3.One;
                public int Layer { get; init; }
                public bool Visible { get; init; } = true;
                public bool Billboard { get; init; }
                public WorldTextureFilter Filter { get; init; }
                public string Effect { get; init; } = string.Empty;
                public WorldEffectMap[] Maps { get; init; } = [];
                public WorldEffectParam[] Params { get; init; } = [];
                public Vector3 Target { get; init; }
                public float FovDegrees { get; init; } = 45f;
                public bool Main { get; init; }
                public WorldLightKind LightKind { get; init; }
                public Vector3 Color { get; init; } = Vector3.One;
                public float Intensity { get; init; } = 1f;
                public float Range { get; init; } = 10f;
                public float InnerConeDegrees { get; init; } = 20f;
                public float OuterConeDegrees { get; init; } = 30f;
                public WorldShadowType ShadowType { get; init; } = WorldShadowType.Soft;
                public Vector3 ShadowColor { get; init; }
                public float ShadowStrength { get; init; } = 1f;
                public int ShadowResolution { get; init; } = 4096;
                public float ShadowBias { get; init; } = 0.001f;
                public float ShadowNormalBias { get; init; } = 0.04f;
                public float ShadowNearPlane { get; init; } = 0.2f;
                public string[] Tags { get; init; } = [];
            }

            """
            .Replace("__NS__", ns, StringComparison.Ordinal)
            .Replace("\n", newLine, StringComparison.Ordinal);
    }

    public static string TypesPath(string worldFilePath) =>
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(worldFilePath)) ?? ".", TypesFileName);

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
                    <Compile Include="WorldTypes.cs" />
                    <Compile Include="__WORLD__">
                        <Category>Scene</Category>
                    </Compile>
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
            || string.Equals(identifier, WorldRuntimeScaffolder.FolderName, StringComparison.OrdinalIgnoreCase))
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
