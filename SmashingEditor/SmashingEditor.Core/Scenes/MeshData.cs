namespace SmashingEditor.Core.Scenes;

/// <summary>
/// Mesh renderer. Primitive cube/sphere when <see cref="SceneObject.Asset"/> is empty;
/// imported model when an asset is assigned.
/// </summary>
public sealed class MeshData : Component
{
    public override MeshData Clone() => new() { Enabled = Enabled };
}
