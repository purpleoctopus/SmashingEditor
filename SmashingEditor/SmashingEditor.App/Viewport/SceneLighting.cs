using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using SmashingEditor.Core.Scenes;

namespace SmashingEditor.App;

/// <summary>
/// Packs authored light objects into <see cref="BasicEffect"/>'s three directional slots (fallback
/// when <c>Lighting.xnb</c> is missing). Point and spot are approximated from the shaded object's
/// origin. Invalid lights are skipped.
/// </summary>
internal static class SceneLighting
{
    public const int MaxSlots = 3;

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
            if (SceneLights.IsLight(obj) && obj.Render.Visible)
            {
                return true;
            }
        }

        return false;
    }

    public static int CollectPreviewLights(IReadOnlyList<SceneObject> objects, Span<SceneObject> dest)
    {
        int used = 0;
        int limit = Math.Min(dest.Length, MaxSlots);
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
            skipped = $"{ignored} light(s) skipped (hidden, invalid, or over the {MaxSlots}-slot preview cap)";
        }
    }

    public static void ApplyCustom(
        Effect effect,
        Matrix world,
        Matrix view,
        Matrix projection,
        Vector3 diffuse,
        Texture2D? texture,
        IReadOnlyList<(string Parameter, Texture2D Texture)> maps)
    {
        effect.Parameters["World"]?.SetValue(world);
        effect.Parameters["View"]?.SetValue(view);
        effect.Parameters["Projection"]?.SetValue(projection);
        Matrix inverseTranspose = Matrix.Transpose(Matrix.Invert(world));
        effect.Parameters["WorldInverseTranspose"]?.SetValue(inverseTranspose);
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
            if (string.Equals(parameter, "MaskTexture", StringComparison.Ordinal))
            {
                mask = true;
            }
        }

        SetFloatOrBool(effect, "MaskEnabled", mask);
        effect.Parameters["Alpha"]?.SetValue(1f);
    }

    private static bool TryBind(
        DirectionalLight slot,
        SceneObject obj,
        Vector3 objectPosition,
        IReadOnlyList<SceneObject> objects)
    {
        if (!obj.Render.Visible)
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

    private static bool IsPreviewCandidate(SceneObject obj, IReadOnlyList<SceneObject> objects)
    {
        if (!SceneLights.IsLight(obj) || !obj.Render.Visible)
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
