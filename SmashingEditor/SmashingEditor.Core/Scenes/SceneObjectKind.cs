using System.Text.Json.Serialization;

namespace SmashingEditor.Core.Scenes;

/// <summary>
/// Legacy object-type tag from older JSON/world files. New scenes omit it: components are
/// <see cref="MeshData"/>, <see cref="SpriteData"/>, <see cref="LightData"/>, and
/// <see cref="CameraData"/>. Kept so old files still deserialize.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<SceneObjectKind>))]
public enum SceneObjectKind
{
    [JsonStringEnumMemberName("none")]
    None = 0,

    [JsonStringEnumMemberName("mesh")]
    Mesh = 1,

    [JsonStringEnumMemberName("sprite")]
    Sprite = 2,

    [JsonStringEnumMemberName("camera")]
    Camera = 3,

    [JsonStringEnumMemberName("light")]
    Light = 4
}
