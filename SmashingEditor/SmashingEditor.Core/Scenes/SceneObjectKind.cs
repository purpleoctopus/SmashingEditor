using System.Text.Json.Serialization;

namespace SmashingEditor.Core.Scenes;

/// <summary>
/// Kinds of object a scene can contain. Serialized as lower-case strings via the generic
/// <see cref="JsonStringEnumConverter{TEnum}"/>, which is the Native AOT safe variant.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<SceneObjectKind>))]
public enum SceneObjectKind
{
    [JsonStringEnumMemberName("mesh")]
    Mesh = 0,

    [JsonStringEnumMemberName("sprite")]
    Sprite = 1,

    [JsonStringEnumMemberName("camera")]
    Camera = 2,

    [JsonStringEnumMemberName("light")]
    Light = 3
}
