using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using SmashingEditor.World;

namespace SmashingEditor.World.Runtime;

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
            if (!obj.Visible)
            {
                continue;
            }

            obj.EnsureComponents();
            for (int c = 0; c < obj.Components.Count && lights.Count < MaxVisibleLights; c++)
            {
                if (obj.Components[c] is not LightComponent light)
                {
                    continue;
                }

                if (!light.Enabled)
                {
                    continue;
                }

                lights.Add(new PackedLight(
                    light.Kind,
                    WorldMath.ToXna(light.Color) * MathF.Max(light.Intensity, 0f),
                    spawns[i].Origin,
                    WorldMath.LightTravel(spawns[i].World),
                    light.Range,
                    light.InnerConeDegrees,
                    light.OuterConeDegrees,
                    light.ShadowType,
                    WorldMath.ToXna(light.ShadowColor),
                    light.ShadowStrength,
                    light.ShadowResolution,
                    light.ShadowBias,
                    light.ShadowNormalBias,
                    light.ShadowNearPlane));
            }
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

            if (!Contains(dest, n, lights[i]))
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
            if (Contains(shadow, occupied, all[i]))
            {
                continue;
            }

            float score = AdditionalScore(all[i], objectPosition, objectRadius);
            if (score < 0f)
            {
                continue;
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
            float type = TypeOf(light.Kind);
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
        Set(effect, "AdditionalLights", buffer);
        Set(effect, "AdditionalLightCount", (float)count);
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
            float type = TypeOf(light.Kind);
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

    private static float TypeOf(WorldLightKind kind) =>
        kind switch
        {
            WorldLightKind.Directional => 0f,
            WorldLightKind.Point => 1f,
            WorldLightKind.Spot => 2f,
            _ => -1f
        };

    private static bool Contains(ReadOnlySpan<PackedLight> list, int count, PackedLight light)
    {
        for (int i = 0; i < count; i++)
        {
            if (list[i] == light)
            {
                return true;
            }
        }

        return false;
    }

    public static float ObjectRadius(Matrix world)
    {
        float x = world.Right.Length();
        float y = world.Up.Length();
        float z = world.Backward.Length();
        if (!float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(z))
        {
            return 0f;
        }

        return 0.5f * MathF.Sqrt((x * x) + (y * y) + (z * z));
    }

    private static float AdditionalScore(PackedLight light, Vector3 objectPosition, float objectRadius)
    {
        float intensity = light.Color.Length();
        if (light.Kind == WorldLightKind.Directional)
        {
            return intensity * 8f;
        }

        float dist = Vector3.Distance(light.Position, objectPosition);
        float reach = light.Range + MathF.Max(objectRadius, 0f);
        if (dist > reach || light.Range <= 0f)
        {
            return -1f;
        }

        return intensity * (1f - dist / reach);
    }
}
