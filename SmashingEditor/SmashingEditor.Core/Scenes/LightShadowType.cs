using System.Text.Json.Serialization;

namespace SmashingEditor.Core.Scenes;

[JsonConverter(typeof(JsonStringEnumConverter<LightShadowType>))]
public enum LightShadowType
{
    [JsonStringEnumMemberName("none")]
    None,

    [JsonStringEnumMemberName("hard")]
    Hard,

    [JsonStringEnumMemberName("soft")]
    Soft
}
