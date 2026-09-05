using SmashingEditor.Core.Scenes;

namespace SmashingEditor.WorldCode;

public static class SceneEquivalence
{
    public static bool AreEquivalent(SceneData a, SceneData b, out string mismatch)
    {
        if (MathF.Abs(a.Settings.GroundY - b.Settings.GroundY) > 1e-4f)
        {
            mismatch = $"GroundY {a.Settings.GroundY} != {b.Settings.GroundY}";
            return false;
        }

        if (!CamerasEqual(a.Settings.Camera, b.Settings.Camera))
        {
            mismatch = "camera preset mismatch";
            return false;
        }

        if (!LightsEqual(a.Settings.Lights, b.Settings.Lights))
        {
            mismatch = "lights mismatch";
            return false;
        }

        if (a.Objects.Count != b.Objects.Count)
        {
            mismatch = $"object count {a.Objects.Count} != {b.Objects.Count}";
            return false;
        }

        for (int i = 0; i < a.Objects.Count; i++)
        {
            SceneObject left = a.Objects[i];
            SceneObject right = b.Objects[i];
            if (left.Id != right.Id)
            {
                mismatch = $"objects[{i}] id '{left.Id}' != '{right.Id}'";
                return false;
            }

            if (left.Mesh is null != right.Mesh is null
                || left.Sprite is null != right.Sprite is null)
            {
                mismatch = $"'{left.Id}' renderer mismatch";
                return false;
            }

            if ((left.Mesh is not null && left.Mesh.Enabled != right.Mesh!.Enabled)
                || (left.Sprite is not null && left.Sprite.Enabled != right.Sprite!.Enabled))
            {
                mismatch = $"'{left.Id}' renderer enabled mismatch";
                return false;
            }

            if (left.Shape != right.Shape)
            {
                mismatch = $"'{left.Id}' shape {left.Shape} != {right.Shape}";
                return false;
            }

            if (left.Asset != right.Asset)
            {
                mismatch = $"'{left.Id}' asset mismatch";
                return false;
            }

            if (!string.Equals(left.Parent, right.Parent, StringComparison.Ordinal))
            {
                mismatch = $"'{left.Id}' parent mismatch";
                return false;
            }

            if (!VectorsEqual(left.Transform.Position, right.Transform.Position))
            {
                mismatch = $"'{left.Id}' position mismatch";
                return false;
            }

            if (!VectorsEqual(left.Transform.Rotation, right.Transform.Rotation))
            {
                mismatch = $"'{left.Id}' rotation mismatch";
                return false;
            }

            if (!VectorsEqual(left.Transform.Scale, right.Transform.Scale))
            {
                mismatch = $"'{left.Id}' scale mismatch";
                return false;
            }

            if (left.Render.Layer != right.Render.Layer
                || left.Render.Visible != right.Render.Visible
                || left.Render.Enabled != right.Render.Enabled
                || left.Render.Billboard != right.Render.Billboard
                || left.Render.Filter != right.Render.Filter
                || !string.Equals(left.Render.Effect, right.Render.Effect, StringComparison.Ordinal)
                || !MapsEqual(left.Render.Maps, right.Render.Maps)
                || !ParamsEqual(left.Render.Params, right.Render.Params))
            {
                mismatch = $"'{left.Id}' render mismatch";
                return false;
            }

            if (!ObjectCamerasEqual(left.Camera, right.Camera))
            {
                mismatch = $"'{left.Id}' camera mismatch";
                return false;
            }

            if (!ObjectLightsEqual(left.Light, right.Light))
            {
                mismatch = $"'{left.Id}' light mismatch";
                return false;
            }

            if (!ObjectCollidersEqual(left.Collider, right.Collider))
            {
                mismatch = $"'{left.Id}' collider mismatch";
                return false;
            }

            if (!ObjectColliders2DEqual(left.Collider2D, right.Collider2D))
            {
                mismatch = $"'{left.Id}' collider2d mismatch";
                return false;
            }

            if (!left.Tags.SequenceEqual(right.Tags))
            {
                mismatch = $"'{left.Id}' tags mismatch";
                return false;
            }
        }

        mismatch = string.Empty;
        return true;
    }

    private static bool CamerasEqual(CameraSettings? a, CameraSettings? b)
    {
        if (a is null && b is null)
        {
            return true;
        }

        if (a is null || b is null)
        {
            return false;
        }

        return VectorsEqual(a.Position, b.Position)
               && VectorsEqual(a.Target, b.Target)
               && MathF.Abs(a.FovDegrees - b.FovDegrees) <= 1e-4f;
    }

    private static bool LightsEqual(List<SceneLight>? a, List<SceneLight>? b)
    {
        if (IsEmpty(a) && IsEmpty(b))
        {
            return true;
        }

        if (a is null || b is null || a.Count != b.Count)
        {
            return false;
        }

        for (int i = 0; i < a.Count; i++)
        {
            SceneLight left = a[i];
            SceneLight right = b[i];
            if (left.Id != right.Id
                || left.Kind != right.Kind
                || left.Enabled != right.Enabled
                || !VectorsEqual(left.Color, right.Color)
                || MathF.Abs(left.Intensity - right.Intensity) > 1e-4f
                || !VectorsEqual(left.Direction, right.Direction)
                || !VectorsEqual(left.Position, right.Position)
                || MathF.Abs(left.Range - right.Range) > 1e-4f
                || MathF.Abs(left.InnerConeDegrees - right.InnerConeDegrees) > 1e-4f
                || MathF.Abs(left.OuterConeDegrees - right.OuterConeDegrees) > 1e-4f)
            {
                return false;
            }
        }

        return true;
    }

