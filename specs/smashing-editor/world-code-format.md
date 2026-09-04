# World code format

SmashingEditor's save target is a **C# source file** inside the consuming game's own **class library** (by convention `GameName.World`). One project holds any number of world files plus a types file. The editor opens the `.csproj` as a session, edits one world file at a time, and writes that file back in place.

Feasibility, performance, and round-trip fidelity were measured before adopting this: see [spikes/roslyn-aot.md](./spikes/roslyn-aot.md).

## Why code instead of data

| Benefit | Consequence |
|---------|-------------|
| The game references **nothing** — no `SmashingEditor.Core`, no JSON parsing, no file IO at startup | World data is compiled in, so it cannot drift from the code that uses it |
| Asset names, object kinds, and tags are checked by the C# compiler | A typo fails the build instead of failing in front of a player |
| World data diffs and merges as source in code review | Editor writes must preserve formatting, or every save becomes an unreadable diff |

The cost is accepted deliberately: the editor grows by roughly 11.5 MB (Roslyn), and the file is only *editable* while it stays declarative.

## The declarative subset

The editor owns two members, located by name, and treats everything else in the file as untouchable:

- `Settings` — a single object initializer.
- `Objects` — a collection expression of object initializers.

```csharp
// The Objects list below is maintained by SmashingEditor. Keep it declarative: literal values only.
// Comments and formatting outside the edited members are preserved across saves.
namespace SuperSmasher.World;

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
            Main = true,
        },
        new WorldObject
        {
            Id = "sun",
            Kind = WorldObjectKind.Light,
            Position = new Vector3(0f, 4f, 0f),
            Color = new Vector3(1f, 0.95f, 0.85f),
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
    ];
}
```

Property initializers are used rather than constructor arguments because they are order-independent, self-describing, and readable in a diff.

### What the editor accepts

| Element | Accepted form |
|---------|---------------|
| Object entry | Object creation with an initializer of `Name = value` assignments |
| `Id`, `Asset` | String literal |
| `Parent` | Optional string literal, id of another object. Omit = scene root. Transform is local to the parent. |
| `Kind` | Member access on the kind enum, e.g. `WorldObjectKind.Mesh`, `WorldObjectKind.Camera`, or `WorldObjectKind.Light` |
| `Shape` | Optional `WorldMeshShape.Sphere` (omit = cube). Scaffolded types include `WorldMeshShape`. |
| `Filter` | Optional `WorldTextureFilter.Linear` (omit = point). Scaffolded types include `WorldTextureFilter`. Sprites honour it in preview; meshes ignore it. |
| `Effect` | Optional string literal, asset-root id of a compiled effect (`effects/tint`). Omit = `BasicEffect`. |
| `Maps` | Optional collection of `new WorldEffectMap { Parameter = "MaskTexture", Asset = "decals/poster" }`. |
| `Params` | Optional collection of `new WorldEffectParam { Name = "TintColor", Value = [1.15f, 0.95f, 0.75f] }`. |
| `Position`, `Rotation`, `Scale` | `new Vector3(x, y, z)` with three numeric literals, optionally negated. Camera rotation is Euler degrees (pitch/yaw/roll); identity looks along −Z and is always written. |
| `Target` | Legacy camera look-at. Still read; omitted Rotation is migrated from it. New saves drop it. |
| `FovDegrees` | Camera vertical FOV. Omit = 45. |
| `Main` | `true` on the scene's Main Camera. Exactly one camera should have this. |
| `LightKind` | Optional `WorldLightKind.Point` / `Spot` (omit = directional). |
| `Color`, `Intensity` | Light colour (linear 0–1) and intensity. Omit = white / 1. |
| `Range` | Point/spot range. Omit = 10. |
| `InnerConeDegrees`, `OuterConeDegrees` | Spot cone. Omit = 20 / 30. |
| `ShadowType` | Optional `WorldShadowType.None` / `Hard` (omit = Soft). |
| `ShadowColor` | Umbra tint. Omit = black. |
| `ShadowStrength` | 0–1. Omit = 1. |
| `ShadowResolution` | Requested atlas tile (1024 / 2048 / 4096 / 8192). Omit = 4096. Capped by Settings atlas size. |
| `ShadowBias`, `ShadowNormalBias`, `ShadowNearPlane` | Per-light bias / near. Omit = 0.001 / 0.04 / 0.2. |
| `Layer` | Integer literal |
| `Visible`, `Billboard` | `true` / `false` |
| `Tags` | Collection expression of string literals, e.g. `["solid", "breakable"]` |
| `Settings.GroundY` | Numeric literal |
| `Settings.Camera` | Optional `new CameraSettings { Position = new Vector3(...), Target = new Vector3(...), FovDegrees = n }` |
| `Settings.Lights` | Legacy. Still read and promoted into light objects; new files omit it. |

