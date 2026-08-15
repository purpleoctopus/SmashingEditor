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
│   │   ├── SceneJsonContext.cs     # Source-generated JsonSerializerContext
│   │   ├── SceneSerializer.cs
│   │   └── SceneValidator.cs
│   └── SmashingEditor.Core.csproj
├── SmashingEditor.WorldCode/       # net10.0 class library; the ONLY project using Roslyn
│   ├── WorldCodeReader.cs          # C# world file  -> SceneData
│   ├── WorldCodeWriter.cs          # SceneData      -> edits applied in place
│   ├── WorldFileLayout.cs          # Type names and member nodes discovered per file
│   ├── WorldProject.cs             # World session; lists Scene Compile items from the csproj
│   ├── WorldScaffolder.cs          # Class library + types + first world file
│   └── SmashingEditor.WorldCode.csproj
├── SmashingEditor.Assets/          # net10.0 class library; MonoGame + asset loaders (E8/E9)
│   ├── ProjectProfile.cs           # Asset roots, extensions, pixels-per-unit
│   ├── AssetResolver.cs            # Opaque asset string -> file on disk
│   ├── TextureLoader.cs            # PNG/JPEG via Texture2D.FromStream
│   ├── ModelLoader.cs              # Source geometry (format decided in E8-T05)
│   ├── ContentProjectFile.cs       # Content.mgcb read/append (E9)
│   └── SmashingEditor.Assets.csproj
└── SmashingEditor.App/             # net10.0 MonoGame DesktopGL WinExe, PublishAot
    ├── EditorGame.cs
    ├── Viewport/                   # Camera, grid, picking
    ├── Editing/                    # Selection, commands, in-memory scene
    ├── Content/                    # Editor-only visuals (grid, placeholders)
    └── SmashingEditor.App.csproj
```

Namespaces: `SmashingEditor.Core.*`, `SmashingEditor.*` (app). No `SuperSmasher` identifiers inside this tree.

## Target framework & AOT

Every project targets **`net10.0`**. `Directory.Build.props` at the solution root centralizes the framework and analyzer settings so a new project cannot silently opt out:

```xml
<Project>
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <IsAotCompatible>true</IsAotCompatible>
    <InvariantGlobalization>true</InvariantGlobalization>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
  </PropertyGroup>
</Project>
```

`SmashingEditor.App` additionally sets `PublishAot`. Full rules, forbidden APIs, and dependency vetting live in [aot-constraints.md](./aot-constraints.md).

## Dependencies

```
SmashingEditor.App       ──►  SmashingEditor.WorldCode  ──►  SmashingEditor.Core
SmashingEditor.App       ──►  SmashingEditor.Assets     ──►  SmashingEditor.Core
SmashingEditor.App       ──►  SmashingEditor.Core
SmashingEditor.WorldCode ──►  Microsoft.CodeAnalysis.CSharp
SmashingEditor.Assets    ──►  MonoGame.Framework.DesktopGL (+ a model loader, pending E8-T05)
SmashingEditor.Core      ──►  (BCL only)
```

Heavy or risky dependencies are each confined to one project: Roslyn to `WorldCode`, MonoGame and asset loaders to `Assets`. Core stays dependency-free and cheap to reference. Consumers of the world-code workflow reference **nothing**:

```
SuperSmasher.Client  ──►  (nothing from SmashingEditor)   # world data is its own compiled C#
FutureGame.Client    ──►  SmashingEditor.Core             # only if it prefers loading .scene.json
```

The editor never references a consumer project. It reads and writes a consumer's *source file* by path, which is not a build-time dependency in either direction. The same holds for assets: the editor loads a game's source art and may append entries to its `Content.mgcb`, both by configured path — coupling to a file format, never to a game assembly ([asset-pipeline-integration.md](./asset-pipeline-integration.md)).

## Extraction path

To use SmashingEditor with another repo later:

1. Copy or submodule the `SmashingEditor/` folder (or publish `SmashingEditor.Core` as NuGet).
2. Add a `GameName.World` class library (`new path/GameName.World` in the editor, or the types file from [world-code-format.md](./world-code-format.md)) — or reference `SmashingEditor.Core` instead if that game prefers `.scene.json`.
3. Map `asset` strings to that game’s content system in consumer code — not in the editor.

No SmashingEditor code changes required for a new consumer unless the shared schema evolves (version bump in Core).

Because Core is AOT-clean and depends only on the BCL, a consumer can be `net10.0` + Native AOT, trimmed, or plain JIT without changing Core.

## Coordinate system

- **World space:** right-handed, Y-up (MonoGame default).
- **Ground plane:** `settings.groundY` (default `0`).
- **Mesh objects:** full position, Euler rotation, scale.
- **Sprite objects:** world-space transform; preview mode configurable in E5. On-screen size follows the single rule decided in E8-T01 and documented in [data-model.md](./data-model.md).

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
| Runtime | .NET 10, Native AOT | Fast startup, no runtime install, console-portable discipline |
| MonoGame backend | DesktopGL only | WindowsDX blocks trimming/AOT (WinForms) |
| UI (MVP) | Keyboard shortcuts + on-screen overlay | No extra UI framework, nothing reflection-based |
| UI (later) | ImGui bindings, pending AOT check | Property panels without WPF |
| World storage | C# source, edited via Roslyn syntax APIs | Compile-checked world data; consumers reference nothing ([spike](./spikes/roslyn-aot.md)) |
| Asset preview | Source assets, not built `.xnb` | Works on a fresh clone, no MonoGame version coupling, avoids the AOT content-reader problem ([design](./asset-preview.md)) |
| Content registration | Text append to `Content.mgcb` | No MSBuild or MGCB API needed; same preserve-and-verify discipline as world files |
| Serialization | `System.Text.Json` source generation | Zero extra deps, AOT-safe |
| Picking (MVP) | Ray vs ground plane + nearest hit radius | Simple, game-agnostic |

## Build & publish

| Task | Command (from `SmashingEditor/`) |
|------|----------------------------------|
| Build | `dotnet build SmashingEditor.sln` |
| Run (JIT, fast iteration) | `dotnet run --project SmashingEditor.App` |
| Publish AOT | `dotnet publish SmashingEditor.App -r <rid> -c Release` |

Native AOT cannot cross-compile, so each RID is published on a matching OS or CI runner.

## Specs location

Product specs live in `specs/SmashingEditor/` at the monorepo root today. If SmashingEditor moves to its own repo, move this folder with it.
