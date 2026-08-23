namespace SmashingEditor.WorldCode;

/// <summary>
/// MonoGame playback helpers for a world library. Lives in a nested
/// <c>Runtime/</c> project so authored scene files stay free of GraphicsDevice.
/// Files are written only when missing — game-specific asset maps are kept.
/// </summary>
public static class WorldRuntimeScaffolder
{
    public const string FolderName = "Runtime";

    public static void Ensure(string projectDirectory, string namespaceName, string worldProjectFileName)
    {
        string directory = Path.GetFullPath(projectDirectory);
        string ns = string.IsNullOrWhiteSpace(namespaceName) ? "World" : namespaceName;
        string worldProj = string.IsNullOrWhiteSpace(worldProjectFileName)
            ? Path.GetFileName(Directory.GetFiles(directory, "*.csproj").FirstOrDefault() ?? "World.csproj")
            : Path.GetFileName(worldProjectFileName);
        string assembly = Path.GetFileNameWithoutExtension(worldProj);
        string runtimeDir = Path.Combine(directory, FolderName);
        Directory.CreateDirectory(runtimeDir);

        WriteIfMissing(
            Path.Combine(runtimeDir, assembly + ".Runtime.csproj"),
            ProjectFile(ns, assembly, worldProj));
        WriteIfMissing(Path.Combine(runtimeDir, "WorldMath.cs"), Fill(ns, WorldMathFile()));
        WriteIfMissing(Path.Combine(runtimeDir, "WorldCamera.cs"), Fill(ns, WorldCameraFile()));
        WriteIfMissing(Path.Combine(runtimeDir, "WorldProjectLoader.cs"), Fill(ns, WorldProjectLoaderFile()));
        WriteIfMissing(Path.Combine(runtimeDir, "WorldSpawner.cs"), Fill(ns, WorldSpawnerFile()));
        WriteIfMissing(Path.Combine(runtimeDir, "WorldAssets.cs"), Fill(ns, WorldAssetsFile()));
        WriteIfMissing(Path.Combine(runtimeDir, "WorldLighting.cs"), Fill(ns, WorldLightingFile()));
        WriteIfMissing(Path.Combine(runtimeDir, "PrimitiveMeshes.cs"), Fill(ns, PrimitiveMeshesFile()));
        WriteIfMissing(Path.Combine(runtimeDir, "WorldRenderer.cs"), Fill(ns, WorldRendererFile()));
    }

    private static void WriteIfMissing(string path, string contents)
    {
        if (File.Exists(path))
        {
            return;
        }

        AtomicTextFile.Write(path, contents);
    }

    private static string Fill(string ns, string template) =>
        template.Replace("__NS__", ns, StringComparison.Ordinal);

    private static string ProjectFile(string ns, string assembly, string worldProjectFileName) =>
        """
        <Project Sdk="Microsoft.NET.Sdk">
            <PropertyGroup>
                <TargetFramework>net10.0</TargetFramework>
                <Nullable>enable</Nullable>
                <ImplicitUsings>enable</ImplicitUsings>
                <RootNamespace>__NS__.Runtime</RootNamespace>
                <AssemblyName>__ASM__.Runtime</AssemblyName>
                <IsAotCompatible>true</IsAotCompatible>
                <InvariantGlobalization>true</InvariantGlobalization>
            </PropertyGroup>
            <ItemGroup>
                <PackageReference Include="MonoGame.Framework.DesktopGL" Version="3.8.5.1" />
                <ProjectReference Include="..\__WORLDPROJ__" />
            </ItemGroup>
        </Project>

        """
        .Replace("__NS__", ns, StringComparison.Ordinal)
        .Replace("__ASM__", assembly, StringComparison.Ordinal)
        .Replace("__WORLDPROJ__", worldProjectFileName, StringComparison.Ordinal);


