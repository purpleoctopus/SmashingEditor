namespace SmashingEditor.World;

[Flags]
public enum WorldDirty
{
    None = 0,
    Transform = 1,
    Light = 2,
    Camera = 4,
}
