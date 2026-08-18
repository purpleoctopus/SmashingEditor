namespace SmashingEditor.Core.Scenes;

/// <summary>
/// Maps Euler rotation (degrees, same yaw-pitch-roll as the viewport gizmos) to a light travel
/// direction. Identity rotation aims down <c>(0, -1, 0)</c>.
/// </summary>
public static class LightOrientation
{
    public static Vector3Data DefaultDirection => new(0f, -1f, 0f);

    public static Vector3Data DirectionFromRotation(Vector3Data eulerDegrees)
    {
        float yaw = DegToRad(eulerDegrees.Y);
        float pitch = DegToRad(eulerDegrees.X);
        float roll = DegToRad(eulerDegrees.Z);

        float halfRoll = roll * 0.5f;
        float sinRoll = MathF.Sin(halfRoll);
        float cosRoll = MathF.Cos(halfRoll);
        float halfPitch = pitch * 0.5f;
        float sinPitch = MathF.Sin(halfPitch);
        float cosPitch = MathF.Cos(halfPitch);
        float halfYaw = yaw * 0.5f;
        float sinYaw = MathF.Sin(halfYaw);
        float cosYaw = MathF.Cos(halfYaw);

        float qx = (cosYaw * sinPitch * cosRoll) + (sinYaw * cosPitch * sinRoll);
        float qy = (sinYaw * cosPitch * cosRoll) - (cosYaw * sinPitch * sinRoll);
        float qz = (cosYaw * cosPitch * sinRoll) - (sinYaw * sinPitch * cosRoll);
        float qw = (cosYaw * cosPitch * cosRoll) + (sinYaw * sinPitch * sinRoll);
        return Transform(qx, qy, qz, qw, 0f, -1f, 0f);
    }

    public static Vector3Data RotationFromDirection(Vector3Data direction)
    {
        float x = direction.X;
        float y = direction.Y;
        float z = direction.Z;
        float lenSq = (x * x) + (y * y) + (z * z);
        if (lenSq < 1e-12f)
        {
            return Vector3Data.Zero;
        }

        float inv = 1f / MathF.Sqrt(lenSq);
        x *= inv;
        y *= inv;
        z *= inv;

        float cosPitch = Math.Clamp(-y, -1f, 1f);
        float pitch = MathF.Acos(cosPitch);
        float sinPitch = MathF.Sin(pitch);
        float yaw = sinPitch < 1e-6f ? 0f : MathF.Atan2(-x, -z);
        return new Vector3Data(RadToDeg(pitch), RadToDeg(yaw), 0f);
    }

    private static Vector3Data Transform(float qx, float qy, float qz, float qw, float vx, float vy, float vz)
    {
        float x2 = qx + qx;
        float y2 = qy + qy;
        float z2 = qz + qz;
        float wx2 = qw * x2;
        float wy2 = qw * y2;
        float wz2 = qw * z2;
        float xx2 = qx * x2;
        float xy2 = qx * y2;
        float xz2 = qx * z2;
        float yy2 = qy * y2;
        float yz2 = qy * z2;
        float zz2 = qz * z2;
        return new Vector3Data(
            (vx * (1f - yy2 - zz2)) + (vy * (xy2 - wz2)) + (vz * (xz2 + wy2)),
            (vx * (xy2 + wz2)) + (vy * (1f - xx2 - zz2)) + (vz * (yz2 - wx2)),
            (vx * (xz2 - wy2)) + (vy * (yz2 + wx2)) + (vz * (1f - xx2 - yy2)));
    }

    private static float DegToRad(float degrees) => degrees * (MathF.PI / 180f);

    private static float RadToDeg(float radians) => radians * (180f / MathF.PI);
}
