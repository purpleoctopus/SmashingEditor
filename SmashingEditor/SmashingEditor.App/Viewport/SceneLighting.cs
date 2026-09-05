using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using SmashingEditor.Core.Scenes;

namespace SmashingEditor.App;

/// <summary>
/// Packs authored light objects into preview slots. Lighting follows URP Forward: up to
/// <see cref="MaxVisibleLights"/> in the scene, <see cref="MaxPerObjectLights"/> per mesh.
/// One shared depth atlas holds as many casters as fit (see <see cref="MaxAtlasLights"/>).
/// The shader samples three primary slots plus additional lights from a buffer (with atlas
/// tiles when packed). <see cref="BasicEffect"/> fallback is still three directional slots.
/// </summary>
internal static class SceneLighting
{
    public const int MaxShaderShadowSlots = 3;

    public const int MaxShadowMaps = MaxShaderShadowSlots;

    public const int MaxSlots = MaxShaderShadowSlots;

    /// <summary>Casters packed into the shared atlas (Unity additional-shadow budget).</summary>
    public const int MaxAtlasLights = 8;

    /// <summary>URP desktop per-camera visible light limit.</summary>
    public const int MaxVisibleLights = 256;

    /// <summary>URP Forward: 1 main + 8 additional per object.</summary>
    public const int MaxPerObjectLights = 9;

    public const int MaxAdditionalLights = 8;

    public const int AdditionalTexelsPerLight = 9;

    public const int AdditionalTextureWidth = MaxAdditionalLights * AdditionalTexelsPerLight;

    public const int ShadowParamTexelsPerLight = 2;

    public const int ShadowParamTextureWidth = MaxAtlasLights * ShadowParamTexelsPerLight;

    /// <summary>
    /// <see cref="BasicEffect.EnableDefaultLighting"/> key light (light 0). Used for lighting and
    /// shadow maps when the world has no visible authored lights.
    /// </summary>
    public static Vector3 DefaultKeyLightDirection { get; } =
        Vector3.Normalize(new Vector3(-0.5265408f, -0.5735765f, -0.6275069f));

    public static bool HasAuthoredLights(IReadOnlyList<SceneObject> objects)
    {
        for (int i = 0; i < objects.Count; i++)
        {
            SceneObject obj = objects[i];
            if (SceneComponents.ContributesLight(obj))
            {
                return true;
            }
        }

        return false;
    }

    public static int CollectVisibleLights(IReadOnlyList<SceneObject> objects, Span<SceneObject> dest)
    {
        int used = 0;
        int limit = Math.Min(dest.Length, MaxVisibleLights);
        for (int i = 0; i < objects.Count && used < limit; i++)
        {
            SceneObject obj = objects[i];
            if (!IsPreviewCandidate(obj, objects))
            {
                continue;
            }

            dest[used] = obj;
            used++;
        }

        return used;
    }

    /// <summary>
    /// Shadow maps: directionals first (main light), then remaining lights in scene order.
    /// </summary>
    public static int SelectShadowCasters(ReadOnlySpan<SceneObject> visible, Span<SceneObject> dest)
    {
        int n = 0;
        int limit = Math.Min(dest.Length, MaxAtlasLights);
        for (int i = 0; i < visible.Length && n < limit; i++)
        {
            if (visible[i].Light?.Kind == SceneLightKind.Directional
                && (visible[i].Light?.CastsShadows ?? true))
            {
                dest[n++] = visible[i];
            }
        }

        for (int i = 0; i < visible.Length && n < limit; i++)
        {
            if (visible[i].Light is { CastsShadows: false })
            {
                continue;
            }

            if (!Contains(dest, n, visible[i]))
            {
                dest[n++] = visible[i];
            }
        }

        return n;
    }

    public static int CollectPreviewLights(IReadOnlyList<SceneObject> objects, Span<SceneObject> dest)
    {
        SceneObject[] visible = new SceneObject[MaxVisibleLights];
        int count = CollectVisibleLights(objects, visible);
        return SelectShadowCasters(visible.AsSpan(0, count), dest);
    }