Omitted properties take their default. The editor writes only values that differ from the default, except `Id`, `Kind`, and `Position`, which are always written so every entry is identifiable at a glance.

### What the editor refuses

Anything that is not a literal: constants, arithmetic, method calls, loops, conditionals, or objects added outside the `Objects` member. A world built by a `for` loop parses as valid C# but its positions cannot be shown or edited, so opening it must fail with a message naming the file, the line, and the construct — never with a partial or silently emptied scene.

This is the honest boundary of the approach: the edited members hold data, and logic belongs in game code that consumes them.

## Preservation rules

A save must change only what the author changed in the editor:

1. Usings, namespace, type declarations, attributes, and every member other than `Settings` and `Objects` are byte-identical afterwards.
2. Comments and blank lines inside the edited members survive, including comments attached to individual entries.
3. Unchanged entries are left byte-identical rather than re-serialized.
4. New entries adopt the indentation of their siblings. Whole-file reformatting is forbidden, because the editor does not own that file's style.
5. Writes are atomic — write a temporary file, then move it into place — because the target is a source file the author may have unsaved work in.

After writing, the editor re-parses its own output and compares it to the in-memory scene. A mismatch is reported as a save failure, since a silently corrupted source file is the worst outcome this design can produce.

## Type ownership

The game owns the types; the editor only reads and writes the *shape*. A world project therefore contains a small hand-owned types file:

```csharp
namespace SuperSmasher.World;

public enum WorldObjectKind { Mesh, Sprite, Camera, Light }

public enum WorldTextureFilter { Point, Linear }

public enum WorldLightKind { Directional, Point, Spot }

public enum WorldShadowType { None, Hard, Soft }

public sealed class WorldSettings
{
    public float GroundY { get; init; }
    public CameraSettings? Camera { get; init; }
    public WorldLight[] Lights { get; init; } = [];
}

public sealed class CameraSettings
{
    public Vector3 Position { get; init; }
    public Vector3 Target { get; init; }
    public float FovDegrees { get; init; } = 45f;
}

public sealed class WorldLight
{
    public required string Id { get; init; }
    public WorldLightKind Kind { get; init; }
    public bool Enabled { get; init; } = true;
    public Vector3 Color { get; init; } = Vector3.One;
    public float Intensity { get; init; } = 1f;
    public Vector3 Direction { get; init; } = new(0f, -1f, 0f);
    public Vector3 Position { get; init; }
    public float Range { get; init; } = 10f;
    public float InnerConeDegrees { get; init; } = 20f;
    public float OuterConeDegrees { get; init; } = 30f;
}

public sealed class WorldEffectMap
{
    public required string Parameter { get; init; }
    public string Asset { get; init; } = string.Empty;
}

public sealed class WorldEffectParam
{
    public required string Name { get; init; }
    public float[] Value { get; init; } = [];
}

public sealed class WorldObject
{
    public required string Id { get; init; }
    public WorldObjectKind Kind { get; init; }
    public string Asset { get; init; } = string.Empty;
    public string Parent { get; init; } = string.Empty;
    public Vector3 Position { get; init; }
    public Vector3 Rotation { get; init; }
    public Vector3 Scale { get; init; } = Vector3.One;
    public int Layer { get; init; }
    public bool Visible { get; init; } = true;
    public bool Billboard { get; init; }
    public WorldTextureFilter Filter { get; init; }
    public string Effect { get; init; } = string.Empty;
    public WorldEffectMap[] Maps { get; init; } = [];
    public WorldEffectParam[] Params { get; init; } = [];
    public Vector3 Target { get; init; }
    public float FovDegrees { get; init; } = 45f;
    public bool Main { get; init; }
    public WorldLightKind LightKind { get; init; }
    public Vector3 Color { get; init; } = Vector3.One;
    public float Intensity { get; init; } = 1f;
    public float Range { get; init; } = 10f;
    public float InnerConeDegrees { get; init; } = 20f;
    public float OuterConeDegrees { get; init; } = 30f;
    public WorldShadowType ShadowType { get; init; } = WorldShadowType.Soft;
    public Vector3 ShadowColor { get; init; }
    public float ShadowStrength { get; init; } = 1f;
    public int ShadowResolution { get; init; } = 4096;
    public float ShadowBias { get; init; } = 0.001f;
    public float ShadowNormalBias { get; init; } = 0.04f;
    public float ShadowNearPlane { get; init; } = 0.2f;
    public string[] Tags { get; init; } = [];
}
```

