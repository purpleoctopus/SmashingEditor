using System.Text.Json.Serialization;

namespace SmashingEditor.App;

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(EditorSettings))]
internal sealed partial class EditorJsonContext : JsonSerializerContext;
