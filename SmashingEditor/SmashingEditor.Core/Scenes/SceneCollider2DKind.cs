using System.Text.Json.Serialization;

namespace SmashingEditor.Core.Scenes;

[JsonConverter(typeof(JsonStringEnumConverter<SceneCollider2DKind>))]
public enum SceneCollider2DKind
{
    [JsonStringEnumMemberName("box")]
    Box,

    [JsonStringEnumMemberName("circle")]
    Circle
}