    public static int FillAdditionalLights(
        ReadOnlySpan<SceneObject> visible,
        ReadOnlySpan<SceneObject> shadowCasters,
        IReadOnlyList<SceneObject> objects,
        Vector3 objectPosition,
        Span<SceneObject> dest,
        float objectRadius = 0f)
    {
        int occupied = Math.Min(shadowCasters.Length, MaxShaderShadowSlots);
        int max = Math.Min(dest.Length, Math.Max(0, MaxPerObjectLights - occupied));
        if (max <= 0)
        {
            return 0;
        }

        int n = 0;
        float[] scores = new float[visible.Length];
        int[] order = new int[visible.Length];
        int candidates = 0;
        for (int i = 0; i < visible.Length; i++)
        {
            if (Contains(shadowCasters, occupied, visible[i]))
            {
                continue;
            }

            float score = AdditionalScore(visible[i], objects, objectPosition, objectRadius);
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

        for (int i = 0; i < candidates && n < max; i++)
        {
            dest[n++] = visible[order[i]];
        }

        return n;
    }

    public static Texture2D CreateAdditionalBuffer(GraphicsDevice device) =>
        new(device, AdditionalTextureWidth, 1, false, SurfaceFormat.Vector4);

    public static Texture2D CreateShadowParamBuffer(GraphicsDevice device) =>
        new(device, ShadowParamTextureWidth, 1, false, SurfaceFormat.Vector4);

    public static void BindShadowParams(
        Effect effect,
        Texture2D buffer,
        Vector4[] scratch,
        ReadOnlySpan<ShadowCamera> cameras,
        int count,
        float globalStrength)
    {
        if (effect.Parameters["ShadowLightParams"] is null)
        {
            return;
        }

        Array.Clear(scratch);
        float scale = Math.Clamp(globalStrength, 0f, 1f);
        int n = Math.Min(count, MaxAtlasLights);
        for (int i = 0; i < n; i++)
        {
            ShadowSample sample = cameras[i].Sample;
            int o = i * ShadowParamTexelsPerLight;
            scratch[o] = new Vector4(
                sample.Bias,
                sample.NormalBias,
                sample.Strength * scale,
                sample.Soft && !cameras[i].IsPoint ? 1f : 0f);
            scratch[o + 1] = new Vector4(sample.Tint, sample.Near);
        }

        buffer.SetData(scratch);
        effect.Parameters["ShadowLightParams"]?.SetValue(buffer);
    }

    public static void BindAdditionalLights(
        Effect effect,
        Texture2D buffer,
        Vector4[] scratch,
        ReadOnlySpan<SceneObject> additional,
        IReadOnlyList<SceneObject> objects,
        ReadOnlySpan<SceneObject> packed,
        ReadOnlySpan<Vector4> packedRects,
        ReadOnlySpan<ShadowCamera> packedCameras)
    {
        if (effect.Parameters["AdditionalLights"] is null && effect.Parameters["AdditionalLightCount"] is null)
        {
            return;
        }

        Array.Clear(scratch);
        int count = Math.Min(additional.Length, MaxAdditionalLights);
        Vector4[] rows = new Vector4[4];
        for (int i = 0; i < count; i++)
        {
            if (!TryPackLight(additional[i], objects, out float type, out Vector3 color, out Vector3 position, out Vector3 direction, out float range, out float inner, out float outer))
            {
                continue;
            }

            int o = i * AdditionalTexelsPerLight;
            scratch[o] = new Vector4(color, type);
            scratch[o + 1] = new Vector4(position, range);
            scratch[o + 2] = new Vector4(direction, inner);
            int packedIndex = IndexOf(packed, additional[i]);
            bool shadowed = packedIndex >= 0 && packedIndex < packedRects.Length;
            scratch[o + 3] = new Vector4(outer, shadowed ? 1f : 0f, shadowed ? packedIndex : 0f, 0f);
            if (shadowed)
            {
                scratch[o + 4] = packedRects[packedIndex];
                ShadowAtlas.PackTransposedRows(packedCameras[packedIndex].ViewProjection, rows);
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

    public static void ClearAdditionalLights(Effect effect, Texture2D buffer, Vector4[] scratch)
    {
        if (effect.Parameters["AdditionalLights"] is null && effect.Parameters["AdditionalLightCount"] is null)
        {
            return;
        }

        Array.Clear(scratch);
        for (int i = 0; i < MaxAdditionalLights; i++)
        {
            scratch[i * AdditionalTexelsPerLight] = new Vector4(0f, 0f, 0f, -1f);
        }

        buffer.SetData(scratch);
        effect.Parameters["AdditionalLights"]?.SetValue(buffer);
        effect.Parameters["AdditionalLightCount"]?.SetValue(0f);
    }

    public static void Apply(
        BasicEffect effect,
        IReadOnlyList<SceneObject> objects,
        Vector3 objectPosition,
        out string? skipped)
    {
        skipped = null;
        if (!HasAuthoredLights(objects))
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
        int ignored = 0;
        for (int i = 0; i < objects.Count; i++)
        {
            SceneObject obj = objects[i];
            if (!SceneLights.IsLight(obj))
            {
                continue;
            }

            if (used >= MaxSlots)
            {
                ignored++;
                continue;
            }

            if (!TryBind(slots[used], obj, objectPosition, objects))
            {
                ignored++;
                continue;
            }

            used++;
        }

        if (ignored > 0)
        {
            skipped = $"{ignored} light(s) skipped (hidden, invalid, BasicEffect 3-slot fallback, or over the {MaxVisibleLights} visible cap)";
        }
    }

    public static void ApplyCustom(
        Effect effect,
        Matrix world,
        Matrix view,
        Matrix projection,
        Vector3 diffuse,
        Texture2D? texture,
        IReadOnlyList<(string Parameter, Texture2D Texture)> maps,
        IReadOnlyList<EffectParamBinding>? parameters,
        IReadOnlyList<SceneObject> objects,
        Vector3 eyePosition,
        bool lightingEnabled,
        ReadOnlySpan<SceneObject> shadowCasters = default)
    {
        effect.Parameters["World"]?.SetValue(world);
        effect.Parameters["View"]?.SetValue(view);
        effect.Parameters["Projection"]?.SetValue(projection);
        effect.Parameters["WorldViewProjection"]?.SetValue(world * view * projection);
        Matrix inverse = Matrix.Invert(world);
        if (float.IsNaN(inverse.M11) || float.IsInfinity(inverse.M11))
        {
            inverse = Matrix.Identity;
        }

        effect.Parameters["WorldInverseTranspose"]?.SetValue(Matrix.Transpose(inverse));
        effect.Parameters["DiffuseColor"]?.SetValue(diffuse);
        bool textured = texture is not null;
        SetFloatOrBool(effect, "TextureEnabled", textured);
        if (textured)
        {
            effect.Parameters["Texture"]?.SetValue(texture);
        }

        bool mask = false;
        for (int i = 0; i < maps.Count; i++)
        {
            (string parameter, Texture2D map) = maps[i];
            if (string.IsNullOrWhiteSpace(parameter))
            {
                continue;
            }

            effect.Parameters[parameter]?.SetValue(map);
            if (parameter.Contains("Mask", StringComparison.OrdinalIgnoreCase))
            {
                mask = true;
            }
        }

        SetFloatOrBool(effect, "MaskEnabled", mask);
        BindLights(effect, objects, eyePosition, lightingEnabled, shadowCasters);
        effect.Parameters["Alpha"]?.SetValue(1f);
        ApplyParams(effect, parameters);
    }

    public static void BindLights(
        Effect effect,
        IReadOnlyList<SceneObject> objects,
        Vector3 eyePosition,
        bool lightingEnabled,
        ReadOnlySpan<SceneObject> shadowCasters = default)
    {
        if (effect.Parameters["LightCount"] is null && effect.Parameters["AmbientColor"] is null)
        {
            return;
        }

        effect.Parameters["EyePosition"]?.SetValue(eyePosition);
        effect.Parameters["CameraPosition"]?.SetValue(eyePosition);
        if (!lightingEnabled)
        {
            effect.Parameters["LightCount"]?.SetValue(0f);
            effect.Parameters["AmbientColor"]?.SetValue(Vector3.One);
            ClearLightSlots(effect);
            return;
        }

        if (!HasAuthoredLights(objects))
        {
            effect.Parameters["LightCount"]?.SetValue(1f);
            effect.Parameters["AmbientColor"]?.SetValue(new Vector3(0.28f));
            BindLightSlot(effect, 0, 0f, Vector3.One, Vector3.Zero, DefaultKeyLightDirection, 0f, 1f, 0f);
            ClearLightSlots(effect, from: 1);
            return;
        }

        effect.Parameters["AmbientColor"]?.SetValue(new Vector3(0.22f, 0.22f, 0.24f));
        int used = 0;
        if (!shadowCasters.IsEmpty)
        {
            for (int i = 0; i < shadowCasters.Length && used < MaxSlots; i++)
            {
                SceneObject obj = shadowCasters[i];
                if (obj is null || !TryPackLight(obj, objects, out float type, out Vector3 color, out Vector3 position, out Vector3 direction, out float range, out float inner, out float outer))
                {
                    continue;
                }

                BindLightSlot(effect, used, type, color, position, direction, range, inner, outer);
                used++;
            }
        }
        else
        {
            for (int i = 0; i < objects.Count && used < MaxSlots; i++)
            {
                SceneObject obj = objects[i];
                if (!IsPreviewCandidate(obj, objects) || !TryPackLight(obj, objects, out float type, out Vector3 color, out Vector3 position, out Vector3 direction, out float range, out float inner, out float outer))
                {
                    continue;
                }

                BindLightSlot(effect, used, type, color, position, direction, range, inner, outer);
                used++;
            }
        }

        effect.Parameters["LightCount"]?.SetValue((float)used);
        ClearLightSlots(effect, from: used);
    }

    public static void ApplyParams(Effect effect, IReadOnlyList<EffectParamBinding>? parameters)
    {
        if (parameters is null)
        {
            return;
        }

        for (int i = 0; i < parameters.Count; i++)
        {
            EffectParamBinding binding = parameters[i];
            if (string.IsNullOrWhiteSpace(binding.Name) || binding.Value.Length == 0)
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
                SetParam(parameter, binding.Value);
            }
            catch (Exception)
            {
            }
        }
    }

    private static void SetParam(EffectParameter parameter, float[] values)
    {
        if (parameter.ParameterType == EffectParameterType.Bool)
        {
            parameter.SetValue(values[0] > 0.5f);
            return;
        }

        switch (values.Length)
        {
            case 1:
                parameter.SetValue(values[0]);
                break;
            case 2:
                parameter.SetValue(new Vector2(values[0], values[1]));
                break;
            case 3:
                parameter.SetValue(new Vector3(values[0], values[1], values[2]));
                break;
            default:
                parameter.SetValue(new Vector4(values[0], values[1], values[2], values.Length > 3 ? values[3] : 1f));
                break;
        }
    }

    private static bool TryBind(
        DirectionalLight slot,
        SceneObject obj,
        Vector3 objectPosition,
        IReadOnlyList<SceneObject> objects)
    {
        if (!SceneComponents.ContributesLight(obj))
        {
            return false;
        }

        LightData data = obj.Light ?? new LightData();
        Vector3 color = ToXna(data.Color) * MathF.Max(data.Intensity, 0f);
        if (!IsFinite(color))
        {
            return false;
        }

        Vector3 direction;
        switch (data.Kind)
        {
            case SceneLightKind.Directional:
                direction = ObjectTransform.WorldLightTravel(obj, objects);
                break;
            case SceneLightKind.Point:
            case SceneLightKind.Spot:
                if (!float.IsFinite(data.Range) || data.Range <= 0f)
                {
                    return false;
                }

                Vector3 origin = ObjectTransform.WorldTranslation(obj, objects);
                if (!IsFinite(origin))
                {
                    return false;
                }

                Vector3 travel = objectPosition - origin;
                float distance = travel.Length();
                if (distance < 1e-4f)
                {
                    return false;
                }

                direction = travel / distance;
                float atten = 1f - MathF.Min(distance / data.Range, 1f);
                atten *= atten;
                if (data.Kind == SceneLightKind.Spot)
                {
                    Vector3 spotDir = ObjectTransform.WorldLightTravel(obj, objects);
                    if (!IsFinite(spotDir) || spotDir.LengthSquared() < 1e-8f)
                    {
                        return false;
                    }

                    spotDir.Normalize();
                    float cone = Vector3.Dot(direction, spotDir);
                    float inner = MathF.Cos(MathHelper.ToRadians(MathF.Max(data.InnerConeDegrees, 0.1f)));
                    float outer = MathF.Cos(MathHelper.ToRadians(MathF.Max(data.OuterConeDegrees, data.InnerConeDegrees + 0.1f)));
                    atten *= MathHelper.Clamp((cone - outer) / MathF.Max(inner - outer, 1e-4f), 0f, 1f);
                }

                color *= atten;
                break;
            default:
                return false;
        }

        if (!IsFinite(direction) || direction.LengthSquared() < 1e-8f || color.LengthSquared() < 1e-8f)
        {
            return false;
        }

        slot.Enabled = true;
        slot.DiffuseColor = color;
        slot.SpecularColor = color * 0.25f;
        slot.Direction = direction;
        return true;
    }

    private static bool TryPackLight(
        SceneObject obj,
        IReadOnlyList<SceneObject> objects,
        out float type,
        out Vector3 color,
        out Vector3 position,
        out Vector3 direction,
        out float range,
        out float inner,
        out float outer)
    {
        type = -1f;
        color = Vector3.Zero;
        position = Vector3.Zero;
        direction = Vector3.Zero;
        range = 0f;
        inner = 1f;
        outer = 0f;
        LightData data = obj.Light ?? new LightData();
        color = ToXna(data.Color) * MathF.Max(data.Intensity, 0f);
        switch (data.Kind)
        {
            case SceneLightKind.Directional:
                type = 0f;
                direction = ObjectTransform.WorldLightTravel(obj, objects);
                return true;
            case SceneLightKind.Point:
                type = 1f;
                position = ObjectTransform.WorldTranslation(obj, objects);
                range = data.Range;
                return true;
            case SceneLightKind.Spot:
                type = 2f;
                position = ObjectTransform.WorldTranslation(obj, objects);
                direction = ObjectTransform.WorldLightTravel(obj, objects);
                range = data.Range;
                inner = MathF.Cos(MathHelper.ToRadians(MathF.Max(data.InnerConeDegrees, 0.1f)));
                outer = MathF.Cos(MathHelper.ToRadians(MathF.Max(data.OuterConeDegrees, data.InnerConeDegrees + 0.1f)));
                return true;
            default:
                return false;
        }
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
        effect.Parameters["LightType" + n]?.SetValue(type);
        effect.Parameters["LightColor" + n]?.SetValue(color);
        effect.Parameters["LightPosition" + n]?.SetValue(position);
        effect.Parameters["LightDirection" + n]?.SetValue(direction);
        effect.Parameters["LightRange" + n]?.SetValue(range);
        effect.Parameters["LightInner" + n]?.SetValue(inner);
        effect.Parameters["LightOuter" + n]?.SetValue(outer);
        effect.Parameters["LightA" + n]?.SetValue(new Vector4(color, type));
        effect.Parameters["LightB" + n]?.SetValue(new Vector4(position, range));
        effect.Parameters["LightC" + n]?.SetValue(new Vector4(direction, inner));
    }

    private static void ClearLightSlots(Effect effect, int from = 0)
    {
        for (int i = from; i < MaxSlots; i++)
        {
            BindLightSlot(effect, i, -1f, Vector3.Zero, Vector3.Zero, Vector3.Zero, 0f, 1f, 0f);
        }
    }

    private static bool IsPreviewCandidate(SceneObject obj, IReadOnlyList<SceneObject> objects)
    {
        if (!SceneComponents.ContributesLight(obj))
        {
            return false;
        }

        LightData data = obj.Light ?? new LightData();
        Vector3 color = ToXna(data.Color) * MathF.Max(data.Intensity, 0f);
        if (!IsFinite(color) || color.LengthSquared() < 1e-8f)
        {
            return false;
        }

        switch (data.Kind)
        {
            case SceneLightKind.Directional:
                return IsFinite(ObjectTransform.WorldLightTravel(obj, objects));
            case SceneLightKind.Point:
            case SceneLightKind.Spot:
                if (!float.IsFinite(data.Range) || data.Range <= 0f)
                {
                    return false;
                }

                Vector3 origin = ObjectTransform.WorldTranslation(obj, objects);
                if (!IsFinite(origin))
                {
                    return false;
                }

                if (data.Kind == SceneLightKind.Spot)
                {
                    Vector3 spotDir = ObjectTransform.WorldLightTravel(obj, objects);
                    return IsFinite(spotDir) && spotDir.LengthSquared() >= 1e-8f;
                }

                return true;
            default:
                return false;
        }
    }

    private static bool Contains(ReadOnlySpan<SceneObject> list, int count, SceneObject obj)
    {
        return IndexOf(list, count, obj) >= 0;
    }

    private static int IndexOf(ReadOnlySpan<SceneObject> list, SceneObject obj) =>
        IndexOf(list, list.Length, obj);

    private static int IndexOf(ReadOnlySpan<SceneObject> list, int count, SceneObject obj)
    {
        for (int i = 0; i < count; i++)
        {
            if (ReferenceEquals(list[i], obj))
            {
                return i;
            }
        }

        return -1;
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

    private static float AdditionalScore(
        SceneObject obj,
        IReadOnlyList<SceneObject> objects,
        Vector3 objectPosition,
        float objectRadius)
    {
        if (!TryPackLight(obj, objects, out float type, out Vector3 color, out Vector3 position, out _, out float range, out _, out _))
        {
            return -1f;
        }

        float intensity = color.Length();
        if (type < 0.5f)
        {
            return intensity * 8f;
        }

        float dist = Vector3.Distance(position, objectPosition);
        float reach = range + MathF.Max(objectRadius, 0f);
        if (dist > reach || range <= 0f)
        {
            return -1f;
        }

        return intensity * (1f - dist / reach);
    }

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

    private static Vector3 ToXna(Vector3Data value) => new(value.X, value.Y, value.Z);

    private static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
}
