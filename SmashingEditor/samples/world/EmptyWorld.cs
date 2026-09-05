// The Objects list below is maintained by SmashingEditor. Keep it declarative: literal values only.
// Comments and formatting outside the edited members are preserved across saves.
using System.Numerics;
using SmashingEditor.World;

namespace SmashingEditor.SampleWorld;

public static class EmptyWorld
{
    public static WorldSettings Settings { get; } = new()
    {
        GroundY = 0f,
    };

    public static WorldObject[] Objects { get; } =
    [
        new WorldObject
        {
            Id = "main",
            HasCamera = true,
            Position = new Vector3(0f, 5f, 10f),
            Main = true,
        },
    ];
}
