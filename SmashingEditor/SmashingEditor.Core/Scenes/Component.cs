namespace SmashingEditor.Core.Scenes;

/// <summary>
/// One authored piece on a <see cref="SceneObject"/>. Objects hold a list of these;
/// they have no type of their own. <see cref="Enabled"/> is this component; object
/// active is <see cref="RenderData.Visible"/>. Transform is not a component.
/// </summary>
public abstract class Component
{
    /// <summary>Component on/off. Object visibility is <see cref="RenderData.Visible"/>.</summary>
    public bool Enabled { get; set; } = true;

    public abstract Component Clone();
}
