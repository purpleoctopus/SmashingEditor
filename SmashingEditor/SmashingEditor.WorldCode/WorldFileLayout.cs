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
    public const string SettingsMemberName = "Settings";
    public const string ObjectsMemberName = "Objects";

    public required string ObjectTypeName { get; init; }

    public required string KindEnumName { get; init; }

    public string MeshShapeEnumName { get; init; } = DefaultMeshShapeEnumName;

    public string FilterEnumName { get; init; } = DefaultFilterEnumName;

    public required string SettingsTypeName { get; init; }

    public required string VectorTypeName { get; init; }

    public string CameraTypeName { get; init; } = DefaultCameraTypeName;

    public required string ClassName { get; init; }

    public required string NamespaceName { get; init; }

    public required string NewLine { get; init; }
}
