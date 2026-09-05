# World code format

SmashingEditor's save target is a **C# source file** inside the consuming game's own **class library** (by convention `GameName.World`). One project holds any number of world files plus a types file. The editor opens the `.csproj` as a session, edits one world file at a time, and writes that file back in place.

Feasibility, performance, and round-trip fidelity were measured before adopting this: see [spikes/roslyn-aot.md](./spikes/roslyn-aot.md).

## Why code instead of data

| Benefit | Consequence |
|---------|-------------|
| The game references **`SmashingEditor.World.dll`** (types) and the client **`SmashingEditor.World.Runtime.dll`** (playback). No `SmashingEditor.Core`, no Roslyn, no JSON parsing, no file IO at startup | World data is compiled in, so it cannot drift from the code that uses it |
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
using System.Numerics;
using SmashingEditor.World;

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
            HasCamera = true,
            Position = new Vector3(0f, 5f, 10f),
            Main = true,
        },
        new WorldObject
        {
            Id = "sun",
            HasLight = true,
            Position = new Vector3(0f, 4f, 0f),
            Color = new Vector3(1f, 0.95f, 0.85f),
        },
        // The crate the player spawns behind.
        new WorldObject
        {
            Id = "crate_01",
            HasMesh = true,
            Asset = "props/crate",
            Position = new Vector3(2f, 0.5f, -3f),
            Scale = new Vector3(1.5f, 1f, 1f),
            Tags = ["solid"],
        },
        new WorldObject
        {
            Id = "poster_01",
            HasSprite = true,
            Asset = "decals/poster",
            Position = new Vector3(-1.5f, 0.5f, 4.25f),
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
| `HasMesh` | `true` when a mesh component is present. Omit false. |
| `HasSprite` | `true` when a sprite component is present. Omit false. |
| `Kind` | Legacy object type. Still read (`WorldObjectKind.Mesh` / `Sprite` / `Camera` / `Light`); new writes omit it. |
| `Shape` | Optional `WorldMeshShape.Sphere` (omit = cube). Scaffolded types include `WorldMeshShape`. |
| `Filter` | Optional `WorldTextureFilter.Linear` (omit = point). Scaffolded types include `WorldTextureFilter`. Sprites honour it in preview; meshes ignore it. |
| `Effect` | Optional string literal, asset-root id of a compiled effect (`effects/tint`). Omit = `BasicEffect`. |
| `Maps` | Optional collection of `new WorldEffectMap { Parameter = "MaskTexture", Asset = "decals/poster" }`. |
| `Params` | Optional collection of `new WorldEffectParam { Name = "TintColor", Value = [1.15f, 0.95f, 0.75f] }`. |
| `Position`, `Rotation`, `Scale` | `new Vector3(x, y, z)` with three numeric literals, optionally negated. Camera rotation is Euler degrees (pitch/yaw/roll); identity looks along −Z and is always written. |
| `Target` | Legacy camera look-at. Still read; omitted Rotation is migrated from it. New saves drop it. |
| `FovDegrees` | Camera vertical FOV. Omit = 45. |
| `Main` | `true` on the scene's Main Camera. Exactly one camera should have this. |
| `HasCamera` | `true` when a camera component is present. Omit false. |
| `CameraEnabled` | Camera component on/off. Omit = true. |
| `HasLight` | `true` when a light component is present. Omit false. |
| `LightEnabled` | Light component on/off. Omit = true. |
| `HasCollider` | `true` when a 3D collider is present. Omit false. |
| `ColliderEnabled` | Collider on/off. Omit = true. |
| `ColliderKind` | Optional `WorldColliderKind.Sphere` (omit = box). |
| `ColliderCenter` | Local offset. Omit = zero. |
| `ColliderSize` | Box full size. Omit = `(1, 1, 1)`. |
| `ColliderRadius` | Sphere radius. Omit = 0.5. |
| `ColliderIsTrigger` | `true` for trigger overlaps (`OnTrigger*` instead of `OnCollision*`). Omit false. |
| `HasCollider2D` | `true` when a 2D collider is present. Omit false. XZ ground plane; Y on center/size is ignored. |
| `Collider2DEnabled` | Collider 2D on/off. Omit = true. |
| `Collider2DKind` | Optional `WorldCollider2DKind.Circle` (omit = box). |
| `Collider2DCenter` | Local offset. Omit = zero. |
| `Collider2DSize` | Box size (X/Z). Omit = `(1, 1, 1)`. |
| `Collider2DRadius` | Circle radius. Omit = 0.5. |
| `Collider2DIsTrigger` | Same as `ColliderIsTrigger` for 2D. Omit false. |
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
| `Visible`, `Billboard` | `true` / `false`. `Visible` is object active. |
| `RendererEnabled` | Mesh/sprite component on/off. Omit = true. |
| `Tags` | Collection expression of string literals, e.g. `["solid", "breakable"]` |
| `Settings.GroundY` | Numeric literal |
| `Settings.Camera` | Optional `new CameraSettings { Position = new Vector3(...), Target = new Vector3(...), FovDegrees = n }` |
| `Settings.Lights` | Legacy. Still read and promoted into light objects; new files omit it. |

Omitted properties take their default. The editor writes only values that differ from the default, except `Id` and `Position`, plus `HasMesh` / `HasSprite` / `HasCamera` / `HasLight` / `HasCollider` / `HasCollider2D` when those components are present.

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

World data types live in **`SmashingEditor.World`**, a shared class library with no MonoGame dependency. Authored world files `using SmashingEditor.World;` and compile against `SmashingEditor.World.dll`. Playback (`WorldRenderer`, lights, shadows) lives in **`SmashingEditor.World.Runtime`**, which the game client references as a second DLL.

`WorldObject` has a `List<Component> Components` (`TransformComponent`, `MeshComponent`, `SpriteComponent`, `LightComponent`, `CameraComponent`, `ColliderComponent`, `Collider2DComponent`) plus `GetComponent<T>()`. Component properties are mutable. Setters mark dirty flags (`WorldDirty.Transform` / `Light` / `Camera`). `WorldPlayback.Sync` (called each game frame) rebuilds only stale spawn matrices, packed lights, and the camera, then runs overlap tests for colliders. Mesh/sprite draw state is read live and does not force a rebuild. `ColliderComponent.CollidingObjects()` / `OnCollisionEnter` (and Trigger variants) are runtime-only; world files cannot store delegates. 3D and 2D colliders never overlap each other. 2D uses the XZ ground plane. Legacy object-level flags (`Kind`, `HasMesh`, `HasLight`, `HasCollider`, `Asset`, `LightKind`, `Position`, …) still compile: first `GetComponent` hydrates them into the component list so later mutations stick. The editor currently writes the flag form (`HasMesh`, `HasLight`, `HasCollider`, `Position`, …); world files may also author `Components = [ new ColliderComponent { … } ]` by hand.

`Vector3` on world data is `System.Numerics.Vector3`. Runtime converts to MonoGame `Vector3` at the playback boundary.

The editor never rewrites the shared assemblies. Type names in a world file are still read from the file being opened, so a project may rename `WorldObject` in source; new files use the names from `SmashingEditor.World`.

A world project contains scene files only. `Asset` stays an opaque string that the consuming game resolves through its own content pipeline (`SmashingEditor.World.Runtime.WorldAssets` calls `Content.Load`). The editor does **not** put `Content.mgcb` or art into the class library: on **File → New** / **Save As** (new project) it writes a sibling `editor.profile.json` and an `assets/` folder (copied from `Library/`) that are not compile items. Preview of real art is [asset-preview.md](./asset-preview.md) and does not change this format. Save still rewrites only `Settings` and `Objects`.

The editor identifies world files from the opened `.csproj`: `Compile` items whose metadata `<Category>Scene</Category>` is set. `EnableDefaultCompileItems` is false so only listed files compile. Nested folders with their own `.csproj` are irrelevant because they are not in this project's `Compile` list. World files carry no format header.

`new` scaffolds the library as a folder you can drop into a game repo: `{Name}.csproj` (HintPath to `lib/SmashingEditor.World.dll`), a first `World.cs`, `editor.profile.json`, `assets/` copied from `Library/`, and copies of `SmashingEditor.World.dll` plus `SmashingEditor.World.Runtime.dll` into `lib/`. The game client references those DLLs by HintPath. SuperSmasher vendors the same pair under `SuperSmasher.World/lib/` so a clone of the game repo builds without the editor source. Adding the world csproj to a parent `.sln` is left to the game author. Save of an existing project refreshes those DLLs from the editor output.

## Relationship to `SmashingEditor.Core`

Core's `SceneData` remains the editor's **in-memory** model. The world file is parsed into `SceneData` and written back from it, so scene editing, validation, and rendering are unaffected by the change of storage format.

`SceneSerializer` and the JSON format stay in Core as an interchange and debugging format, and for games that prefer loading data at runtime. Core keeps zero dependencies: **Roslyn lives only in `SmashingEditor.WorldCode`**, which the app references and consumers never do. Consumers reference `SmashingEditor.World` / `SmashingEditor.World.Runtime`, not Core or WorldCode.

## Versioning

There is no format version header. A file is accepted when it fits the declarative subset and refused when it does not (computed values, missing `Objects`, unparseable C#, and so on). Old files that relied on a comment marker are not supported.