The editor scaffolds this file once when creating a new world and never touches it again. The game is free to add members, methods, or interfaces to these types; the editor only requires that the property names it writes exist. `Vector3` is whatever the file has in scope — `Microsoft.Xna.Framework.Vector3` for a MonoGame consumer.

Type names are read from the file being opened, so a project may rename `WorldObject` or the kind enum. For new files the names above are the defaults.

A world project contains these types and its world files. `Asset` stays an opaque string that the consuming game resolves through its own content pipeline. The editor does **not** put `Content.mgcb` or art into the class library: on **File → New** / **Save As** (new project) it writes a sibling `editor.profile.json` and an `assets/` folder (copied from `Library/`) that are not compile items. Preview of real art is [asset-preview.md](./asset-preview.md) and does not change this format. Save still rewrites only `Settings` and `Objects`.

The editor identifies world files from the opened `.csproj`: `Compile` items whose metadata `<Category>Scene</Category>` is set. `EnableDefaultCompileItems` is false so only listed files compile — `WorldTypes.cs` is included without that category and is never opened as a world. Nested folders with their own `.csproj` are irrelevant because they are not in this project's `Compile` list. World files carry no format header.

`new` scaffolds the library as a folder you can drop into a game repo: `{Name}.csproj`, `WorldTypes.cs`, a first `World.cs`, `editor.profile.json`, `assets/` copied from `Library/`, and a nested `Runtime/` project with MonoGame playback helpers (transforms, lights, placeholders). The runtime csproj is not a Scene compile; the game references it from the client. Adding either csproj to a parent `.sln` is left to the game author. Save of an existing project writes those runtime files only if they are missing, so a custom asset map is kept.

## Relationship to `SmashingEditor.Core`

Core's `SceneData` remains the editor's **in-memory** model. The world file is parsed into `SceneData` and written back from it, so scene editing, validation, and rendering are unaffected by the change of storage format.

`SceneSerializer` and the JSON format stay in Core as an interchange and debugging format, and for games that prefer loading data at runtime. Core keeps zero dependencies: **Roslyn lives only in `SmashingEditor.WorldCode`**, which the app references and consumers never do.

## Versioning

There is no format version header. A file is accepted when it fits the declarative subset and refused when it does not (computed values, missing `Objects`, unparseable C#, and so on). Old files that relied on a comment marker are not supported.