    private static string WorldMathFile() =>
        """
using Microsoft.Xna.Framework;
using __NS__;
using Numerics = System.Numerics;

namespace __NS__.Runtime;

public static class WorldMath
{
    public const float PixelsPerUnit = 100f;

    public static Vector3 ToXna(Numerics.Vector3 value) => new(value.X, value.Y, value.Z);

    public static Matrix LocalMatrix(WorldObject obj)
    {
        Vector3 position = ToXna(obj.Position);
        Vector3 rotation = ToXna(obj.Rotation);
        Vector3 scale = ToXna(obj.Scale);
        return Matrix.CreateScale(scale)
               * Matrix.CreateFromYawPitchRoll(
                   MathHelper.ToRadians(rotation.Y),
                   MathHelper.ToRadians(rotation.X),
                   MathHelper.ToRadians(rotation.Z))
               * Matrix.CreateTranslation(position);
    }

    public static Matrix WorldMatrix(WorldObject obj, IReadOnlyList<WorldObject> objects)
    {
        HashSet<string> visiting = [];
        return WorldMatrix(obj, objects, visiting);
    }

    private static Matrix WorldMatrix(WorldObject obj, IReadOnlyList<WorldObject> objects, HashSet<string> visiting)
    {
        if (!visiting.Add(obj.Id))
        {
            return LocalMatrix(obj);
        }

        if (string.IsNullOrWhiteSpace(obj.Parent))
        {
            return LocalMatrix(obj);
        }

        WorldObject? parent = Find(objects, obj.Parent);
        if (parent is null)
        {
            return LocalMatrix(obj);
        }

        return LocalMatrix(obj) * WorldMatrix(parent, objects, visiting);
    }

    public static Vector3 WorldOrigin(WorldObject obj, IReadOnlyList<WorldObject> objects) =>
        WorldMatrix(obj, objects).Translation;

    public static Matrix ViewMatrix(WorldObject camera, IReadOnlyList<WorldObject> objects)
    {
        Matrix world = WorldMatrix(camera, objects);
        if (!world.Decompose(out _, out Quaternion rotation, out Vector3 position))
        {
            position = world.Translation;
            rotation = Quaternion.Identity;
        }

        return Matrix.Invert(Matrix.CreateFromQuaternion(rotation) * Matrix.CreateTranslation(position));
    }

    public static Matrix SpriteWorld(
        WorldObject obj,
        IReadOnlyList<WorldObject> objects,
        Vector3 visualScale,
        Vector3 cameraPosition)
    {
        Vector3 position = ToXna(obj.Position);
        Vector3 rotation = ToXna(obj.Rotation);
        Matrix local = Matrix.CreateScale(visualScale)
                       * Matrix.CreateFromYawPitchRoll(
                           MathHelper.ToRadians(rotation.Y),
                           MathHelper.ToRadians(rotation.X),
                           MathHelper.ToRadians(rotation.Z))
                       * Matrix.CreateTranslation(position);

        WorldObject? parent = string.IsNullOrWhiteSpace(obj.Parent) ? null : Find(objects, obj.Parent);
        Matrix world = parent is null ? local : local * WorldMatrix(parent, objects);
        if (!obj.Billboard)
        {
            return world;
        }

        if (!world.Decompose(out Vector3 lossyScale, out _, out Vector3 origin))
        {
            origin = world.Translation;
            lossyScale = visualScale;
        }

        return BillboardWorld(origin, lossyScale, cameraPosition, rotation);
    }

    public static Matrix BillboardWorld(Vector3 position, Vector3 scale, Vector3 cameraPosition, Vector3 rotationDegrees)
    {
        Vector3 toCamera = cameraPosition - position;
        toCamera.Y = 0f;
        if (toCamera.LengthSquared() < 1e-8f)
        {
            toCamera = Vector3.Backward;
        }
        else
        {
            toCamera.Normalize();
        }

        Vector3 z = -toCamera;
        Vector3 x = Vector3.Cross(Vector3.Up, z);
        if (x.LengthSquared() < 1e-8f)
        {
            x = Vector3.Right;
        }
        else
        {
            x.Normalize();
        }

        Vector3 y = Vector3.Cross(z, x);
        Matrix facing = new(
            x.X, x.Y, x.Z, 0f,
            y.X, y.Y, y.Z, 0f,
            z.X, z.Y, z.Z, 0f,
            0f, 0f, 0f, 1f);

        return Matrix.CreateScale(scale)
               * Matrix.CreateFromYawPitchRoll(
                   MathHelper.ToRadians(rotationDegrees.Y),
                   MathHelper.ToRadians(rotationDegrees.X),
                   MathHelper.ToRadians(rotationDegrees.Z))
               * facing
               * Matrix.CreateTranslation(position);
    }

    public static Vector3 SpriteVisualScale(WorldObject obj, Point? texturePixels)
    {
        Vector3 scale = ToXna(obj.Scale);
        if (texturePixels is Point pixels && PixelsPerUnit > 0f)
        {
            return new Vector3(
                scale.X * (pixels.X / PixelsPerUnit),
                scale.Y * (pixels.Y / PixelsPerUnit),
                scale.Z);
        }

        return scale;
    }

    public static Vector3 LightTravel(Matrix world)
    {
        Vector3 travel = Vector3.TransformNormal(Vector3.Down, world);
        if (travel.LengthSquared() < 1e-12f)
        {
            return Vector3.Down;
        }

        travel.Normalize();
        return travel;
    }

    public static WorldObject? Find(IReadOnlyList<WorldObject> objects, string id)
    {
        for (int i = 0; i < objects.Count; i++)
        {
            if (objects[i].Id == id)
            {
                return objects[i];
            }
        }

        return null;
    }
}
""";

