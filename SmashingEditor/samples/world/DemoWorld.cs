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
        new WorldObject
        {
            Id = "main",
            Kind = WorldObjectKind.Camera,
            Position = new Vector3(0f, 5f, 10f),
            Rotation = new Vector3(-26.565051f, 0f, 0f),
            Main = true,
        },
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
        new WorldObject
        {
            Id = "sun",
            Kind = WorldObjectKind.Light,
            Position = new Vector3(0f, 4f, 0f),
            Rotation = new Vector3(21.955f, 60.25512f, 0f),
            Color = new Vector3(1f, 0.95f, 0.85f),
        },
        new WorldObject
        {
            Id = "lamp",
            Kind = WorldObjectKind.Light,
            LightKind = WorldLightKind.Point,
            Position = new Vector3(2f, 2.2f, -3f),
            Color = new Vector3(1f, 0.7f, 0.35f),
            Intensity = 1.4f,
            Range = 8f,
        },
        new WorldObject
        {
            Id = "spot",
            Kind = WorldObjectKind.Light,
            LightKind = WorldLightKind.Spot,
            Position = new Vector3(-1.5f, 3f, 2f),
            Rotation = new Vector3(20.846266f, -156.80141f, 0f),
            Color = new Vector3(0.55f, 0.75f, 1f),
            Intensity = 1.2f,
            Range = 12f,
            InnerConeDegrees = 18f,
            OuterConeDegrees = 32f,
        },
    ];
}
