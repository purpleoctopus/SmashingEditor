using Microsoft.Xna.Framework.Graphics;
using SmashingEditor.Assets;

namespace SmashingEditor.App;

internal static class EffectParameterCatalog
{
    public static IReadOnlyList<EffectParamInfo> FromEffect(Effect effect)
    {
        List<EffectParamInfo> parameters = [];
        foreach (EffectParameter parameter in effect.Parameters)
        {
            if (EffectSourceReader.IsEngineOwned(parameter.Name))
            {
                continue;
            }

            if (parameter.ParameterClass == EffectParameterClass.Matrix
                || parameter.ParameterClass == EffectParameterClass.Struct)
            {
                continue;
            }

            try
            {
                if (TryDescribe(parameter, out EffectParamInfo info))
                {
                    parameters.Add(info);
                }
            }
            catch (Exception)
            {
            }
        }

        return parameters;
    }

    private static bool TryDescribe(EffectParameter parameter, out EffectParamInfo info)
    {
        info = null!;
        EffectParamKind kind;
        float[] defaults = [];
        if (parameter.ParameterType is EffectParameterType.Texture2D
            or EffectParameterType.Texture
            or EffectParameterType.Texture1D
            or EffectParameterType.Texture3D
            or EffectParameterType.TextureCube)
        {
            kind = EffectParamKind.Texture;
        }
        else if (parameter.ParameterType == EffectParameterType.Bool)
        {
            kind = EffectParamKind.Bool;
            defaults = [parameter.GetValueBoolean() ? 1f : 0f];
        }
        else if (parameter.ParameterClass == EffectParameterClass.Scalar)
        {
            kind = EffectParamKind.Float;
            defaults = [parameter.GetValueSingle()];
        }
        else if (parameter.ParameterClass == EffectParameterClass.Vector)
        {
            int count = Math.Max(parameter.ColumnCount, parameter.RowCount);
            kind = count switch
            {
                2 => EffectParamKind.Vector2,
                3 => EffectParamKind.Vector3,
                4 => EffectParamKind.Vector4,
                _ => EffectParamKind.Float
            };
            defaults = kind switch
            {
                EffectParamKind.Vector2 => ToArray(parameter.GetValueVector2()),
                EffectParamKind.Vector3 => ToArray(parameter.GetValueVector3()),
                EffectParamKind.Vector4 => ToArray(parameter.GetValueVector4()),
                _ => [parameter.GetValueSingle()]
            };
        }
        else
        {
            return false;
        }

        info = new EffectParamInfo { Name = parameter.Name, Kind = kind, Defaults = defaults };
        return true;
    }

    private static float[] ToArray(Microsoft.Xna.Framework.Vector2 value) => [value.X, value.Y];

    private static float[] ToArray(Microsoft.Xna.Framework.Vector3 value) => [value.X, value.Y, value.Z];

    private static float[] ToArray(Microsoft.Xna.Framework.Vector4 value) => [value.X, value.Y, value.Z, value.W];
}