    private static string WorldCameraFile() =>
        """
using Microsoft.Xna.Framework;
using __NS__;

namespace __NS__.Runtime;

public readonly struct WorldView
{
    public WorldView(Vector3 position, Matrix view, Matrix projection)
    {
        Position = position;
        View = view;
        Projection = projection;
    }

    public Vector3 Position { get; }
    public Matrix View { get; }
    public Matrix Projection { get; }
}

public static class WorldCamera
{
    public const float DefaultFovDegrees = 45f;
    public const float NearPlane = 0.1f;
    public const float FarPlane = 200f;

    /// <summary>
    /// Builds the gameplay view from an authored camera object. Identity rotation looks along −Z.
    /// Returns false when <paramref name="camera"/> is null or not <see cref="WorldObjectKind.Camera"/>.
    /// </summary>
    public static bool TrySwitch(
        WorldObject? camera,
        IReadOnlyList<WorldObject> objects,
        float aspectRatio,
        out WorldView view,
        float nearPlane = NearPlane,
        float farPlane = FarPlane)
    {
        if (camera is null || camera.Kind != WorldObjectKind.Camera)
        {
            view = default;
            return false;
        }

        float fov = camera.FovDegrees > 0f ? camera.FovDegrees : DefaultFovDegrees;
        float aspect = aspectRatio > 0f ? aspectRatio : 1f;
        view = new WorldView(
            WorldMath.WorldOrigin(camera, objects),
            WorldMath.ViewMatrix(camera, objects),
            Matrix.CreatePerspectiveFieldOfView(
                MathHelper.ToRadians(fov),
                aspect,
                nearPlane,
                farPlane));
        return true;
    }
}
""";

    private static string WorldProjectLoaderFile() =>
        """
using __NS__;

namespace __NS__.Runtime;

public readonly record struct WorldSceneSource(string Name, WorldSettings Settings, WorldObject[] Objects);

public readonly record struct LoadedWorld(string Name, WorldSettings Settings, WorldObject[] Objects);

/// <summary>
/// Loads authored scenes. <see cref="Load"/> is one world; <see cref="LoadAll"/> merges
/// several and prefixes ids so two files can both have "main".
/// </summary>
public static class WorldProjectLoader
{
    public static LoadedWorld Load(WorldSceneSource scene) =>
        new(scene.Name, scene.Settings, scene.Objects);

    public static LoadedWorld LoadAll(WorldSceneSource[] scenes)
    {
        if (scenes.Length == 0)
        {
            throw new InvalidOperationException("The World project contains no Scene files.");
        }

        List<WorldObject> objects = new();
        for (int i = 0; i < scenes.Length; i++)
        {
            WorldSceneSource scene = scenes[i];
            for (int j = 0; j < scene.Objects.Length; j++)
            {
                objects.Add(Relocate(scene.Name, scene.Objects[j]));
            }
        }

        return new LoadedWorld("World project", scenes[0].Settings, [.. objects]);
    }

    private static WorldObject Relocate(string scene, WorldObject obj)
    {
        string prefix = scene + ":";
        string parent = string.IsNullOrWhiteSpace(obj.Parent) ? string.Empty : prefix + obj.Parent;
        WorldEffectMap[] maps = obj.Maps.Length == 0 ? obj.Maps : CopyMaps(obj.Maps);
        return new WorldObject
        {
            Id = prefix + obj.Id,
            Kind = obj.Kind,
            Shape = obj.Shape,
            Asset = obj.Asset,
            Parent = parent,
            Position = obj.Position,
            Rotation = obj.Rotation,
            Scale = obj.Scale,
            Layer = obj.Layer,
            Visible = obj.Visible,
            Billboard = obj.Billboard,
            Filter = obj.Filter,
            Effect = obj.Effect,
            Maps = maps,
            Target = obj.Target,
            FovDegrees = obj.FovDegrees,
            Main = obj.Main,
            LightKind = obj.LightKind,
            Color = obj.Color,
            Intensity = obj.Intensity,
            Range = obj.Range,
            InnerConeDegrees = obj.InnerConeDegrees,
            OuterConeDegrees = obj.OuterConeDegrees,
            Tags = obj.Tags
        };
    }

    private static WorldEffectMap[] CopyMaps(WorldEffectMap[] maps)
    {
        WorldEffectMap[] copy = new WorldEffectMap[maps.Length];
        for (int i = 0; i < maps.Length; i++)
        {
            copy[i] = new WorldEffectMap
            {
                Parameter = maps[i].Parameter,
                Asset = maps[i].Asset
            };
        }

        return copy;
    }
}
""";

    private static string WorldSpawnerFile() =>
        """
using Microsoft.Xna.Framework;
using __NS__;

namespace __NS__.Runtime;

public readonly record struct WorldSpawn(WorldObject Source, Matrix World, Vector3 Origin);

public static class WorldSpawner
{
    public static WorldSpawn[] Build(WorldObject[] objects)
    {
        WorldSpawn[] spawns = new WorldSpawn[objects.Length];
        for (int i = 0; i < objects.Length; i++)
        {
            WorldObject obj = objects[i];
            Matrix world = WorldMath.WorldMatrix(obj, objects);
            spawns[i] = new WorldSpawn(obj, world, world.Translation);
        }

        return spawns;
    }
}
""";

