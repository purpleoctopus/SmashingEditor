// The Objects list below is maintained by SmashingEditor. Keep it declarative: literal values only.
// Comments and formatting outside the edited members are preserved across saves.
using System.Numerics;

namespace SmashingEditor.SampleWorld;

public static class DemoWorld
{
    public static WorldSettings Settings { get; } = new()
    {
        GroundY = 0f,
    };

    public static WorldObject[] Objects { get; } =
    [
        // The crate the player spawns behind.
        new WorldObject
        {
            Id = "crate_01",
            Kind = WorldObjectKind.Mesh,
            Asset = "props/crate",
            Position = new Vector3(2f, 0f, -3f),
            Scale = new Vector3(1.5f, 1f, 1f),
            Tags = ["solid"],
        },
        new WorldObject
        {
            Id = "poster_01",
            Kind = WorldObjectKind.Sprite,
            Asset = "decals/poster",
            Position = new Vector3(-1.5f, 0f, 4.25f),
            Layer = 2,
            Billboard = true,
        },
    ];
}
