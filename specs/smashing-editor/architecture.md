# Architecture — SmashingEditor

## Standalone solution (`SmashingEditor/`)

```
SmashingEditor/
├── SmashingEditor.sln
├── Directory.Build.props           # Shared net10.0 + AOT properties
├── README.md                       # How to build/run/publish the editor
├── samples/
│   └── empty.scene.json
├── SmashingEditor.Core/            # net10.0 class library, IsAotCompatible, zero dependencies
│   ├── Scenes/
│   │   ├── SceneData.cs
│   │   ├── SceneObject.cs
│   │   ├── SceneHierarchy.cs      # Parent-id graph (cycles, descendants)
│   │   ├── SceneJsonContext.cs     # Source-generated JsonSerializerContext
│   │   ├── SceneSerializer.cs
│   │   └── SceneValidator.cs
│   └── SmashingEditor.Core.csproj
├── SmashingEditor.World/           # Shared world types (WorldObject, components). No MonoGame.
├── SmashingEditor.World.Runtime/   # MonoGame playback; game client references the DLL
├── SmashingEditor.WorldCode/       # net10.0 class library; the ONLY project using Roslyn
│   ├── WorldCodeReader.cs          # C# world file  -> SceneData
│   ├── WorldCodeWriter.cs          # SceneData      -> edits applied in place
│   ├── WorldFileLayout.cs          # Type names and member nodes discovered per file
│   ├── WorldProject.cs             # World session; lists Scene Compile items from the csproj
│   ├── WorldScaffolder.cs          # Class library + types + first world file
│   └── SmashingEditor.WorldCode.csproj
├── SmashingEditor.Assets/          # net10.0 class library; MonoGame + asset loaders (E8/E9)
│   ├── ProjectProfile.cs           # Asset roots, extensions, pixels-per-unit
│   ├── ProjectProfileStore.cs      # Load existing profile; WriteScaffold on File → New
│   ├── AssetResolver.cs            # Opaque asset string -> file on disk
│   ├── TextureLoader.cs            # PNG/JPEG via Texture2D.FromStream
│   ├── GltfModelLoader.cs          # Minimal glTF 2.0 / GLB reader
│   ├── ObjModelLoader.cs           # Wavefront OBJ (incl. MagicaVoxel vertex colours)
│   ├── ContentProjectFile.cs       # Content.mgcb read/append (E9)
│   ├── AssetStager.cs              # Copy-or-reuse under assetRoot
│   ├── AssetBrowser.cs             # List/create under assetRoot (E10)
│   └── SmashingEditor.Assets.csproj
└── SmashingEditor.App/             # net10.0 MonoGame DesktopGL WinExe, JIT (no PublishAot)
    ├── EditorGame.cs
    ├── Viewport/                   # Camera, grid, picking
    ├── Editing/                    # Selection, persistence, in-memory scene
    ├── Ui/                         # Menu bar, inspector, Assets panel, docking
    ├── Content/                    # Editor-only visuals (grid, placeholders)
    └── SmashingEditor.App.csproj
```

Namespaces: `SmashingEditor.Core.*`, `SmashingEditor.*` (app). No `SuperSmasher` identifiers inside this tree.

## Target framework & AOT

Every project targets **`net10.0`**. `Directory.Build.props` centralizes framework and analyzer settings. Libraries keep `IsAotCompatible`; **`SmashingEditor.App` sets `IsAotCompatible` to false** and does not set `PublishAot`.

Full rules live in [aot-constraints.md](./aot-constraints.md): Core and games stay Native AOT; the editor is JIT so it can host ImGui.NET and native cimgui.

## Dependencies

```
SmashingEditor.App       ──►  SmashingEditor.WorldCode  ──►  SmashingEditor.Core
SmashingEditor.App       ──►  SmashingEditor.World.Runtime  ──►  SmashingEditor.World
SmashingEditor.App       ──►  SmashingEditor.Assets     ──►  SmashingEditor.Core
SmashingEditor.App       ──►  SmashingEditor.Core
SmashingEditor.WorldCode ──►  Microsoft.CodeAnalysis.CSharp
SmashingEditor.World.Runtime ──►  MonoGame.Framework.DesktopGL
SmashingEditor.Assets    ──►  MonoGame.Framework.DesktopGL + hand-written glTF/OBJ readers
SmashingEditor.Core      ──►  (BCL only)
SmashingEditor.World     ──►  (BCL + System.Numerics)
```

Heavy or risky dependencies are each confined to one project: Roslyn to `WorldCode`, MonoGame and asset loaders to `Assets` and `World.Runtime`. Core stays dependency-free. World data types are shared:

```
SuperSmasher.World    ──►  SmashingEditor.World.dll
SuperSmasher.Client   ──►  SmashingEditor.World.Runtime.dll  ──►  SmashingEditor.World.dll
FutureGame.Client     ──►  SmashingEditor.Core               # only if it prefers loading .scene.json
```