    private static string WorldAssetsFile() =>
        """
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;

namespace __NS__.Runtime;

/// <summary>
/// Explicit Asset → Content.Load map. Unknown keys become placeholders; missing files do not throw.
/// </summary>
public sealed class WorldAssets
{
    private readonly ContentManager _content;
    private readonly Dictionary<string, Texture2D> _textures = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Model> _models = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Effect> _effects = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _missing = new(StringComparer.OrdinalIgnoreCase);

    public WorldAssets(ContentManager content)
    {
        _content = content;
    }

    public Texture2D? Texture(string asset) =>
        TryGet(asset, _textures, LoadOrNull<Texture2D>);

    public Model? Model(string asset) =>
        TryGet(asset, _models, LoadOrNull<Model>);

    public Effect? Effect(string asset) =>
        TryGet(asset, _effects, LoadOrNull<Effect>);




    private T? TryGet<T>(string asset, Dictionary<string, T> cache, Func<string, T?> loader)
        where T : class
    {
        if (string.IsNullOrWhiteSpace(asset) || _missing.Contains(asset))
        {
            return null;
        }

        if (cache.TryGetValue(asset, out T? loaded))
        {
            return loaded;
        }

        T? value = loader(asset);
        if (value is null)
        {
            return null;
        }

        cache[asset] = value;
        return value;
    }

    private T? LoadOrNull<T>(string asset)
    {
        try
        {
            return _content.Load<T>(asset);
        }
        catch (Exception exception)
        {
            Warn(asset, exception.Message);
            return default;
        }
    }


    private void Warn(string asset, string reason)
    {
        if (_missing.Add(asset))
        {
            Console.WriteLine($"World asset '{asset}' skipped: {reason}");
        }
    }
}
""";