    private static bool ObjectCamerasEqual(CameraData? a, CameraData? b)
    {
        if (a is null && b is null)
        {
            return true;
        }

        if (a is null || b is null)
        {
            return false;
        }

        return a.Main == b.Main
               && a.Enabled == b.Enabled
               && MathF.Abs(a.FovDegrees - b.FovDegrees) <= 1e-4f;
    }

    private static bool ObjectLightsEqual(LightData? a, LightData? b)
    {
        if (a is null && b is null)
        {
            return true;
        }

        if (a is null || b is null)
        {
            return false;
        }

        if (a.Kind != b.Kind
            || a.Enabled != b.Enabled
            || !VectorsEqual(a.Color, b.Color)
            || MathF.Abs(a.Intensity - b.Intensity) > 1e-4f
            || a.ShadowType != b.ShadowType
            || !VectorsEqual(a.ShadowColor, b.ShadowColor)
            || MathF.Abs(a.ShadowStrength - b.ShadowStrength) > 1e-4f
            || a.ShadowResolution != b.ShadowResolution
            || MathF.Abs(a.ShadowBias - b.ShadowBias) > 1e-4f
            || MathF.Abs(a.ShadowNormalBias - b.ShadowNormalBias) > 1e-4f
            || MathF.Abs(a.ShadowNearPlane - b.ShadowNearPlane) > 1e-4f)
        {
            return false;
        }

        // Writer omits range on directional and cones on non-spots. Comparing those leftovers
        // against reader defaults fails save verification after Spot → Point (or Point → sun).
        if (a.Kind != SceneLightKind.Directional && MathF.Abs(a.Range - b.Range) > 1e-4f)
        {
            return false;
        }

        return a.Kind != SceneLightKind.Spot
               || (MathF.Abs(a.InnerConeDegrees - b.InnerConeDegrees) <= 1e-4f
                   && MathF.Abs(a.OuterConeDegrees - b.OuterConeDegrees) <= 1e-4f);
    }

    private static bool ObjectCollidersEqual(ColliderData? a, ColliderData? b)
    {
        if (a is null && b is null)
        {
            return true;
        }

        if (a is null || b is null)
        {
            return false;
        }

        if (a.Enabled != b.Enabled
            || a.Kind != b.Kind
            || !VectorsEqual(a.Center, b.Center)
            || a.IsTrigger != b.IsTrigger)
        {
            return false;
        }

        if (a.Kind == SceneColliderKind.Box)
        {
            return VectorsEqual(a.Size, b.Size);
        }

        return MathF.Abs(a.Radius - b.Radius) <= 1e-4f;
    }

    private static bool ObjectColliders2DEqual(Collider2DData? a, Collider2DData? b)
    {
        if (a is null && b is null)
        {
            return true;
        }

        if (a is null || b is null)
        {
            return false;
        }

        if (a.Enabled != b.Enabled
            || a.Kind != b.Kind
            || !VectorsEqual(a.Center, b.Center)
            || a.IsTrigger != b.IsTrigger)
        {
            return false;
        }

        if (a.Kind == SceneCollider2DKind.Box)
        {
            return VectorsEqual(a.Size, b.Size);
        }

        return MathF.Abs(a.Radius - b.Radius) <= 1e-4f;
    }

    private static bool MapsEqual(List<EffectMapBinding>? a, List<EffectMapBinding>? b)
    {
        if (IsEmpty(a) && IsEmpty(b))
        {
            return true;
        }

        if (a is null || b is null || a.Count != b.Count)
        {
            return false;
        }

        for (int i = 0; i < a.Count; i++)
        {
            if (a[i].Parameter != b[i].Parameter || a[i].Asset != b[i].Asset)
            {
                return false;
            }
        }

        return true;
    }

    private static bool ParamsEqual(List<EffectParamBinding>? a, List<EffectParamBinding>? b)
    {
        if (IsEmpty(a) && IsEmpty(b))
        {
            return true;
        }

        if (a is null || b is null || a.Count != b.Count)
        {
            return false;
        }

        for (int i = 0; i < a.Count; i++)
        {
            if (a[i].Name != b[i].Name || !FloatsEqual(a[i].Value, b[i].Value))
            {
                return false;
            }
        }

        return true;
    }

    private static bool FloatsEqual(float[] a, float[] b)
    {
        if (a.Length != b.Length)
        {
            return false;
        }

        for (int i = 0; i < a.Length; i++)
        {
            if (MathF.Abs(a[i] - b[i]) > 1e-4f)
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsEmpty<T>(List<T>? list) => list is null || list.Count == 0;

    private static bool VectorsEqual(Vector3Data a, Vector3Data b) =>
        MathF.Abs(a.X - b.X) <= 1e-4f
        && MathF.Abs(a.Y - b.Y) <= 1e-4f
        && MathF.Abs(a.Z - b.Z) <= 1e-4f;
}