The editor never references a consumer project. It reads and writes a consumer's *source file* by path, which is not a build-time dependency on the game. The same holds for assets: the editor loads a game's source art and may append entries to its `Content.mgcb`, both by configured path — coupling to a file format, never to a game assembly ([asset-pipeline-integration.md](./asset-pipeline-integration.md)).

## Extraction path

To use SmashingEditor with another repo later:

1. Copy or submodule the `SmashingEditor/` folder (or publish `SmashingEditor.Core` as NuGet).
2. Add a `GameName.World` class library (`new path/GameName.World` in the editor) that references `SmashingEditor.World.dll` — or reference `SmashingEditor.Core` instead if that game prefers `.scene.json`.
3. Reference `SmashingEditor.World.Runtime.dll` from the game client for playback.

No SmashingEditor code changes required for a new consumer unless the shared schema evolves (version bump in Core).

Because Core is AOT-clean and depends only on the BCL, a consumer can be `net10.0` + Native AOT, trimmed, or plain JIT without changing Core.

## Coordinate system

- **World space:** right-handed, Y-up (MonoGame default).
- **Ground plane:** `settings.groundY` (default `0`).
- **Mesh objects:** full position, Euler rotation, scale.
- **Sprite objects:** world-space transform; billboard preview from E5. On-screen size is `(texturePixels / pixelsPerUnit) * scale` per [data-model.md](./data-model.md#sprite-sizing).

Camera presets in the editor are **authoring aids**. Consumers define their own runtime camera; optional `settings.camera` in JSON can document intended gameplay view (see [data-model.md](./data-model.md)).

## Storage formats

Two formats, one in-memory model. `SceneData` in Core is what the editor edits; both formats convert to and from it.

| Format | Owner | Role |
|--------|-------|------|
| C# world file | `SmashingEditor.WorldCode` | **Primary save target.** Lives in the game's project; compiled into the game. See [world-code-format.md](./world-code-format.md). |
| `.scene.json` | `SmashingEditor.Core` | Interchange, fixtures, and games that prefer runtime data. Optional export. |

Because both map to `SceneData`, scene editing and rendering never know which format is open.

## JSON contract

- Owned by `SmashingEditor.Core`.
- Serialized through a **source-generated** `SceneJsonContext`; reflection-based `JsonSerializer` overloads are banned (AOT).
- camelCase JSON properties, invariant culture for floats.
- Scene model contains no `object`, `dynamic`, or open generic members.
- Breaking changes → increment `version` + migration in Core.

## Technology choices

| Concern | Choice | Rationale |
|---------|--------|-----------|
| Runtime | .NET 10; **editor JIT**, Core + games Native AOT | Tooling can use native UI libs; players still get a native game |
| MonoGame backend | DesktopGL | Matches the game; WindowsDX is still banned for AOT consumers |
| UI | ImGui menu bar + dockable Inspector / Assets / Worlds / Objects | File / Edit / Object / View / Settings ([E7](./epics/07-editor-ui.md)); folder browser and docking ([E10](./epics/10-asset-browser.md)); authoring speed ([E13](./epics/13-authoring-speed.md)); no command overlay |
| World storage | C# source, edited via Roslyn syntax APIs | Compile-checked world data; game references `SmashingEditor.World` / `.Runtime` ([world-code-format.md](./world-code-format.md)) |
| Asset preview | Source assets, not built `.xnb` | Works on a fresh clone, no MonoGame version coupling, avoids the AOT content-reader problem ([design](./asset-preview.md)) |
| Content registration | Text append to `Content.mgcb` | No MSBuild or MGCB API needed; same preserve-and-verify discipline as world files |
| Serialization | `System.Text.Json` source generation | Zero extra deps, AOT-safe |
| Picking (MVP) | Ray vs ground plane + nearest hit radius | Simple, game-agnostic |

## Build & publish

| Task | Command (from `SmashingEditor/`) |
|------|----------------------------------|
| Build | `dotnet build SmashingEditor.sln` |
| Run (JIT) | `dotnet run --project SmashingEditor.App` |
| Publish editor (self-contained JIT) | `dotnet publish SmashingEditor.App -r <rid> -c Release --self-contained` |
| Core AOT smoke | `dotnet publish SmashingEditor.AotProbe -r <rid> -c Release` |
| CI | `.github/workflows/smashing-editor.yml` (`linux-x64` + `win-x64`) |

Native AOT cannot cross-compile, so each **game/AotProbe** RID is published on a matching OS. The editor JIT publish can target `win-x64` from Linux (SDL/cimgui come from NuGet) but that binary still has to be run on Windows. Folders are ~104 MB (linux) / ~101 MB (win). Native names are in [aot-constraints.md](./aot-constraints.md).

## Specs location

Product specs live in `specs/SmashingEditor/` at the monorepo root today. If SmashingEditor moves to its own repo, move this folder with it.