    private static string WorldLightingFile() =>
        """
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using __NS__;

namespace __NS__.Runtime;

public readonly record struct PackedLight(
    WorldLightKind Kind,
    Vector3 Color,
    Vector3 Position,
    Vector3 Direction,
    float Range,
    float InnerConeDegrees,
    float OuterConeDegrees);

public static class WorldLighting
{
    public const int MaxSlots = 3;

    public static readonly Vector3 DefaultKeyDirection =
        Vector3.Normalize(new Vector3(-0.5265408f, -0.5735765f, -0.6275069f));

    public static PackedLight[] Collect(WorldSpawn[] spawns, WorldSettings settings)
    {
        List<PackedLight> lights = [];
        for (int i = 0; i < spawns.Length && lights.Count < MaxSlots; i++)
        {
            WorldObject obj = spawns[i].Source;
            if (obj.Kind != WorldObjectKind.Light || !obj.Visible)
            {
                continue;
            }

            lights.Add(new PackedLight(
                obj.LightKind,
                WorldMath.ToXna(obj.Color) * MathF.Max(obj.Intensity, 0f),
                spawns[i].Origin,
                WorldMath.LightTravel(spawns[i].World),
                obj.Range,
                obj.InnerConeDegrees,
                obj.OuterConeDegrees));
        }

        if (lights.Count == 0)
        {
            foreach (WorldLight light in settings.Lights)
            {
                if (!light.Enabled || lights.Count >= MaxSlots)
                {
                    continue;
                }

                lights.Add(new PackedLight(
                    light.Kind,
                    WorldMath.ToXna(light.Color) * MathF.Max(light.Intensity, 0f),
                    WorldMath.ToXna(light.Position),
                    Vector3.Normalize(WorldMath.ToXna(light.Direction)),
                    light.Range,
                    light.InnerConeDegrees,
                    light.OuterConeDegrees));
            }
        }

        return [.. lights];
    }

    public static void Apply(BasicEffect effect, PackedLight[] lights, Vector3 objectPosition)
    {
        if (lights.Length == 0)
        {
            effect.EnableDefaultLighting();
            effect.AmbientLightColor = new Vector3(0.28f);
            return;
        }

        effect.LightingEnabled = true;
        effect.PreferPerPixelLighting = false;
        effect.AmbientLightColor = new Vector3(0.22f, 0.22f, 0.24f);
        DirectionalLight[] slots = [effect.DirectionalLight0, effect.DirectionalLight1, effect.DirectionalLight2];
        for (int i = 0; i < slots.Length; i++)
        {
            slots[i].Enabled = false;
        }

        int used = 0;
        for (int i = 0; i < lights.Length && used < slots.Length; i++)
        {
            if (TryBind(slots[used], lights[i], objectPosition))
            {
                used++;
            }
        }
    }

    public static void ApplyCustom(Effect effect, Matrix world, Matrix view, Matrix projection, Vector3 diffuse, Texture2D? texture, WorldEffectMap[] maps, WorldAssets assets)
    {
        Set(effect, "World", world);
        Set(effect, "View", view);
        Set(effect, "Projection", projection);
        Set(effect, "WorldViewProjection", world * view * projection);
        Matrix inverse = Matrix.Invert(world);
        if (float.IsFinite(inverse.M11) && !float.IsInfinity(inverse.M11))
        {
            Set(effect, "WorldInverseTranspose", Matrix.Transpose(inverse));
        }

        Set(effect, "DiffuseColor", diffuse);
        SetFloatOrBool(effect, "TextureEnabled", texture is not null);
        if (texture is not null)
        {
            Set(effect, "Texture", texture);
        }

        bool mask = false;
        for (int i = 0; i < maps.Length; i++)
        {
            WorldEffectMap map = maps[i];
            if (string.IsNullOrWhiteSpace(map.Parameter) || string.IsNullOrWhiteSpace(map.Asset))
            {
                continue;
            }

            Texture2D? extra = assets.Texture(map.Asset);
            if (extra is null)
            {
                continue;
            }

            Set(effect, map.Parameter, extra);
            if (string.Equals(map.Parameter, "MaskTexture", StringComparison.Ordinal))
            {
                mask = true;
            }
        }

        SetFloatOrBool(effect, "MaskEnabled", mask);
        Set(effect, "Alpha", 1f);
    }

    private static bool TryBind(DirectionalLight slot, PackedLight light, Vector3 objectPosition)
    {
        Vector3 color = light.Color;
        Vector3 direction;
        switch (light.Kind)
        {
            case WorldLightKind.Directional:
                direction = light.Direction;
                break;
            case WorldLightKind.Point:
            case WorldLightKind.Spot:
                if (!float.IsFinite(light.Range) || light.Range <= 0f)
                {
                    return false;
                }

                Vector3 travel = objectPosition - light.Position;
                float distance = travel.Length();
                if (distance < 1e-4f)
                {
                    return false;
                }

                direction = travel / distance;
                float atten = 1f - MathF.Min(distance / light.Range, 1f);
                atten *= atten;
                if (light.Kind == WorldLightKind.Spot)
                {
                    Vector3 spotDir = light.Direction;
                    if (spotDir.LengthSquared() < 1e-8f)
                    {
                        return false;
                    }

                    spotDir.Normalize();
                    float cone = Vector3.Dot(direction, spotDir);
                    float inner = MathF.Cos(MathHelper.ToRadians(MathF.Max(light.InnerConeDegrees, 0.1f)));
                    float outer = MathF.Cos(MathHelper.ToRadians(MathF.Max(light.OuterConeDegrees, light.InnerConeDegrees + 0.1f)));
                    atten *= MathHelper.Clamp((cone - outer) / MathF.Max(inner - outer, 1e-4f), 0f, 1f);
                }

                color *= atten;
                break;
            default:
                return false;
        }

        if (direction.LengthSquared() < 1e-8f || color.LengthSquared() < 1e-8f)
        {
            return false;
        }

        slot.Enabled = true;
        slot.DiffuseColor = color;
        slot.SpecularColor = color * 0.25f;
        slot.Direction = direction;
        return true;
    }

    private static void Set(Effect effect, string name, Matrix value) =>
        effect.Parameters[name]?.SetValue(value);

    private static void Set(Effect effect, string name, Vector3 value) =>
        effect.Parameters[name]?.SetValue(value);

    private static void Set(Effect effect, string name, float value) =>
        effect.Parameters[name]?.SetValue(value);

    private static void Set(Effect effect, string name, Texture2D value) =>
        effect.Parameters[name]?.SetValue(value);

    private static void SetFloatOrBool(Effect effect, string name, bool value)
    {
        EffectParameter? parameter = effect.Parameters[name];
        if (parameter is null)
        {
            return;
        }

        if (parameter.ParameterType == EffectParameterType.Bool)
        {
            parameter.SetValue(value);
            return;
        }

        parameter.SetValue(value ? 1f : 0f);
    }
}
""";

