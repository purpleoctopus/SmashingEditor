using System.Text.Json.Serialization;

namespace SmashingEditor.Assets;

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(ProjectProfile))]
[JsonSerializable(typeof(PipelineMapping))]
[JsonSerializable(typeof(GltfDocument))]
internal sealed partial class AssetJsonContext : JsonSerializerContext;
