using System.Text.Json.Serialization;

namespace SmashingEditor.Core.Scenes;

[JsonConverter(typeof(JsonStringEnumConverter<SceneLightKind>))]
public enum SceneLightKind
{
    [JsonStringEnumMemberName("directional")]
    Directional,

    [JsonStringEnumMemberName("point")]
    Point,

    [JsonStringEnumMemberName("spot")]
    Spot
}