    private static string PrimitiveMeshesFile() =>
        """
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace __NS__.Runtime;

public sealed class PrimitiveMeshes : IDisposable
{
    public PrimitiveMeshes(GraphicsDevice device)
    {
        BuildCube(out VertexPositionNormalTexture[] cubeVerts, out short[] cubeInds);
        CubeVertices = CreateVertices(device, cubeVerts);
        CubeIndices = CreateIndices(device, cubeInds);
        CubePrimitives = cubeInds.Length / 3;

        BuildSphere(out VertexPositionNormalTexture[] sphereVerts, out short[] sphereInds);
        SphereVertices = CreateVertices(device, sphereVerts);
        SphereIndices = CreateIndices(device, sphereInds);
        SpherePrimitives = sphereInds.Length / 3;

        BuildQuad(out VertexPositionNormalTexture[] quadVerts, out short[] quadInds);
        QuadVertices = CreateVertices(device, quadVerts);
        QuadIndices = CreateIndices(device, quadInds);
        QuadPrimitives = quadInds.Length / 3;
    }

    public VertexBuffer CubeVertices { get; }
    public IndexBuffer CubeIndices { get; }
    public int CubePrimitives { get; }

    public VertexBuffer SphereVertices { get; }
    public IndexBuffer SphereIndices { get; }
    public int SpherePrimitives { get; }

    public VertexBuffer QuadVertices { get; }
    public IndexBuffer QuadIndices { get; }
    public int QuadPrimitives { get; }

    public void Dispose()
    {
        CubeVertices.Dispose();
        CubeIndices.Dispose();
        SphereVertices.Dispose();
        SphereIndices.Dispose();
        QuadVertices.Dispose();
        QuadIndices.Dispose();
    }

    private static VertexBuffer CreateVertices(GraphicsDevice device, VertexPositionNormalTexture[] vertices)
    {
        VertexBuffer buffer = new(device, VertexPositionNormalTexture.VertexDeclaration, vertices.Length, BufferUsage.WriteOnly);
        buffer.SetData(vertices);
        return buffer;
    }

    private static IndexBuffer CreateIndices(GraphicsDevice device, short[] indices)
    {
        IndexBuffer buffer = new(device, IndexElementSize.SixteenBits, indices.Length, BufferUsage.WriteOnly);
        buffer.SetData(indices);
        return buffer;
    }

    private static void BuildCube(out VertexPositionNormalTexture[] vertices, out short[] indices)
    {
        Vector3 lbf = new(-0.5f, 0f, 0.5f);
        Vector3 rbf = new(0.5f, 0f, 0.5f);
        Vector3 rtf = new(0.5f, 1f, 0.5f);
        Vector3 ltf = new(-0.5f, 1f, 0.5f);
        Vector3 lbb = new(-0.5f, 0f, -0.5f);
        Vector3 rbb = new(0.5f, 0f, -0.5f);
        Vector3 rtb = new(0.5f, 1f, -0.5f);
        Vector3 ltb = new(-0.5f, 1f, -0.5f);

        List<VertexPositionNormalTexture> verts = new(24);
        List<short> inds = new(36);
        AddFace(verts, inds, lbf, rbf, rtf, ltf, Vector3.Backward);
        AddFace(verts, inds, rbb, lbb, ltb, rtb, Vector3.Forward);
        AddFace(verts, inds, lbb, lbf, ltf, ltb, Vector3.Left);
        AddFace(verts, inds, rbf, rbb, rtb, rtf, Vector3.Right);
        AddFace(verts, inds, ltf, rtf, rtb, ltb, Vector3.Up);
        AddFace(verts, inds, lbb, rbb, rbf, lbf, Vector3.Down);
        vertices = [.. verts];
        indices = [.. inds];
    }

    private static void BuildSphere(out VertexPositionNormalTexture[] vertices, out short[] indices)
    {
        const int slices = 16;
        const int stacks = 12;
        const float radius = 0.5f;
        Vector3 center = new(0f, 0.5f, 0f);

        List<VertexPositionNormalTexture> verts = new((stacks + 1) * (slices + 1));
        List<short> inds = new(stacks * slices * 6);

        for (int stack = 0; stack <= stacks; stack++)
        {
            float v = stack / (float)stacks;
            float phi = MathF.PI * v;
            float y = MathF.Cos(phi);
            float ring = MathF.Sin(phi);
            for (int slice = 0; slice <= slices; slice++)
            {
                float u = slice / (float)slices;
                float theta = MathF.Tau * u;
                Vector3 normal = new(ring * MathF.Sin(theta), y, ring * MathF.Cos(theta));
                verts.Add(new VertexPositionNormalTexture(center + normal * radius, normal, new Vector2(u, v)));
            }
        }

        int stride = slices + 1;
        for (int stack = 0; stack < stacks; stack++)
        {
            for (int slice = 0; slice < slices; slice++)
            {
                short a = (short)(stack * stride + slice);
                short b = (short)(a + 1);
                short c = (short)(a + stride);
                short d = (short)(c + 1);
                inds.Add(a);
                inds.Add(c);
                inds.Add(b);
                inds.Add(b);
                inds.Add(c);
                inds.Add(d);
            }
        }

        vertices = [.. verts];
        indices = [.. inds];
    }

    private static void BuildQuad(out VertexPositionNormalTexture[] vertices, out short[] indices)
    {
        Vector3 n = Vector3.Forward;
        vertices =
        [
            new VertexPositionNormalTexture(new Vector3(-0.5f, 0f, 0f), n, new Vector2(0f, 1f)),
            new VertexPositionNormalTexture(new Vector3(0.5f, 0f, 0f), n, new Vector2(1f, 1f)),
            new VertexPositionNormalTexture(new Vector3(0.5f, 1f, 0f), n, new Vector2(1f, 0f)),
            new VertexPositionNormalTexture(new Vector3(-0.5f, 1f, 0f), n, new Vector2(0f, 0f))
        ];
        indices = [0, 1, 2, 0, 2, 3];
    }

    private static void AddFace(
        List<VertexPositionNormalTexture> vertices,
        List<short> indices,
        Vector3 a,
        Vector3 b,
        Vector3 c,
        Vector3 d,
        Vector3 normal)
    {
        short start = (short)vertices.Count;
        vertices.Add(new VertexPositionNormalTexture(a, normal, Vector2.Zero));
        vertices.Add(new VertexPositionNormalTexture(b, normal, Vector2.UnitX));
        vertices.Add(new VertexPositionNormalTexture(c, normal, Vector2.One));
        vertices.Add(new VertexPositionNormalTexture(d, normal, Vector2.UnitY));
        indices.Add(start);
        indices.Add((short)(start + 1));
        indices.Add((short)(start + 2));
        indices.Add(start);
        indices.Add((short)(start + 2));
        indices.Add((short)(start + 3));
    }
}
""";

