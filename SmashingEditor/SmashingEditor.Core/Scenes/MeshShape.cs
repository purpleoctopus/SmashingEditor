using System.Text.Json.Serialization;

namespace SmashingEditor.Core.Scenes;

/// <summary>
/// Placeholder mesh geometry. Omitted from JSON when <see cref="Cube"/> so existing scenes stay
/// unchanged. Imported models (E9) ignore this and use <see cref="SceneObject.Asset"/>.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<MeshShape>))]
public enum MeshShape
{
    [JsonStringEnumMemberName("cube")]
    Cube = 0,

    [JsonStringEnumMemberName("sphere")]
    Sphere = 1
}
