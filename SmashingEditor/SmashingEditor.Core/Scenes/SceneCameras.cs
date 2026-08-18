namespace SmashingEditor.Core.Scenes;

/// <summary>Helpers for authored camera objects. Each world should have exactly one Main camera.</summary>
public static class SceneCameras
{
    public const string MainId = "main";

    public static Vector3Data DefaultPosition => new(0f, 5f, 10f);

    public const float DefaultFovDegrees = 45f;

    public static SceneObject CreateMain() =>
        SceneObject.CreateCamera(MainId, DefaultPosition, Vector3Data.Zero, DefaultFovDegrees, main: true);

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

    public static CameraSettings ToSettings(SceneObject obj)
    {
        CameraData data = obj.Camera ?? new CameraData();
        return new CameraSettings
        {
            Position = obj.Transform.Position,
            Target = data.Target,
            FovDegrees = data.FovDegrees
        };
    }

    public static void ApplySettings(SceneObject obj, CameraSettings settings)
    {
        obj.Kind = SceneObjectKind.Camera;
        obj.Transform.Position = settings.Position;
        obj.Camera ??= new CameraData();
        obj.Camera.Target = settings.Target;
        obj.Camera.FovDegrees = settings.FovDegrees;
    }
}
