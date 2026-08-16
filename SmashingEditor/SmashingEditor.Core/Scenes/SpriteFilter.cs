using System.Text.Json.Serialization;

namespace SmashingEditor.Core.Scenes;

/// <summary>
/// Texture sampling for sprite preview. Omitted from JSON when <see cref="Point"/> so existing
/// scenes stay sharp. Meshes ignore this and keep linear filtering.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<SpriteFilter>))]
public enum SpriteFilter
{
    [JsonStringEnumMemberName("point")]
    Point = 0,

    [JsonStringEnumMemberName("linear")]
    Linear = 1
}
