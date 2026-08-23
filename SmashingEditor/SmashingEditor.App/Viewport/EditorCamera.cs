using Microsoft.Xna.Framework;
using SmashingEditor.Core.Scenes;
using XnaViewport = Microsoft.Xna.Framework.Graphics.Viewport;

namespace SmashingEditor.App;

/// <summary>
/// Orbit camera for the editor viewport: rotates around <see cref="Target"/> at a given
/// yaw, pitch, and distance. Can also lock to a scene <see cref="CameraSettings"/> preset.
/// </summary>
public sealed class EditorCamera
{
    public const float MinDistance = 1.5f;
    public const float MaxDistance = 150f;

    private const float NearPlane = 0.1f;
    private const float FarPlane = 500f;
    private const float ZoomPerNotch = 1.15f;
    private const float MinFovDegrees = 1f;
    private const float MaxFovDegrees = 179f;

    /// <summary>Kept just short of vertical so the view matrix never degenerates against world up.</summary>
    private const float PitchLimit = MathHelper.PiOver2 - 0.05f;

    private Vector3 _presetPosition;
    private Vector3 _presetTarget;
    private Matrix? _presetView;
    private Vector3 _savedTarget;
    private float _savedYaw;
    private float _savedPitch;
    private float _savedDistance;
    private float _savedFov;
    private bool _hasSavedFree;

    public Vector3 Target { get; set; } = Vector3.Zero;

    public float Yaw { get; private set; } = MathHelper.ToRadians(45f);

    public float Pitch { get; private set; } = MathHelper.ToRadians(30f);

    public float Distance { get; private set; } = 18f;

    public float FieldOfView { get; set; } = MathHelper.PiOver4;

    public bool UsingPreset { get; private set; }

    public string? PresetObjectId { get; private set; }

    public Vector3 LookAt
    {
        get
        {
            if (UsingPreset && _presetView is Matrix view)
            {
                Vector3 forward = Vector3.TransformNormal(Vector3.Forward, Matrix.Invert(view));
                if (forward.LengthSquared() < 1e-12f)
                {
                    return _presetPosition;
                }

                forward.Normalize();
                return _presetPosition + forward;
            }

            return UsingPreset ? _presetTarget : Target;
        }
    }

    public Vector3 Position => UsingPreset ? _presetPosition : Target + Offset * Distance;

    public Matrix View => UsingPreset && _presetView is Matrix view
        ? view
        : Matrix.CreateLookAt(Position, LookAt, Vector3.Up);

    private Vector3 Offset => new(
        MathF.Cos(Pitch) * MathF.Sin(Yaw),
        MathF.Sin(Pitch),
        MathF.Cos(Pitch) * MathF.Cos(Yaw));

    public Matrix GetProjection(float aspectRatio) =>
        Matrix.CreatePerspectiveFieldOfView(FieldOfView, aspectRatio, NearPlane, FarPlane);

    /// <summary>Rotates around the target. Deltas are in radians, derived from mouse displacement.</summary>
    public void Orbit(float yawDelta, float pitchDelta)
    {
        if (UsingPreset)
        {
            return;
        }

        Yaw = MathHelper.WrapAngle(Yaw + yawDelta);
        Pitch = Math.Clamp(Pitch + pitchDelta, -PitchLimit, PitchLimit);
    }

    /// <summary>
    /// Moves the target along the camera's right and up axes. Pixel deltas are converted using the
    /// distance to the target, so a drag moves the same amount of visible scene at any zoom level.
    /// </summary>
    public void Pan(float rightPixels, float upPixels, int viewportHeight)
    {
        if (UsingPreset || viewportHeight <= 0)
        {
            return;
        }

        float worldUnitsPerPixel = 2f * Distance * MathF.Tan(FieldOfView * 0.5f) / viewportHeight;

        Matrix view = View;
        Vector3 right = new(view.M11, view.M21, view.M31);
        Vector3 up = new(view.M12, view.M22, view.M32);

        Target += (right * rightPixels + up * upPixels) * worldUnitsPerPixel;
    }

    /// <summary>Zooms toward the target. Multiplicative so each notch feels equal at any distance.</summary>
    public void Zoom(float notches)
    {
        if (UsingPreset)
        {
            return;
        }

        Distance = Math.Clamp(Distance * MathF.Pow(ZoomPerNotch, -notches), MinDistance, MaxDistance);
    }

    public bool TryEnterPreset(CameraSettings? preset, string? objectId = null)
    {
        if (preset is null)
        {
            return false;
        }

        if (!UsingPreset)
        {
            SaveFree();
        }

        ApplyPreset(preset, objectId);
        return true;
    }

    public void ApplyPreset(CameraSettings preset, string? objectId = null)
    {
        _presetView = null;
        _presetPosition = ObjectTransform.ToXna(preset.Position);
        _presetTarget = ObjectTransform.ToXna(preset.Target);
        FieldOfView = MathHelper.ToRadians(Math.Clamp(preset.FovDegrees, MinFovDegrees, MaxFovDegrees));
        UsingPreset = true;
        PresetObjectId = objectId;
    }

    public bool TryEnterWorldView(Matrix world, float fovDegrees, string objectId)
    {
        if (!UsingPreset)
        {
            SaveFree();
        }

        ApplyWorldView(world, fovDegrees, objectId);
        return true;
    }

    public void ApplyWorldView(Matrix world, float fovDegrees, string objectId)
    {
        if (!world.Decompose(out _, out Quaternion rotation, out Vector3 position))
        {
            position = world.Translation;
            rotation = Quaternion.Identity;
        }

        _presetPosition = position;
        _presetView = Matrix.Invert(
            Matrix.CreateFromQuaternion(rotation) * Matrix.CreateTranslation(position));
        FieldOfView = MathHelper.ToRadians(Math.Clamp(fovDegrees, MinFovDegrees, MaxFovDegrees));
        UsingPreset = true;
        PresetObjectId = objectId;
    }

    public void ExitPreset()
    {
        if (!UsingPreset)
        {
            return;
        }

        UsingPreset = false;
        PresetObjectId = null;
        _presetView = null;
        if (_hasSavedFree)
        {
            Target = _savedTarget;
            Yaw = _savedYaw;
            Pitch = _savedPitch;
            Distance = _savedDistance;
            FieldOfView = _savedFov;
        }
    }

    public CameraSettings Capture() => new()
    {
        Position = ObjectTransform.FromXna(Position),
        Rotation = ObjectTransform.FromXna(ObjectTransform.ToEulerDegrees(Matrix.Invert(View))),
        Target = ObjectTransform.FromXna(LookAt),
        FovDegrees = MathHelper.ToDegrees(FieldOfView)
    };

    public Ray ScreenPointToRay(Point screenPoint, XnaViewport viewport)
    {
        Matrix view = View;
        Matrix projection = GetProjection(viewport.AspectRatio);

        Vector3 near = viewport.Unproject(new Vector3(screenPoint.X, screenPoint.Y, 0f), projection, view, Matrix.Identity);
        Vector3 far = viewport.Unproject(new Vector3(screenPoint.X, screenPoint.Y, 1f), projection, view, Matrix.Identity);

        return new Ray(near, Vector3.Normalize(far - near));
    }

    private void SaveFree()
    {
        _savedTarget = Target;
        _savedYaw = Yaw;
        _savedPitch = Pitch;
        _savedDistance = Distance;
        _savedFov = FieldOfView;
        _hasSavedFree = true;
    }
}
