namespace SmashingEditor.Assets;

/// <summary>Maps an extension to MGCB importer/processor. Profile entries override defaults.</summary>
public sealed class PipelineMapping
{
    public string Extension { get; set; } = string.Empty;

    public string? Importer { get; set; }

    public string? Processor { get; set; }
}
