namespace SmashingEditor.Core.Scenes;

/// <summary>Helpers for authored camera objects. Each world should have exactly one Main camera.</summary>
public static class SceneCameras
{
    public const string MainId = "main";

    public static Vector3Data DefaultPosition => new(0f, 5f, 10f);

    public const float DefaultFovDegrees = 45f;

    /// <summary>Euler degrees that look from <see cref="DefaultPosition"/> at the origin (identity looks along −Z).</summary>
    public static Vector3Data DefaultRotation => LookRotation(DefaultPosition, Vector3Data.Zero);

    public static SceneObject CreateMain() =>
        SceneObject.CreateCamera(MainId, DefaultPosition, DefaultFovDegrees, main: true);

    public static bool IsCamera(SceneObject obj) => obj.Kind == SceneObjectKind.Camera;

    public static bool IsMain(SceneObject obj) => IsCamera(obj) && obj.Camera is { Main: true };

    public static SceneObject? FindMain(IReadOnlyList<SceneObject> objects)
    {
        SceneObject? first = null;
        for (int i = 0; i < objects.Count; i++)
        {
            SceneObject obj = objects[i];
            if (!IsCamera(obj))
            {
                continue;
            }

            first ??= obj;
            if (obj.Camera is { Main: true })
            {
                return obj;
            }
        }

        return first;
    }

    /// <summary>
    /// Yaw/pitch (degrees, no roll) that aims local −Z from <paramref name="eye"/> at
    /// <paramref name="target"/>. Matches MonoGame <c>CreateFromYawPitchRoll</c>.
    /// </summary>
    public static Vector3Data LookRotation(Vector3Data eye, Vector3Data target)
    {
        float dx = target.X - eye.X;
        float dy = target.Y - eye.Y;
        float dz = target.Z - eye.Z;
        float xz = MathF.Sqrt((dx * dx) + (dz * dz));
        if ((dx * dx) + (dy * dy) + (dz * dz) < 1e-16f)
        {
            return Vector3Data.Zero;
        }

        float yaw = MathF.Atan2(-dx, -dz);
        float pitch = xz < 1e-8f ? MathF.CopySign(MathF.PI / 2f, dy) : MathF.Atan2(dy, xz);
        return new(pitch * (180f / MathF.PI), yaw * (180f / MathF.PI), 0f);
    }

    public static CameraSettings ToSettings(SceneObject obj)
    {
        CameraData data = obj.Camera ?? new CameraData();
        return new CameraSettings
        {
            Position = obj.Transform.Position,
            Rotation = obj.Transform.Rotation,
            FovDegrees = data.FovDegrees
        };
    }

    public static void ApplySettings(SceneObject obj, CameraSettings settings)
    {
        obj.Kind = SceneObjectKind.Camera;
        obj.Transform.Position = settings.Position;
        obj.Transform.Rotation = IsNearlyZero(settings.Rotation)
            ? LookRotation(settings.Position, settings.Target)
            : settings.Rotation;
        obj.Camera ??= new CameraData();
        obj.Camera.FovDegrees = settings.FovDegrees;
    }

    private static bool IsNearlyZero(Vector3Data value) =>
        MathF.Abs(value.X) <= 1e-5f && MathF.Abs(value.Y) <= 1e-5f && MathF.Abs(value.Z) <= 1e-5f;
}