    private static string WorldRendererFile() =>
        """
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using __NS__;

namespace __NS__.Runtime;

public sealed class WorldRenderer : IDisposable
{
    private static readonly Color MeshTint = new(214, 122, 64);
    private static readonly Color SpriteTint = new(72, 168, 196);

    private readonly GraphicsDevice _device;
    private readonly PrimitiveMeshes _primitives;
    private readonly BasicEffect _lit;
    private readonly WorldAssets _assets;

    public WorldRenderer(GraphicsDevice device, WorldAssets assets)
    {
        _device = device;
        _assets = assets;
        _primitives = new PrimitiveMeshes(device);
        _lit = new BasicEffect(device)
        {
            LightingEnabled = true,
            TextureEnabled = false,
            VertexColorEnabled = false,
            PreferPerPixelLighting = false
        };
        _lit.EnableDefaultLighting();
        _lit.AmbientLightColor = new Vector3(0.28f);
    }

    public void Draw(
        LoadedWorld world,
        WorldSpawn[] spawns,
        PackedLight[] lights,
        Matrix view,
        Matrix projection,
        Vector3 cameraPosition)
    {
        _lit.View = view;
        _lit.Projection = projection;

        _device.DepthStencilState = DepthStencilState.Default;
        _device.BlendState = BlendState.Opaque;
        _device.RasterizerState = RasterizerState.CullClockwise;

        for (int i = 0; i < spawns.Length; i++)
        {
            WorldObject obj = spawns[i].Source;
            if (!obj.Visible || obj.Kind != WorldObjectKind.Mesh)
            {
                continue;
            }

            DrawMesh(obj, spawns[i], lights, view, projection);
        }

        List<(WorldSpawn Spawn, float Distance)> sprites = [];
        for (int i = 0; i < spawns.Length; i++)
        {
            WorldObject obj = spawns[i].Source;
            if (!obj.Visible || obj.Kind != WorldObjectKind.Sprite)
            {
                continue;
            }

            float distance = Vector3.DistanceSquared(spawns[i].Origin, cameraPosition);
            sprites.Add((spawns[i], distance));
        }

        sprites.Sort(static (a, b) =>
        {
            int layer = a.Spawn.Source.Layer.CompareTo(b.Spawn.Source.Layer);
            return layer != 0 ? layer : b.Distance.CompareTo(a.Distance);
        });

        _device.RasterizerState = RasterizerState.CullNone;
        _device.DepthStencilState = DepthStencilState.DepthRead;
        _device.BlendState = BlendState.AlphaBlend;

        for (int i = 0; i < sprites.Count; i++)
        {
            DrawSprite(sprites[i].Spawn, world.Objects, view, projection, cameraPosition);
        }
    }

    public void Dispose()
    {
        _primitives.Dispose();
        _lit.Dispose();
    }

    private void DrawMesh(WorldObject obj, WorldSpawn spawn, PackedLight[] lights, Matrix view, Matrix projection)
    {
        Model? model = string.IsNullOrWhiteSpace(obj.Asset) ? null : _assets.Model(obj.Asset);
        Effect? custom = string.IsNullOrWhiteSpace(obj.Effect) ? null : _assets.Effect(obj.Effect);
        Matrix world = spawn.World;

        if (model is not null)
        {
            DrawModel(model, obj, world, lights, view, projection, custom);
            return;
        }

        bool sphere = obj.Shape == WorldMeshShape.Sphere;
        VertexBuffer vertices = sphere ? _primitives.SphereVertices : _primitives.CubeVertices;
        IndexBuffer indices = sphere ? _primitives.SphereIndices : _primitives.CubeIndices;
        int primitives = sphere ? _primitives.SpherePrimitives : _primitives.CubePrimitives;
        DrawIndexed(obj, world, lights, view, projection, custom, vertices, indices, primitives, MeshTint.ToVector3(), texture: null);
    }

    private void DrawModel(
        Model model,
        WorldObject obj,
        Matrix world,
        PackedLight[] lights,
        Matrix view,
        Matrix projection,
        Effect? custom)
    {
        Matrix[] bones = new Matrix[model.Bones.Count];
        model.CopyAbsoluteBoneTransformsTo(bones);
        foreach (ModelMesh mesh in model.Meshes)
        {
            Matrix meshWorld = bones[mesh.ParentBone.Index] * world;
            foreach (ModelMeshPart part in mesh.MeshParts)
            {
                Texture2D? texture = null;
                if (part.Effect is BasicEffect baked)
                {
                    texture = baked.Texture;
                }

                _device.SetVertexBuffer(part.VertexBuffer);
                _device.Indices = part.IndexBuffer;
                if (custom is not null && TryCustom(custom, obj, meshWorld, view, projection, Vector3.One, texture))
                {
                    DrawPart(custom, part);
                    continue;
                }

                WorldLighting.Apply(_lit, lights, meshWorld.Translation);
                _lit.World = meshWorld;
                _lit.TextureEnabled = texture is not null;
                _lit.Texture = texture;
                _lit.DiffuseColor = Vector3.One;
                DrawPart(_lit, part);
                _lit.Texture = null;
                _lit.TextureEnabled = false;
            }
        }
    }

    private void DrawSprite(
        WorldSpawn spawn,
        IReadOnlyList<WorldObject> objects,
        Matrix view,
        Matrix projection,
        Vector3 cameraPosition)
    {
        WorldObject obj = spawn.Source;
        Texture2D? texture = string.IsNullOrWhiteSpace(obj.Asset) ? null : _assets.Texture(obj.Asset);
        Point? pixels = texture is null ? null : new Point(texture.Width, texture.Height);
        Vector3 visual = WorldMath.SpriteVisualScale(obj, pixels);
        Matrix world = WorldMath.SpriteWorld(obj, objects, visual, cameraPosition);

        _device.SamplerStates[0] = obj.Filter == WorldTextureFilter.Linear
            ? SamplerState.LinearClamp
            : SamplerState.PointClamp;

        Effect? custom = string.IsNullOrWhiteSpace(obj.Effect) ? null : _assets.Effect(obj.Effect);
        Vector3 diffuse = texture is null ? SpriteTint.ToVector3() : Vector3.One;
        DrawIndexed(
            obj,
            world,
            lights: [],
            view,
            projection,
            custom,
            _primitives.QuadVertices,
            _primitives.QuadIndices,
            _primitives.QuadPrimitives,
            diffuse,
            texture,
            lit: false);
    }

    private void DrawIndexed(
        WorldObject obj,
        Matrix world,
        PackedLight[] lights,
        Matrix view,
        Matrix projection,
        Effect? custom,
        VertexBuffer vertices,
        IndexBuffer indices,
        int primitiveCount,
        Vector3 diffuse,
        Texture2D? texture,
        bool lit = true)
    {
        if (custom is not null && TryCustom(custom, obj, world, view, projection, diffuse, texture))
        {
            DrawIndexedEffect(custom, vertices, indices, primitiveCount);
            return;
        }

        if (lit)
        {
            WorldLighting.Apply(_lit, lights, world.Translation);
            _lit.LightingEnabled = true;
        }
        else
        {
            _lit.LightingEnabled = false;
        }

        _lit.World = world;
        _lit.TextureEnabled = texture is not null;
        _lit.Texture = texture;
        _lit.DiffuseColor = diffuse;
        DrawIndexedEffect(_lit, vertices, indices, primitiveCount);
        _lit.Texture = null;
        _lit.TextureEnabled = false;
        _lit.LightingEnabled = true;
    }

    private bool TryCustom(
        Effect effect,
        WorldObject obj,
        Matrix world,
        Matrix view,
        Matrix projection,
        Vector3 diffuse,
        Texture2D? texture)
    {
        try
        {
            WorldLighting.ApplyCustom(effect, world, view, projection, diffuse, texture, obj.Maps, _assets);
            return effect.CurrentTechnique is not null;
        }
        catch (Exception exception)
        {
            Console.WriteLine($"World effect '{obj.Effect}' skipped: {exception.Message}");
            return false;
        }
    }

    private void DrawIndexedEffect(Effect effect, VertexBuffer vertices, IndexBuffer indices, int primitiveCount)
    {
        _device.SetVertexBuffer(vertices);
        _device.Indices = indices;
        foreach (EffectPass pass in effect.CurrentTechnique.Passes)
        {
            pass.Apply();
            _device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, primitiveCount);
        }
    }

    private void DrawPart(Effect effect, ModelMeshPart part)
    {
        foreach (EffectPass pass in effect.CurrentTechnique.Passes)
        {
            pass.Apply();
            _device.DrawIndexedPrimitives(
                PrimitiveType.TriangleList,
                part.VertexOffset,
                part.StartIndex,
                part.PrimitiveCount);
        }
    }
}
""";

}
