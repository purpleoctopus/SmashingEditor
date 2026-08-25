namespace SmashingEditor.Assets;

public enum EffectParamKind
{
    Float,
    Vector2,
    Vector3,
    Vector4,
    Bool,
    Texture
}

public sealed class EffectParamInfo
{
    public required string Name { get; init; }

    public required EffectParamKind Kind { get; init; }

    public float[] Defaults { get; init; } = [];
}
