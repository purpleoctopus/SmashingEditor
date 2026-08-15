using System.Text.Json;
using System.Text.Json.Serialization;

namespace SmashingEditor.Core.Scenes;

/// <summary>
/// Source-generated serialization metadata. This is the only serialization entry point in Core:
/// reflection-based <see cref="JsonSerializer"/> overloads are trimmed away under Native AOT.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(SceneData))]
[JsonSerializable(typeof(AssetManifestEntry[]))]
[JsonSerializable(typeof(string[]))]
internal sealed partial class SceneJsonContext : JsonSerializerContext;
