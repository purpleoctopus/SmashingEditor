using System.Text.Json.Serialization;

namespace SmashingEditor.Core.Scenes;

[JsonConverter(typeof(JsonStringEnumConverter<SceneColliderKind>))]
public enum SceneColliderKind
{
    [JsonStringEnumMemberName("box")]
    Box,

    [JsonStringEnumMemberName("sphere")]
    Sphere
}
