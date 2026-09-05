namespace SmashingEditor.WorldCode;

/// <summary>
/// Names and conventions discovered from an opened world file. Saving writes this shape back
/// rather than guessing defaults.
/// </summary>
public sealed class WorldFileLayout
{
    public const string DefaultObjectTypeName = "WorldObject";
    public const string DefaultKindEnumName = "WorldObjectKind";
    public const string DefaultMeshShapeEnumName = "WorldMeshShape";
    public const string DefaultFilterEnumName = "WorldTextureFilter";
    public const string DefaultSettingsTypeName = "WorldSettings";
    public const string DefaultVectorTypeName = "Vector3";
    public const string DefaultCameraTypeName = "CameraSettings";
    public const string DefaultLightTypeName = "WorldLight";
    public const string DefaultLightKindEnumName = "WorldLightKind";
    public const string DefaultShadowTypeEnumName = "WorldShadowType";
    public const string DefaultColliderKindEnumName = "WorldColliderKind";
    public const string DefaultCollider2DKindEnumName = "WorldCollider2DKind";
    public const string DefaultEffectMapTypeName = "WorldEffectMap";
    public const string DefaultEffectParamTypeName = "WorldEffectParam";
    public const string SettingsMemberName = "Settings";
    public const string ObjectsMemberName = "Objects";

    public required string ObjectTypeName { get; init; }

    public required string KindEnumName { get; init; }

    public string MeshShapeEnumName { get; init; } = DefaultMeshShapeEnumName;

    public string FilterEnumName { get; init; } = DefaultFilterEnumName;

    public required string SettingsTypeName { get; init; }

    public required string VectorTypeName { get; init; }

    public string CameraTypeName { get; init; } = DefaultCameraTypeName;

    public string LightTypeName { get; init; } = DefaultLightTypeName;

    public string LightKindEnumName { get; init; } = DefaultLightKindEnumName;

    public string ShadowTypeEnumName { get; init; } = DefaultShadowTypeEnumName;

    public string ColliderKindEnumName { get; init; } = DefaultColliderKindEnumName;

    public string Collider2DKindEnumName { get; init; } = DefaultCollider2DKindEnumName;

    public string EffectMapTypeName { get; init; } = DefaultEffectMapTypeName;

    public string EffectParamTypeName { get; init; } = DefaultEffectParamTypeName;

    public required string ClassName { get; set; }

    public required string NamespaceName { get; init; }

    public required string NewLine { get; init; }
}
