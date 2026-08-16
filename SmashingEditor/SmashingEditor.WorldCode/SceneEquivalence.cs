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

            if (left.Kind != right.Kind)
            {
                mismatch = $"'{left.Id}' kind {left.Kind} != {right.Kind}";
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
                || left.Render.Billboard != right.Render.Billboard
                || left.Render.Filter != right.Render.Filter)
            {
                mismatch = $"'{left.Id}' render mismatch";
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

    private static bool VectorsEqual(Vector3Data a, Vector3Data b) =>
        MathF.Abs(a.X - b.X) <= 1e-4f
        && MathF.Abs(a.Y - b.Y) <= 1e-4f
        && MathF.Abs(a.Z - b.Z) <= 1e-4f;
}
