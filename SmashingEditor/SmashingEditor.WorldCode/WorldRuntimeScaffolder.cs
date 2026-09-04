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
        WriteIfMissing(Path.Combine(runtimeDir, "WorldShadowAtlas.cs"), Fill(ns, WorldShadowAtlasFile()));
        WriteIfMissing(Path.Combine(runtimeDir, "WorldShadows.cs"), Fill(ns, WorldShadowsFile()));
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
        WorldEffectParam[] parameters = obj.Params.Length == 0 ? obj.Params : CopyParams(obj.Params);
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
            Params = parameters,
            Target = obj.Target,
            FovDegrees = obj.FovDegrees,
            Main = obj.Main,
            LightKind = obj.LightKind,
            Color = obj.Color,
            Intensity = obj.Intensity,
            Range = obj.Range,
            InnerConeDegrees = obj.InnerConeDegrees,
            OuterConeDegrees = obj.OuterConeDegrees,
            ShadowType = obj.ShadowType,
            ShadowColor = obj.ShadowColor,
            ShadowStrength = obj.ShadowStrength,
            ShadowResolution = obj.ShadowResolution,
            ShadowBias = obj.ShadowBias,
            ShadowNormalBias = obj.ShadowNormalBias,
            ShadowNearPlane = obj.ShadowNearPlane,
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

    private static WorldEffectParam[] CopyParams(WorldEffectParam[] parameters)
    {
        WorldEffectParam[] copy = new WorldEffectParam[parameters.Length];
        for (int i = 0; i < parameters.Length; i++)
        {
            copy[i] = new WorldEffectParam
            {
                Name = parameters[i].Name,
                Value = parameters[i].Value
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
    float OuterConeDegrees,
    WorldShadowType ShadowType = WorldShadowType.Soft,
    Vector3 ShadowColor = default,
    float ShadowStrength = 1f,
    int ShadowResolution = 4096,
    float ShadowBias = 0.001f,
    float ShadowNormalBias = 0.04f,
    float ShadowNearPlane = 0.2f);

public static class WorldLighting
{
    public const int MaxShaderShadowSlots = 3;

    public const int MaxShadowMaps = MaxShaderShadowSlots;

    public const int MaxSlots = MaxShaderShadowSlots;

    public const int MaxAtlasLights = 8;

    public const int MaxVisibleLights = 256;

    public const int MaxPerObjectLights = 9;

    public const int MaxAdditionalLights = 8;

    public const int AdditionalTexelsPerLight = 9;

    public const int AdditionalTextureWidth = MaxAdditionalLights * AdditionalTexelsPerLight;

    public const int ShadowParamTexelsPerLight = 2;

    public const int ShadowParamTextureWidth = MaxAtlasLights * ShadowParamTexelsPerLight;

    public static readonly Vector3 DefaultKeyDirection =
        Vector3.Normalize(new Vector3(-0.5265408f, -0.5735765f, -0.6275069f));

    public static PackedLight[] Collect(WorldSpawn[] spawns, WorldSettings settings)
    {
        List<PackedLight> lights = [];
        for (int i = 0; i < spawns.Length && lights.Count < MaxVisibleLights; i++)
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
                obj.OuterConeDegrees,
                obj.ShadowType,
                WorldMath.ToXna(obj.ShadowColor),
                obj.ShadowStrength,
                obj.ShadowResolution,
                obj.ShadowBias,
                obj.ShadowNormalBias,
                obj.ShadowNearPlane));
        }

        if (lights.Count == 0)
        {
            foreach (WorldLight light in settings.Lights)
            {
                if (!light.Enabled || lights.Count >= MaxVisibleLights)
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

    public static PackedLight[] SelectShadowCasters(PackedLight[] lights)
    {
        PackedLight[] dest = new PackedLight[MaxAtlasLights];
        int n = 0;
        for (int i = 0; i < lights.Length && n < dest.Length; i++)
        {
            if (lights[i].ShadowType != WorldShadowType.None && lights[i].Kind == WorldLightKind.Directional)
            {
                dest[n++] = lights[i];
            }
        }

        for (int i = 0; i < lights.Length && n < dest.Length; i++)
        {
            if (lights[i].ShadowType == WorldShadowType.None)
            {
                continue;
            }

            bool used = false;
            for (int j = 0; j < n; j++)
            {
                if (dest[j] == lights[i])
                {
                    used = true;
                    break;
                }
            }

            if (!used)
            {
                dest[n++] = lights[i];
            }
        }

        if (n == dest.Length)
        {
            return dest;
        }

        PackedLight[] trimmed = new PackedLight[n];
        Array.Copy(dest, trimmed, n);
        return trimmed;
    }

    public static int FillAdditional(
        PackedLight[] all,
        PackedLight[] shadow,
        Vector3 objectPosition,
        Span<PackedLight> dest,
        float objectRadius = 0f)
    {
        int occupied = Math.Min(shadow.Length, MaxShaderShadowSlots);
        int max = Math.Min(dest.Length, Math.Max(0, MaxPerObjectLights - occupied));
        if (max <= 0)
        {
            return 0;
        }

        int candidates = 0;
        float[] scores = new float[all.Length];
        int[] order = new int[all.Length];
        for (int i = 0; i < all.Length; i++)
        {
            bool used = false;
            for (int j = 0; j < occupied; j++)
            {
                if (shadow[j] == all[i])
                {
                    used = true;
                    break;
                }
            }

            if (used)
            {
                continue;
            }

            float intensity = all[i].Color.Length();
            float score;
            if (all[i].Kind == WorldLightKind.Directional)
            {
                score = intensity * 8f;
            }
            else
            {
                float dist = Vector3.Distance(all[i].Position, objectPosition);
                float reach = all[i].Range + MathF.Max(objectRadius, 0f);
                if (dist > reach || all[i].Range <= 0f)
                {
                    continue;
                }

                score = intensity * (1f - dist / reach);
            }

            scores[candidates] = score;
            order[candidates] = i;
            candidates++;
        }

        for (int a = 0; a < candidates; a++)
        {
            int best = a;
            for (int b = a + 1; b < candidates; b++)
            {
                if (scores[b] > scores[best])
                {
                    best = b;
                }
            }

            (scores[a], scores[best]) = (scores[best], scores[a]);
            (order[a], order[best]) = (order[best], order[a]);
        }

        int n = 0;
        for (int i = 0; i < candidates && n < max; i++)
        {
            dest[n++] = all[order[i]];
        }

        return n;
    }

    public static Texture2D CreateAdditionalBuffer(GraphicsDevice device) =>
        new(device, AdditionalTextureWidth, 1, false, SurfaceFormat.Vector4);

    public static void BindAdditional(
        Effect effect,
        Texture2D buffer,
        Vector4[] scratch,
        PackedLight[] all,
        PackedLight[] shadow,
        Vector3 objectPosition,
        float objectRadius = 0f,
        WorldShadows? atlas = null)
    {
        if (effect.Parameters["AdditionalLights"] is null && effect.Parameters["AdditionalLightCount"] is null)
        {
            return;
        }

        Span<PackedLight> extra = stackalloc PackedLight[MaxAdditionalLights];
        int count = FillAdditional(all, shadow, objectPosition, extra, objectRadius);
        Array.Clear(scratch);
        Vector4[] rows = new Vector4[4];
        for (int i = 0; i < count; i++)
        {
            PackedLight light = extra[i];
            float type = light.Kind == WorldLightKind.Directional ? 0f : light.Kind == WorldLightKind.Point ? 1f : 2f;
            float inner = MathF.Cos(MathHelper.ToRadians(MathF.Max(light.InnerConeDegrees, 0.1f)));
            float outer = MathF.Cos(MathHelper.ToRadians(MathF.Max(light.OuterConeDegrees, light.InnerConeDegrees + 0.1f)));
            int o = i * AdditionalTexelsPerLight;
            scratch[o] = new Vector4(light.Color, type);
            scratch[o + 1] = new Vector4(light.Position, light.Range);
            scratch[o + 2] = new Vector4(light.Direction, inner);
            scratch[o + 3] = new Vector4(outer, 0f, 0f, 0f);
            if (atlas is not null && atlas.TryAtlas(light, out Vector4 rect, out Matrix viewProjection, out int slot))
            {
                scratch[o + 3] = new Vector4(outer, 1f, slot, 0f);
                scratch[o + 4] = rect;
                WorldShadowAtlas.PackTransposedRows(viewProjection, rows);
                scratch[o + 5] = rows[0];
                scratch[o + 6] = rows[1];
                scratch[o + 7] = rows[2];
                scratch[o + 8] = rows[3];
            }
        }

        for (int i = count; i < MaxAdditionalLights; i++)
        {
            scratch[i * AdditionalTexelsPerLight] = new Vector4(0f, 0f, 0f, -1f);
        }

        buffer.SetData(scratch);
        effect.Parameters["AdditionalLights"]?.SetValue(buffer);
        effect.Parameters["AdditionalLightCount"]?.SetValue((float)count);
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
        PackedLight[] pixel = SelectShadowCasters(lights);
        for (int i = 0; i < pixel.Length && used < slots.Length; i++)
        {
            if (TryBind(slots[used], pixel[i], objectPosition))
            {
                used++;
            }
        }
    }

    public static void ApplyCustom(Effect effect, Matrix world, Matrix view, Matrix projection, Vector3 diffuse, Texture2D? texture, WorldEffectMap[] maps, WorldEffectParam[] parameters, WorldAssets assets, PackedLight[] lights, Vector3 eyePosition)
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
        BindLights(effect, lights, eyePosition);
        Set(effect, "Alpha", 1f);
        ApplyParams(effect, parameters);
    }

    public static void BindLights(Effect effect, PackedLight[] lights, Vector3 eyePosition)
    {
        if (effect.Parameters["LightCount"] is null && effect.Parameters["AmbientColor"] is null)
        {
            return;
        }

        Set(effect, "EyePosition", eyePosition);
        Set(effect, "CameraPosition", eyePosition);
        if (lights.Length == 0)
        {
            Set(effect, "LightCount", 1f);
            Set(effect, "AmbientColor", new Vector3(0.28f));
            BindLightSlot(effect, 0, 0f, Vector3.One, Vector3.Zero, DefaultKeyDirection, 0f, 1f, 0f);
            ClearLightSlots(effect, from: 1);
            return;
        }

        Set(effect, "AmbientColor", new Vector3(0.22f, 0.22f, 0.24f));
        PackedLight[] shadow = SelectShadowCasters(lights);
        int used = Math.Min(shadow.Length, MaxSlots);
        Set(effect, "LightCount", (float)used);
        for (int i = 0; i < used; i++)
        {
            PackedLight light = shadow[i];
            float type = light.Kind switch
            {
                WorldLightKind.Directional => 0f,
                WorldLightKind.Point => 1f,
                WorldLightKind.Spot => 2f,
                _ => -1f
            };
            float inner = MathF.Cos(MathHelper.ToRadians(MathF.Max(light.InnerConeDegrees, 0.1f)));
            float outer = MathF.Cos(MathHelper.ToRadians(MathF.Max(light.OuterConeDegrees, light.InnerConeDegrees + 0.1f)));
            BindLightSlot(effect, i, type, light.Color, light.Position, light.Direction, light.Range, inner, outer);
        }

        ClearLightSlots(effect, from: used);
    }

    private static void BindLightSlot(
        Effect effect,
        int index,
        float type,
        Vector3 color,
        Vector3 position,
        Vector3 direction,
        float range,
        float inner,
        float outer)
    {
        string n = index.ToString();
        Set(effect, "LightType" + n, type);
        Set(effect, "LightColor" + n, color);
        Set(effect, "LightPosition" + n, position);
        Set(effect, "LightDirection" + n, direction);
        Set(effect, "LightRange" + n, range);
        Set(effect, "LightInner" + n, inner);
        Set(effect, "LightOuter" + n, outer);
        Set(effect, "LightA" + n, new Vector4(color, type));
        Set(effect, "LightB" + n, new Vector4(position, range));
        Set(effect, "LightC" + n, new Vector4(direction, inner));
    }

    private static void ClearLightSlots(Effect effect, int from = 0)
    {
        for (int i = from; i < MaxSlots; i++)
        {
            BindLightSlot(effect, i, -1f, Vector3.Zero, Vector3.Zero, Vector3.Zero, 0f, 1f, 0f);
        }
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

    private static void Set(Effect effect, string name, Vector4 value) =>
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

    private static void ApplyParams(Effect effect, WorldEffectParam[] parameters)
    {
        if (parameters is null)
        {
            return;
        }

        for (int i = 0; i < parameters.Length; i++)
        {
            WorldEffectParam binding = parameters[i];
            if (string.IsNullOrWhiteSpace(binding.Name) || binding.Value is null || binding.Value.Length == 0)
            {
                continue;
            }

            EffectParameter? parameter = effect.Parameters[binding.Name];
            if (parameter is null)
            {
                continue;
            }

            try
            {
                if (parameter.ParameterType == EffectParameterType.Bool)
                {
                    parameter.SetValue(binding.Value[0] > 0.5f);
                }
                else if (binding.Value.Length == 1)
                {
                    parameter.SetValue(binding.Value[0]);
                }
                else if (binding.Value.Length == 2)
                {
                    parameter.SetValue(new Vector2(binding.Value[0], binding.Value[1]));
                }
                else if (binding.Value.Length == 3)
                {
                    parameter.SetValue(new Vector3(binding.Value[0], binding.Value[1], binding.Value[2]));
                }
                else
                {
                    parameter.SetValue(new Vector4(binding.Value[0], binding.Value[1], binding.Value[2], binding.Value[3]));
                }
            }
            catch (Exception)
            {
            }
        }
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

    private static string WorldShadowAtlasFile() =>
        """
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace __NS__.Runtime;

public static class WorldShadowAtlas
{
    public const int MinTile = 256;

    public const int PointColumns = 4;

    public const int PointRows = 2;

    public static int PointBlockWidth(int tile) => tile * PointColumns;

    public static int PointBlockHeight(int tile) => tile * PointRows;

    public static int MaxTile(bool isPoint, int atlasSize) =>
        isPoint ? Math.Max(atlasSize / PointColumns, MinTile) : Math.Max(atlasSize, MinTile);

    public static int Pack(
        ReadOnlySpan<bool> isPoint,
        int atlasSize,
        Span<Rectangle> dest,
        out int tileSize,
        ReadOnlySpan<int> requested = default)
    {
        tileSize = MinTile;
        if (atlasSize < MinTile || dest.Length == 0 || isPoint.Length == 0)
        {
            return 0;
        }

        int[] cap = new int[isPoint.Length];
        int ceiling = MinTile;
        for (int i = 0; i < isPoint.Length; i++)
        {
            int max = MaxTile(isPoint[i], atlasSize);
            int want = i < requested.Length && requested[i] > 0 ? requested[i] : max;
            cap[i] = Math.Clamp(FloorPowerOfTwo(want), MinTile, max);
            ceiling = Math.Max(ceiling, cap[i]);
        }

        int bestCount = 0;
        int bestScore = -1;
        int bestTile = MinTile;
        Rectangle[] scratch = new Rectangle[dest.Length];
        int[] tiles = new int[isPoint.Length];
        for (int limit = ceiling; limit >= MinTile; limit /= 2)
        {
            for (int i = 0; i < isPoint.Length; i++)
            {
                tiles[i] = Math.Min(cap[i], limit);
            }

            int n = TryPack(isPoint, tiles, atlasSize, scratch);
            int score = 0;
            int minTile = int.MaxValue;
            for (int i = 0; i < n; i++)
            {
                score += tiles[i];
                minTile = Math.Min(minTile, tiles[i]);
            }

            if (n > bestCount || (n == bestCount && n > 0 && score > bestScore))
            {
                bestCount = n;
                bestScore = score;
                bestTile = n == 0 ? MinTile : minTile;
                for (int i = 0; i < n; i++)
                {
                    dest[i] = scratch[i];
                }
            }
        }

        tileSize = bestCount == 0 ? MinTile : bestTile;
        return bestCount;
    }

    public static int TryPack(ReadOnlySpan<bool> isPoint, int atlasSize, int tile, Span<Rectangle> dest)
    {
        int[] tiles = new int[isPoint.Length];
        Array.Fill(tiles, tile);
        return TryPack(isPoint, tiles, atlasSize, dest);
    }

    public static int TryPack(
        ReadOnlySpan<bool> isPoint,
        ReadOnlySpan<int> tiles,
        int atlasSize,
        Span<Rectangle> dest)
    {
        int x = 0;
        int y = 0;
        int rowH = 0;
        int n = 0;
        int count = Math.Min(isPoint.Length, tiles.Length);
        for (int i = 0; i < count && n < dest.Length; i++)
        {
            int tile = Math.Max(tiles[i], 1);
            int w = isPoint[i] ? PointBlockWidth(tile) : tile;
            int h = isPoint[i] ? PointBlockHeight(tile) : tile;
            if (w > atlasSize || h > atlasSize)
            {
                break;
            }

            if (x > 0 && x + w > atlasSize)
            {
                x = 0;
                y += rowH;
                rowH = 0;
            }

            if (y + h > atlasSize)
            {
                break;
            }

            dest[n++] = new Rectangle(x, y, w, h);
            x += w;
            rowH = Math.Max(rowH, h);
        }

        return n;
    }

    private static int FloorPowerOfTwo(int value)
    {
        if (value < MinTile)
        {
            return MinTile;
        }

        int tile = MinTile;
        while (tile * 2 <= value)
        {
            tile *= 2;
        }

        return tile;
    }

    public static Vector4 ToUv(Rectangle rect, int atlasSize)
    {
        float a = Math.Max(atlasSize, 1);
        return new Vector4(rect.X / a, rect.Y / a, rect.Width / a, rect.Height / a);
    }

    public static Viewport FaceViewport(Rectangle pointBlock, int face)
    {
        int size = Math.Max(pointBlock.Width / PointColumns, 1);
        int index = Math.Clamp(face, 0, 5);
        return new Viewport(
            pointBlock.X + (index % PointColumns) * size,
            pointBlock.Y + (index / PointColumns) * size,
            size,
            size);
    }

    public static Viewport TileViewport(Rectangle tile) =>
        new(tile.X, tile.Y, Math.Max(tile.Width, 1), Math.Max(tile.Height, 1));

    public static void PackTransposedRows(Matrix viewProjection, Span<Vector4> dest)
    {
        Matrix t = Matrix.Transpose(viewProjection);
        dest[0] = new Vector4(t.M11, t.M12, t.M13, t.M14);
        dest[1] = new Vector4(t.M21, t.M22, t.M23, t.M24);
        dest[2] = new Vector4(t.M31, t.M32, t.M33, t.M34);
        dest[3] = new Vector4(t.M41, t.M42, t.M43, t.M44);
    }
}
""";

    private static string WorldShadowsFile() =>
        """
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using __NS__;

namespace __NS__.Runtime;

/// <summary>
/// One shared depth atlas sampled by stock <c>effects/diffuse</c>. Same compare as the editor
/// preview (2×2 PCF, Y-flip, slope/normal bias). Point lights store six 90° faces in a 4×2
/// block inside that atlas. Missing <see cref="DepthEffectAsset"/> leaves custom effects fully
/// lit (<c>ShadowStrength = 0</c>).
/// </summary>
public sealed class WorldShadows : IDisposable
{
    public const string DepthEffectAsset = "effects/shadow_depth";

    public const int MapSize = 4096;

    public const int CubeFaceCount = 6;

    public const int CubeAtlasColumns = 4;

    public const float PointFaceNear = 0.2f;

    public const int MaxCasters = WorldLighting.MaxAtlasLights;

    public const int MaxShaderSlots = WorldLighting.MaxShaderShadowSlots;

    private readonly GraphicsDevice _device;
    private readonly RenderTarget2D?[] _maps = new RenderTarget2D[1];
    private readonly WorldShadowCamera[] _cameras = new WorldShadowCamera[MaxCasters];
    private readonly PackedLight[] _sources = new PackedLight[MaxCasters];
    private readonly bool[] _valid = new bool[MaxCasters];
    private readonly Rectangle[] _tiles = new Rectangle[MaxCasters];
    private readonly Vector4[] _uvs = new Vector4[MaxCasters];
    private readonly bool[] _isPoint = new bool[MaxCasters];
    private readonly int[] _requested = new int[MaxCasters];
    private readonly Texture2D _white;
    private readonly Texture2D _paramBuffer;
    private readonly Vector4[] _paramScratch = new Vector4[WorldLighting.ShadowParamTextureWidth];
    private readonly RasterizerState _depthRaster;
    private readonly RasterizerState _meshDepthRaster;
    private PackedLight[] _packedLights = [];
    private bool _mapsOk;
    private int _count;
    private int _allocated;
    private int _insetMapSize = MapSize;

    public WorldShadows(GraphicsDevice device, Effect? depth)
    {
        _device = device;
        Depth = depth;
        _white = new Texture2D(device, 1, 1, false, SurfaceFormat.Single);
        _white.SetData([1f]);
        _paramBuffer = new Texture2D(device, WorldLighting.ShadowParamTextureWidth, 1, false, SurfaceFormat.Vector4);
        _depthRaster = DepthState(CullMode.None);
        _meshDepthRaster = DepthState(CullMode.CullCounterClockwiseFace);
        _mapsOk = depth is not null;
    }

    public Effect? Depth { get; }

    public bool Available => Depth is not null && _mapsOk;

    public RasterizerState DepthRaster => _depthRaster;

    public RasterizerState MeshDepthRaster => _meshDepthRaster;

    public float ClosedCasterInset => 16f / Math.Max(_insetMapSize, 1);

    public PackedLight[] PackedLights => _packedLights;

    public RasterizerState CasterRaster(WorldObjectKind kind, Matrix world, bool closedModel)
    {
        if (kind == WorldObjectKind.Sprite || closedModel || !IsThinWorldCube(world))
        {
            return _depthRaster;
        }

        return _meshDepthRaster;
    }

    public float CasterInset(WorldObjectKind kind, Matrix world, bool closedModel)
    {
        if (kind == WorldObjectKind.Sprite)
        {
            return 0f;
        }

        if (closedModel || !IsThinWorldCube(world))
        {
            return ClosedCasterInset;
        }

        return 0f;
    }

    public int LightCount => _count;

    public void Dispose()
    {
        DisposeMaps();
        _white.Dispose();
        _paramBuffer.Dispose();
        _depthRaster.Dispose();
        _meshDepthRaster.Dispose();
    }

    public int BuildCameras(
        PackedLight[] lights,
        WorldSpawn[] spawns,
        IReadOnlyList<WorldObject> objects,
        WorldAssets assets,
        Vector3 cameraPosition)
    {
        Array.Clear(_valid);
        _count = 0;
        _packedLights = [];
        if (!TrySceneBounds(spawns, objects, assets, cameraPosition, out BoundingSphere scene, out BoundingBox sceneBox, out BoundingBox casters))
        {
            EnsureMaps(0);
            return 0;
        }

        PackedLight[] slots = lights.Length == 0
            ?
            [
                new PackedLight(
                    WorldLightKind.Directional,
                    Vector3.One,
                    Vector3.Zero,
                    WorldLighting.DefaultKeyDirection,
                    0f,
                    0f,
                    0f)
            ]
            : lights;

        int used = Math.Min(slots.Length, MaxCasters);
        int candidate = 0;
        for (int i = 0; i < used; i++)
        {
            if (slots[i].ShadowType == WorldShadowType.None)
            {
                continue;
            }

            if (!TryFromPacked(slots[i], scene, sceneBox, casters, out WorldShadowCamera camera))
            {
                continue;
            }

            _cameras[candidate] = camera;
            _sources[candidate] = slots[i];
            _isPoint[candidate] = camera.IsPoint;
            _requested[candidate] = slots[i].ShadowResolution;
            _valid[candidate] = true;
            candidate++;
        }

        if (candidate == 0)
        {
            EnsureMaps(0);
            return 0;
        }

        int packed = WorldShadowAtlas.Pack(
            _isPoint.AsSpan(0, candidate),
            MapSize,
            _tiles,
            out _,
            _requested.AsSpan(0, candidate));
        for (int i = packed; i < candidate; i++)
        {
            _valid[i] = false;
        }

        _count = packed;
        _packedLights = new PackedLight[packed];
        for (int i = 0; i < packed; i++)
        {
            _uvs[i] = WorldShadowAtlas.ToUv(_tiles[i], MapSize);
            _packedLights[i] = _sources[i];
        }

        EnsureMaps(packed > 0 ? 1 : 0);
        if (!_mapsOk)
        {
            _count = 0;
            _packedLights = [];
            return 0;
        }

        return packed;
    }

    public void BeginAtlas()
    {
        _device.SetRenderTarget(_maps[0]);
        _device.Viewport = new Viewport(0, 0, MapSize, MapSize);
        _device.Clear(ClearOptions.Target | ClearOptions.DepthBuffer, Color.White, 1f, 0);
        _insetMapSize = MapSize;
    }

    public void BeginTile(int light)
    {
        _device.Viewport = WorldShadowAtlas.TileViewport(_tiles[light]);
        _insetMapSize = Math.Max(_tiles[light].Width, 1);
    }

    public void BeginFace(int light, int face)
    {
        Viewport viewport = WorldShadowAtlas.FaceViewport(_tiles[light], face);
        _device.Viewport = viewport;
        _insetMapSize = Math.Max(viewport.Width, 1);
    }

    public bool IsPoint(int light) => light >= 0 && light < _count && _cameras[light].IsPoint;

    public bool HasOrigin(int light) =>
        light >= 0 && light < _count && _cameras[light].Kind != WorldLightKind.Directional;

    public Vector3 LightOrigin(int light) => _cameras[light].Position;

    public bool TryPointFaceViewProjection(int light, int face, out Matrix viewProjection)
    {
        viewProjection = Matrix.Identity;
        if (!IsLit(light)
            || !TryPointFace(
                _cameras[light].Position,
                _cameras[light].Range,
                face,
                out Matrix view,
                out Matrix projection,
                _sources[light].ShadowNearPlane))
        {
            return false;
        }

        viewProjection = view * projection;
        return true;
    }

    public bool TryAtlas(PackedLight light, out Vector4 rect, out Matrix viewProjection) =>
        TryAtlas(light, out rect, out viewProjection, out _);

    public bool TryAtlas(PackedLight light, out Vector4 rect, out Matrix viewProjection, out int slot)
    {
        rect = new Vector4(0f, 0f, 1f, 1f);
        viewProjection = Matrix.Identity;
        slot = 0;
        for (int i = 0; i < _count; i++)
        {
            if (_valid[i] && _sources[i] == light)
            {
                rect = _uvs[i];
                viewProjection = _cameras[i].ViewProjection;
                slot = i;
                return true;
            }
        }

        return false;
    }

    public static int CubeFaceSize(int mapSize) => Math.Max(mapSize / CubeAtlasColumns, 1);

    public static void CubeFaceRect(int mapSize, int face, out int x, out int y, out int size)
    {
        int index = Math.Clamp(face, 0, CubeFaceCount - 1);
        size = CubeFaceSize(mapSize);
        x = (index % CubeAtlasColumns) * size;
        y = (index / CubeAtlasColumns) * size;
    }

    public bool IsLit(int light) => light >= 0 && light < _count && _valid[light];

    public Matrix LightViewProjection(int light) => _cameras[light].ViewProjection;

    public void EndMaps(Viewport previous, RenderTargetBinding[] previousTargets)
    {
        if (previousTargets.Length == 0)
        {
            _device.SetRenderTarget(null);
        }
        else
        {
            _device.SetRenderTargets(previousTargets);
        }

        _device.Viewport = previous;
    }

    public void BindReceivers(Effect effect)
    {
        if (effect.Parameters["ShadowMap0"] is null && effect.Parameters["LightViewProjection0"] is null)
        {
            return;
        }

        bool live = Available && _count > 0;
        int slots = live ? Math.Min(_count, MaxShaderSlots) : 0;
        effect.Parameters["ShadowBias"]?.SetValue(0.001f);
        effect.Parameters["ShadowSlopeBias"]?.SetValue(0.01f);
        effect.Parameters["ShadowNormalBias"]?.SetValue(0.04f);
        effect.Parameters["ShadowTexelSize"]?.SetValue(1f / MapSize);
        effect.Parameters["ShadowStrength"]?.SetValue(live ? 1f : 0f);
        Texture2D atlas = live && _maps[0] is RenderTarget2D map ? map : _white;
        Vector4 full = new(0f, 0f, 1f, 1f);
        for (int i = 0; i < MaxShaderSlots; i++)
        {
            string n = i.ToString();
            if (i < slots)
            {
                effect.Parameters["LightViewProjection" + n]?.SetValue(_cameras[i].ViewProjection);
                effect.Parameters["ShadowRect" + n]?.SetValue(_uvs[i]);
                effect.Parameters["ShadowMap" + n]?.SetValue(atlas);
            }
            else
            {
                effect.Parameters["LightViewProjection" + n]?.SetValue(Matrix.Identity);
                effect.Parameters["ShadowRect" + n]?.SetValue(full);
                effect.Parameters["ShadowMap" + n]?.SetValue(_white);
            }
        }

        BindShadowParams(effect, live);
    }

    private void BindShadowParams(Effect effect, bool live)
    {
        if (effect.Parameters["ShadowLightParams"] is null)
        {
            return;
        }

        Array.Clear(_paramScratch);
        int n = live ? Math.Min(_count, MaxCasters) : 0;
        for (int i = 0; i < n; i++)
        {
            PackedLight light = _sources[i];
            int o = i * WorldLighting.ShadowParamTexelsPerLight;
            _paramScratch[o] = new Vector4(
                light.ShadowBias,
                light.ShadowNormalBias,
                light.ShadowStrength,
                light.ShadowType == WorldShadowType.Soft && light.Kind != WorldLightKind.Point ? 1f : 0f);
            _paramScratch[o + 1] = new Vector4(light.ShadowColor, light.ShadowNearPlane);
        }

        _paramBuffer.SetData(_paramScratch);
        effect.Parameters["ShadowLightParams"].SetValue(_paramBuffer);
    }

    private static RasterizerState DepthState(CullMode cull) =>
        new()
        {
            CullMode = cull,
            DepthBias = 0,
            SlopeScaleDepthBias = 0f
        };

    private void EnsureMaps(int count)
    {
        int needed = count > 0 ? 1 : 0;
        if (Depth is null)
        {
            DisposeMaps();
            _mapsOk = false;
            return;
        }

        if (_mapsOk && _allocated == needed)
        {
            return;
        }

        try
        {
            ResizeAllocation(needed);
            _mapsOk = true;
        }
        catch (Exception)
        {
            DisposeMaps();
            _mapsOk = false;
        }
    }

    private void ResizeAllocation(int needed)
    {
        for (int i = needed; i < _allocated; i++)
        {
            _maps[i]?.Dispose();
            _maps[i] = null;
        }

        for (int i = _allocated; i < needed; i++)
        {
            _maps[i] = new RenderTarget2D(
                _device,
                MapSize,
                MapSize,
                false,
                SurfaceFormat.Single,
                DepthFormat.Depth24,
                0,
                RenderTargetUsage.PreserveContents);
        }

        _allocated = needed;
    }

    private void DisposeMaps()
    {
        for (int i = 0; i < _maps.Length; i++)
        {
            _maps[i]?.Dispose();
            _maps[i] = null;
        }

        _allocated = 0;
    }

    private static bool TrySceneBounds(
        WorldSpawn[] spawns,
        IReadOnlyList<WorldObject> objects,
        WorldAssets assets,
        Vector3 cameraPosition,
        out BoundingSphere bounds,
        out BoundingBox box,
        out BoundingBox casters)
    {
        Vector3 min = new(float.PositiveInfinity);
        Vector3 max = new(float.NegativeInfinity);
        Vector3 casterMin = new(float.PositiveInfinity);
        Vector3 casterMax = new(float.NegativeInfinity);
        bool any = false;
        bool anyCaster = false;
        for (int i = 0; i < spawns.Length; i++)
        {
            WorldObject obj = spawns[i].Source;
            if (!obj.Visible || obj.Kind is WorldObjectKind.Camera or WorldObjectKind.Light)
            {
                continue;
            }

            Vector3 objectMin = new(float.PositiveInfinity);
            Vector3 objectMax = new(float.NegativeInfinity);
            if (obj.Kind == WorldObjectKind.Sprite)
            {
                Texture2D? texture = string.IsNullOrWhiteSpace(obj.Asset) ? null : assets.Texture(obj.Asset);
                Point? pixels = texture is null ? null : new Point(texture.Width, texture.Height);
                Vector3 visual = WorldMath.SpriteVisualScale(obj, pixels);
                Matrix world = WorldMath.SpriteWorld(obj, objects, visual, cameraPosition);
                ExpandQuad(world, ref min, ref max);
                ExpandQuad(world, ref objectMin, ref objectMax);
                any = true;
            }
            else
            {
                Model? model = string.IsNullOrWhiteSpace(obj.Asset) ? null : assets.Model(obj.Asset);
                if (model is not null)
                {
                    Matrix[] bones = new Matrix[model.Bones.Count];
                    model.CopyAbsoluteBoneTransformsTo(bones);
                    foreach (ModelMesh mesh in model.Meshes)
                    {
                        BoundingSphere sphere = mesh.BoundingSphere.Transform(bones[mesh.ParentBone.Index] * spawns[i].World);
                        ExpandSphere(sphere, ref min, ref max);
                        ExpandSphere(sphere, ref objectMin, ref objectMax);
                        any = true;
                    }
                }
                else
                {
                    ExpandBox(spawns[i].World, ref min, ref max);
                    ExpandBox(spawns[i].World, ref objectMin, ref objectMax);
                    any = true;
                }
            }

            if (objectMax.X >= objectMin.X)
            {
                BoundingBox objectBox = new(objectMin, objectMax);
                Vector3 size = objectBox.Max - objectBox.Min;
                float thin = MathF.Min(size.X, MathF.Min(size.Y, size.Z));
                float wide = MathF.Max(size.X, MathF.Max(size.Y, size.Z));
                if (!(wide > 1e-5f && thin < wide * 0.25f))
                {
                    casterMin = Vector3.Min(casterMin, objectMin);
                    casterMax = Vector3.Max(casterMax, objectMax);
                    anyCaster = true;
                }
            }
        }

        if (!any)
        {
            bounds = default;
            box = default;
            casters = default;
            return false;
        }

        box = new BoundingBox(min, max);
        casters = anyCaster ? new BoundingBox(casterMin, casterMax) : default;
        bounds = BoundingSphere.CreateFromBoundingBox(box);
        bounds.Radius = MathF.Max(bounds.Radius, 1f);
        return true;
    }

    private static bool IsThinWorldCube(Matrix world)
    {
        Vector3 min = new(float.PositiveInfinity);
        Vector3 max = new(float.NegativeInfinity);
        ExpandBox(world, ref min, ref max);
        Vector3 size = max - min;
        float thin = MathF.Min(size.X, MathF.Min(size.Y, size.Z));
        float wide = MathF.Max(size.X, MathF.Max(size.Y, size.Z));
        return wide > 1e-5f && thin < wide * 0.25f;
    }

    private static void ExpandBox(Matrix world, ref Vector3 min, ref Vector3 max)
    {
        Expand(Vector3.Transform(new Vector3(-0.5f, 0f, -0.5f), world), ref min, ref max);
        Expand(Vector3.Transform(new Vector3(0.5f, 0f, -0.5f), world), ref min, ref max);
        Expand(Vector3.Transform(new Vector3(-0.5f, 1f, -0.5f), world), ref min, ref max);
        Expand(Vector3.Transform(new Vector3(0.5f, 1f, -0.5f), world), ref min, ref max);
        Expand(Vector3.Transform(new Vector3(-0.5f, 0f, 0.5f), world), ref min, ref max);
        Expand(Vector3.Transform(new Vector3(0.5f, 0f, 0.5f), world), ref min, ref max);
        Expand(Vector3.Transform(new Vector3(-0.5f, 1f, 0.5f), world), ref min, ref max);
        Expand(Vector3.Transform(new Vector3(0.5f, 1f, 0.5f), world), ref min, ref max);
    }

    private static void ExpandQuad(Matrix world, ref Vector3 min, ref Vector3 max)
    {
        Expand(Vector3.Transform(new Vector3(-0.5f, 0f, 0f), world), ref min, ref max);
        Expand(Vector3.Transform(new Vector3(0.5f, 0f, 0f), world), ref min, ref max);
        Expand(Vector3.Transform(new Vector3(0.5f, 1f, 0f), world), ref min, ref max);
        Expand(Vector3.Transform(new Vector3(-0.5f, 1f, 0f), world), ref min, ref max);
    }

    private static void ExpandSphere(BoundingSphere sphere, ref Vector3 min, ref Vector3 max)
    {
        Vector3 extent = new(sphere.Radius);
        Expand(sphere.Center - extent, ref min, ref max);
        Expand(sphere.Center + extent, ref min, ref max);
    }

    private static void Expand(Vector3 point, ref Vector3 min, ref Vector3 max)
    {
        min = Vector3.Min(min, point);
        max = Vector3.Max(max, point);
    }

    private static bool TryFromPacked(PackedLight light, BoundingSphere scene, BoundingBox sceneBox, BoundingBox casters, out WorldShadowCamera camera)
    {
        camera = default;
        _ = casters;
        Matrix view;
        Matrix projection;
        switch (light.Kind)
        {
            case WorldLightKind.Directional:
                if (!TryDirectional(light.Direction, scene, out view, out projection, light.ShadowNearPlane))
                {
                    return false;
                }

                break;
            case WorldLightKind.Point:
                if (!float.IsFinite(light.Range) || light.Range <= 0f
                    || !TryPointFace(light.Position, light.Range, 3, out view, out projection, light.ShadowNearPlane))
                {
                    return false;
                }

                break;
            case WorldLightKind.Spot:
                if (!float.IsFinite(light.Range) || light.Range <= 0f
                    || !TrySpot(light.Position, light.Direction, light.Range, light.OuterConeDegrees, scene, sceneBox, out view, out projection, light.ShadowNearPlane))
                {
                    return false;
                }

                break;
            default:
                return false;
        }

        camera = new WorldShadowCamera(view, projection, light.Kind, light.Position, light.Range);
        return true;
    }

    private static bool TryDirectional(
        Vector3 travel,
        BoundingSphere scene,
        out Matrix view,
        out Matrix projection,
        float nearPlane = 0.5f)
    {
        view = Matrix.Identity;
        projection = Matrix.Identity;
        if (!IsFinite(travel) || travel.LengthSquared() < 1e-8f)
        {
            return false;
        }

        travel.Normalize();
        Vector3 center = scene.Center;
        float radius = MathF.Max(scene.Radius, 1f);
        Vector3 eye = center - (travel * (radius + 2f));
        Vector3 up = MathF.Abs(Vector3.Dot(travel, Vector3.Up)) > 0.94f ? Vector3.Backward : Vector3.Up;
        view = Matrix.CreateLookAt(eye, center, up);
        float size = radius * 2.4f;
        projection = Matrix.CreateOrthographic(size, size, MathF.Max(nearPlane, 0.05f), (radius * 4f) + 4f);
        return true;
    }

    private static bool TryPointFace(
        Vector3 position,
        float range,
        int face,
        out Matrix view,
        out Matrix projection,
        float nearPlane = PointFaceNear)
    {
        view = Matrix.Identity;
        projection = Matrix.Identity;
        if (!IsFinite(position) || !float.IsFinite(range) || range <= 0f)
        {
            return false;
        }

        PointFaceLook(face, out Vector3 look, out Vector3 up);
        view = Matrix.CreateLookAt(position, position + look, up);
        float near = MathF.Max(nearPlane, 0.05f);
        float far = MathF.Max(range, near + 1f);
        projection = Matrix.CreatePerspectiveFieldOfView(
            MathHelper.ToRadians(94f),
            1f,
            near,
            far);
        return true;
    }

    private static void PointFaceLook(int face, out Vector3 look, out Vector3 up)
    {
        look = Math.Clamp(face, 0, CubeFaceCount - 1) switch
        {
            1 => Vector3.Left,
            2 => Vector3.Up,
            3 => Vector3.Down,
            4 => Vector3.Backward,
            5 => Vector3.Forward,
            _ => Vector3.Right
        };
        up = MathF.Abs(Vector3.Dot(look, Vector3.Up)) > 0.94f ? Vector3.Backward : Vector3.Up;
    }

    private static bool TrySpot(
        Vector3 position,
        Vector3 travel,
        float range,
        float outerConeDegrees,
        BoundingSphere scene,
        BoundingBox sceneBox,
        out Matrix view,
        out Matrix projection,
        float nearPlane = PointFaceNear)
    {
        view = Matrix.Identity;
        projection = Matrix.Identity;
        if (!IsFinite(position) || !IsFinite(travel) || travel.LengthSquared() < 1e-8f)
        {
            return false;
        }

        travel.Normalize();
        Vector3 up = MathF.Abs(Vector3.Dot(travel, Vector3.Up)) > 0.94f ? Vector3.Backward : Vector3.Up;
        view = Matrix.CreateLookAt(position, position + travel, up);
        float fov = MathHelper.ToRadians(Math.Clamp(outerConeDegrees * 2f, 1f, 170f));
        PerspectiveClipPlanes(position, travel, range, scene, view, sceneBox, out float near, out float far, nearPlane);
        projection = Matrix.CreatePerspectiveFieldOfView(fov, 1f, near, far);
        return true;
    }

    private static void PerspectiveClipPlanes(
        Vector3 lightPosition,
        Vector3 look,
        float range,
        BoundingSphere scene,
        Matrix view,
        BoundingBox sceneBox,
        out float near,
        out float far,
        float minNear = PointFaceNear)
    {
        float floor = MathF.Max(minNear, 0.05f);
        if (HasVolume(sceneBox))
        {
            ClipFromViewBox(view, sceneBox, range, lightPosition, out near, out far, floor);
            return;
        }

        if (look.LengthSquared() < 1e-8f)
        {
            look = Vector3.Forward;
        }
        else
        {
            look.Normalize();
        }

        float radius = MathF.Max(scene.Radius, 0.5f);
        float along = Vector3.Dot(scene.Center - lightPosition, look);
        const float slack = 0.5f;
        near = floor;
        if (float.IsFinite(along))
        {
            near = MathF.Max(near, along - radius - slack);
        }

        far = MathF.Max(range, near + 1f);
        float sceneFar = along + radius + slack;
        if (float.IsFinite(sceneFar) && sceneFar > near + 1f)
        {
            far = MathF.Min(far, sceneFar);
        }

        if (!float.IsFinite(far) || far <= near)
        {
            far = near + 1f;
        }
    }

    private static void ClipFromViewBox(
        Matrix view,
        BoundingBox box,
        float range,
        Vector3 lightPosition,
        out float near,
        out float far,
        float minNear = PointFaceNear)
    {
        near = MathF.Max(minNear, 0.05f);
        far = MathF.Max(range, near + 1f);
        float closest = DistanceToAabb(lightPosition, box);
        if (closest > 0f)
        {
            near = MathF.Max(near, closest * 0.85f);
        }

        Vector3[] corners = box.GetCorners();
        float maxDist = 0f;
        for (int i = 0; i < corners.Length; i++)
        {
            Vector3 viewPos = Vector3.Transform(corners[i], view);
            if (viewPos.Z >= 0f || !float.IsFinite(viewPos.Z))
            {
                continue;
            }

            maxDist = MathF.Max(maxDist, -viewPos.Z);
        }

        far = MathF.Max(range, near + 1f);
        if (maxDist > near + 1f)
        {
            far = MathF.Min(far, maxDist + 0.5f);
        }

        if (!float.IsFinite(far) || far <= near)
        {
            far = near + 1f;
        }
    }

    private static float DistanceToAabb(Vector3 point, BoundingBox box)
    {
        Vector3 clamped = Vector3.Clamp(point, box.Min, box.Max);
        return Vector3.Distance(point, clamped);
    }

    private static bool HasVolume(BoundingBox box) =>
        box.Max.X > box.Min.X || box.Max.Y > box.Min.Y || box.Max.Z > box.Min.Z;

    private static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
}

public readonly struct WorldShadowCamera
{
    public WorldShadowCamera(Matrix view, Matrix projection, WorldLightKind kind, Vector3 position, float range)
    {
        View = view;
        Projection = projection;
        Kind = kind;
        Position = position;
        Range = range;
    }

    public Matrix View { get; }

    public Matrix Projection { get; }

    public WorldLightKind Kind { get; }

    public Vector3 Position { get; }

    public float Range { get; }

    public bool IsPoint => Kind == WorldLightKind.Point;

    public Matrix ViewProjection => View * Projection;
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
    private static readonly Color MeshTint = Color.White;
    private static readonly Color SpriteTint = new(72, 168, 196);

    private readonly GraphicsDevice _device;
    private readonly PrimitiveMeshes _primitives;
    private readonly BasicEffect _lit;
    private readonly WorldAssets _assets;
    private readonly WorldShadows _shadows;
    private readonly Texture2D _additionalBuffer;
    private readonly Vector4[] _additionalScratch = new Vector4[WorldLighting.AdditionalTextureWidth];
    private PackedLight[] _shadowLights = [];

    public WorldRenderer(GraphicsDevice device, WorldAssets assets)
    {
        _device = device;
        _assets = assets;
        _primitives = new PrimitiveMeshes(device);
        _shadows = new WorldShadows(device, assets.Effect(WorldShadows.DepthEffectAsset));
        _additionalBuffer = WorldLighting.CreateAdditionalBuffer(device);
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
        Vector3 cameraPosition,
        Color? clearColor = null)
    {
        _shadowLights = WorldLighting.SelectShadowCasters(lights);
        DrawShadowMaps(spawns, lights, world.Objects, cameraPosition);
        // DesktopGL discards the backbuffer when the shadow RT is unbound.
        _device.Clear(clearColor ?? Color.CornflowerBlue);

        _lit.View = view;
        _lit.Projection = projection;

        _device.DepthStencilState = DepthStencilState.Default;
        _device.BlendState = BlendState.Opaque;
        _device.RasterizerState = RasterizerState.CullClockwise;
        _device.SamplerStates[0] = SamplerState.LinearClamp;
        _device.SamplerStates[1] = SamplerState.PointClamp;
        _device.SamplerStates[2] = SamplerState.PointClamp;
        _device.SamplerStates[3] = SamplerState.PointClamp;

        for (int i = 0; i < spawns.Length; i++)
        {
            WorldObject obj = spawns[i].Source;
            if (!obj.Visible || obj.Kind != WorldObjectKind.Mesh)
            {
                continue;
            }

            DrawMesh(obj, spawns[i], lights, view, projection, cameraPosition);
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
            DrawSprite(sprites[i].Spawn, world.Objects, view, projection, cameraPosition, lights);
        }
    }

    public void Dispose()
    {
        _primitives.Dispose();
        _lit.Dispose();
        _additionalBuffer.Dispose();
        _shadows.Dispose();
    }

    private void DrawShadowMaps(
        WorldSpawn[] spawns,
        PackedLight[] lights,
        IReadOnlyList<WorldObject> objects,
        Vector3 cameraPosition)
    {
        if (!_shadows.Available || _shadows.Depth is null)
        {
            return;
        }

        int count = _shadows.BuildCameras(_shadowLights, spawns, objects, _assets, cameraPosition);
        if (count > 0)
        {
            _shadowLights = _shadows.PackedLights;
        }

        if (count == 0)
        {
            return;
        }

        Effect depth = _shadows.Depth;
        EffectTechnique? technique = depth.Techniques["ShadowDepth"] ?? (depth.Techniques.Count > 0 ? depth.Techniques[0] : null);
        if (technique is null)
        {
            return;
        }

        depth.CurrentTechnique = technique;
        Viewport previous = _device.Viewport;
        RenderTargetBinding[] previousTargets = _device.GetRenderTargets();
        _device.DepthStencilState = DepthStencilState.Default;
        _device.BlendState = BlendState.Opaque;
        _shadows.BeginAtlas();
        for (int light = 0; light < count; light++)
        {
            if (!_shadows.IsLit(light))
            {
                continue;
            }

            Vector3 origin = _shadows.LightOrigin(light);
            float type = _shadows.IsPoint(light) ? 1f : _shadows.HasOrigin(light) ? 2f : 0f;
            depth.Parameters["LightPosition"]?.SetValue(origin);
            depth.Parameters["LightType"]?.SetValue(type);
            depth.Parameters["LightPosition0"]?.SetValue(origin);
            depth.Parameters["LightType0"]?.SetValue(type);
            if (_shadows.IsPoint(light))
            {
                for (int face = 0; face < WorldShadows.CubeFaceCount; face++)
                {
                    if (!_shadows.TryPointFaceViewProjection(light, face, out Matrix faceVp))
                    {
                        continue;
                    }

                    _shadows.BeginFace(light, face);
                    for (int i = 0; i < spawns.Length; i++)
                    {
                        DrawCaster(spawns[i], objects, cameraPosition, depth, faceVp);
                    }
                }

                continue;
            }

            _shadows.BeginTile(light);
            Matrix lightViewProjection = _shadows.LightViewProjection(light);
            for (int i = 0; i < spawns.Length; i++)
            {
                DrawCaster(spawns[i], objects, cameraPosition, depth, lightViewProjection);
            }
        }

        _shadows.EndMaps(previous, previousTargets);
    }

    private void DrawCaster(
        WorldSpawn spawn,
        IReadOnlyList<WorldObject> objects,
        Vector3 cameraPosition,
        Effect depth,
        Matrix lightViewProjection)
    {
        WorldObject obj = spawn.Source;
        if (!obj.Visible || obj.Kind is WorldObjectKind.Camera or WorldObjectKind.Light)
        {
            return;
        }

        if (obj.Kind == WorldObjectKind.Sprite)
        {
            _device.RasterizerState = _shadows.DepthRaster;
            Texture2D? texture = string.IsNullOrWhiteSpace(obj.Asset) ? null : _assets.Texture(obj.Asset);
            Point? pixels = texture is null ? null : new Point(texture.Width, texture.Height);
            Vector3 visual = WorldMath.SpriteVisualScale(obj, pixels);
            Matrix world = WorldMath.SpriteWorld(obj, objects, visual, cameraPosition);
            DrawDepth(depth, world, lightViewProjection, _primitives.QuadVertices, _primitives.QuadIndices, _primitives.QuadPrimitives, inset: 0f);
            return;
        }

        Model? model = string.IsNullOrWhiteSpace(obj.Asset) ? null : _assets.Model(obj.Asset);
        _device.RasterizerState = _shadows.CasterRaster(obj.Kind, spawn.World, model is not null);
        float inset = _shadows.CasterInset(obj.Kind, spawn.World, model is not null);
        if (model is not null)
        {
            Matrix[] bones = new Matrix[model.Bones.Count];
            model.CopyAbsoluteBoneTransformsTo(bones);
            foreach (ModelMesh mesh in model.Meshes)
            {
                Matrix meshWorld = bones[mesh.ParentBone.Index] * spawn.World;
                foreach (ModelMeshPart part in mesh.MeshParts)
                {
                    _device.SetVertexBuffer(part.VertexBuffer);
                    _device.Indices = part.IndexBuffer;
                    depth.Parameters["World"]?.SetValue(meshWorld);
                    depth.Parameters["WorldInverseTranspose"]?.SetValue(WorldInverseTranspose(meshWorld));
                    depth.Parameters["LightWorldViewProjection"]?.SetValue(meshWorld * lightViewProjection);
                    depth.Parameters["CasterInset"]?.SetValue(inset);
                    DrawPart(depth, part);
                }
            }

            return;
        }

        bool sphere = obj.Shape == WorldMeshShape.Sphere;
        VertexBuffer vertices = sphere ? _primitives.SphereVertices : _primitives.CubeVertices;
        IndexBuffer indices = sphere ? _primitives.SphereIndices : _primitives.CubeIndices;
        int primitives = sphere ? _primitives.SpherePrimitives : _primitives.CubePrimitives;
        DrawDepth(depth, spawn.World, lightViewProjection, vertices, indices, primitives, inset);
    }

    private void DrawDepth(Effect depth, Matrix world, Matrix lightViewProjection, VertexBuffer vertices, IndexBuffer indices, int primitiveCount, float inset)
    {
        depth.Parameters["World"]?.SetValue(world);
        depth.Parameters["WorldInverseTranspose"]?.SetValue(WorldInverseTranspose(world));
        depth.Parameters["LightWorldViewProjection"]?.SetValue(world * lightViewProjection);
        depth.Parameters["CasterInset"]?.SetValue(inset);
        DrawIndexedEffect(depth, vertices, indices, primitiveCount);
    }

    private static Matrix WorldInverseTranspose(Matrix world) => Matrix.Transpose(Matrix.Invert(world));

    private void DrawMesh(WorldObject obj, WorldSpawn spawn, PackedLight[] lights, Matrix view, Matrix projection, Vector3 cameraPosition)
    {
        Model? model = string.IsNullOrWhiteSpace(obj.Asset) ? null : _assets.Model(obj.Asset);
        Effect? custom = string.IsNullOrWhiteSpace(obj.Effect) ? null : _assets.Effect(obj.Effect);
        Matrix world = spawn.World;

        if (model is not null)
        {
            DrawModel(model, obj, world, lights, view, projection, custom, cameraPosition);
            return;
        }

        bool sphere = obj.Shape == WorldMeshShape.Sphere;
        VertexBuffer vertices = sphere ? _primitives.SphereVertices : _primitives.CubeVertices;
        IndexBuffer indices = sphere ? _primitives.SphereIndices : _primitives.CubeIndices;
        int primitives = sphere ? _primitives.SpherePrimitives : _primitives.CubePrimitives;
        DrawIndexed(obj, world, lights, view, projection, custom, vertices, indices, primitives, MeshTint.ToVector3(), texture: null, cameraPosition);
    }

    private void DrawModel(
        Model model,
        WorldObject obj,
        Matrix world,
        PackedLight[] lights,
        Matrix view,
        Matrix projection,
        Effect? custom,
        Vector3 cameraPosition)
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
                if (custom is not null && TryCustom(custom, obj, meshWorld, view, projection, Vector3.One, texture, lights, cameraPosition))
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
        Vector3 cameraPosition,
        PackedLight[] lights)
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
            lights,
            view,
            projection,
            custom,
            _primitives.QuadVertices,
            _primitives.QuadIndices,
            _primitives.QuadPrimitives,
            diffuse,
            texture,
            cameraPosition,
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
        Vector3 cameraPosition,
        bool lit = true)
    {
        if (custom is not null && TryCustom(custom, obj, world, view, projection, diffuse, texture, lights, cameraPosition))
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
        Texture2D? texture,
        PackedLight[] lights,
        Vector3 cameraPosition)
    {
        try
        {
            WorldLighting.ApplyCustom(effect, world, view, projection, diffuse, texture, obj.Maps, obj.Params, _assets, _shadowLights.Length > 0 ? _shadowLights : lights, cameraPosition);
            WorldLighting.BindAdditional(
                effect,
                _additionalBuffer,
                _additionalScratch,
                lights,
                _shadowLights,
                world.Translation,
                0.5f * new Vector3(world.Right.Length(), world.Up.Length(), world.Backward.Length()).Length(),
                _shadows);
            _shadows.BindReceivers(effect);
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
