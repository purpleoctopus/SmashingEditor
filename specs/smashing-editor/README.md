# SmashingEditor — Product Specs

**SmashingEditor** is a standalone desktop **scene editor** for MonoGame-style projects. Authors place 2D and 3D objects in a viewport, and the editor writes the layout back into the game's own **C# world file** — so world data is compiled into the game and checked by the compiler. The game references **`SmashingEditor.World`** (types) and **`SmashingEditor.World.Runtime`** (playback DLLs), not the editor, Core, or Roslyn. A `.scene.json` format is retained for interchange and for consumers that prefer runtime data. SuperSmasher 2.5D is the first reference consumer, not a hard dependency.

## Platform baseline

All projects target **.NET 10 (`net10.0`)**. **Games and `SmashingEditor.Core` publish with Native AOT. The editor executable is JIT** so it can host ImGui.NET and other native tooling. Read [aot-constraints.md](./aot-constraints.md) before adding dependencies: Core stays AOT-clean; App may use native libraries.

## Independence principles

| Rule | Meaning |
|------|---------|
| **No game coupling** | SmashingEditor projects must not reference `SuperSmasher.Client` or game-specific code. |
| **Generic scene format** | The world-code subset and the JSON schema are both game-agnostic; `asset` paths are opaque strings interpreted by each consumer. |
| **Portable folder** | Everything needed to build the editor lives under `SmashingEditor/` and can move to its own repository later. |
| **Shared world assemblies** | A game using world code references `SmashingEditor.World.dll` and `SmashingEditor.World.Runtime.dll`. The editor still never references the game. Referencing `SmashingEditor.Core` is opt-in, only for reading `.scene.json`. |
| **Editor never reformats** | Writing into a game's source file must preserve everything the editor did not change, and refuse files it cannot round-trip. The same rule applies to a game's `Content.mgcb`. |
| **Assets by path, not by reference** | Preview and import read a game's assets through a per-project profile. **New** writes a default (`assets/` beside the world); existing games still add or edit the file by hand. No profile still means a working editor. |
| **AOT-clean core** | `SmashingEditor.Core` ships zero trim/AOT warnings so any consumer can publish Native AOT without extra work. |

## Repository layout

```
SuperSmasher2.5D/
├── SmashingEditor/               # Standalone tool (extractable)
│   ├── SmashingEditor.sln
│   ├── Directory.Build.props     # net10.0; AOT analyzers for libraries
│   ├── .config/                  # dotnet-mgcb tool manifest (content build)
│   ├── README.md
│   ├── samples/                  # *.scene.json fixtures
│   ├── SmashingEditor.Core/      # Scene model + JSON (no MonoGame)
│   ├── SmashingEditor.WorldCode/ # C# world file read/write (Roslyn lives here)
│   ├── SmashingEditor.Assets/    # Asset resolution, loaders, Content.mgcb (E8/E9)
│   ├── SmashingEditor.App/       # MonoGame DesktopGL editor executable
│   └── SmashingEditor.AotProbe/  # Console harness for the AOT smoke test
├── SuperSmasher.Client/          # First consumer (separate track)
└── specs/smashing-editor/        # Product specs (this folder)
```

## SmashingEditor MVP goals

- Launch SmashingEditor as its own desktop app.
- Navigate a 3D viewport (orbit / pan / zoom) with a ground grid.
- Place placeholder mesh and sprite objects; select (including multi-select), move, rotate, scale, duplicate, delete.
- Open a game's `GameName.World` class library, edit a world file, and save the changes back into it without disturbing anything else in the file.
- Ship sample world and scene files under `SmashingEditor/samples/`.
- Run as a desktop app (`dotnet run`); optional self-contained JIT publish. Native AOT is a **game** requirement, not an editor one.

## SmashingEditor non-goals (MVP)

- Prefabs and nested object hierarchies. Rotate/scale gizmos, multi-select, duplicate, and an object list are [E13](./epics/13-authoring-speed.md). Undo/redo and menus are [E7](./epics/07-editor-ui.md). Extra lights and custom-effect preview are [E11](./epics/11-lighting-and-effects-preview.md). Animation stays deferred.
- **Compile-time** binding to one game’s Content Pipeline. Asset preview (E8) and `Content.mgcb` registration (E9) integrate with a game's assets by *configured path*, so the editor still references no game assembly and still runs with no project profile at all. MVP itself renders placeholders; real assets arrive in E8.
- In-editor play mode or physics.
- Runtime plugin/extension loading (still out of scope; the editor must not `Assembly.Load` game code).

## Epics (SmashingEditor)

| # | Epic | Priority | Scope | Tasks |
|---|------|----------|-------|-------|
| E1 | [Core library & standalone solution](./epics/01-shared-core.md) | MVP | `SmashingEditor.Core`, `SmashingEditor.sln`, source-generated JSON | [15](./tasks/01-shared-core.md) |
| E2 | [Editor shell & viewport](./epics/02-editor-viewport.md) | MVP | App bootstrap, camera, grid | [12](./tasks/02-editor-viewport.md) |
| E3 | [Scene editing](./epics/03-scene-editing.md) | MVP | Place, select, transform objects, translate gizmo | [19](./tasks/03-scene-editing.md) |
| E4 | [World code persistence](./epics/04-scene-persistence.md) | MVP | Read/write C# world files and world projects | [18](./tasks/04-scene-persistence.md) |
| E5 | [2.5D authoring conventions](./epics/05-25d-conventions.md) | Should | Layers, camera presets, billboards | [9](./tasks/05-25d-conventions.md) |
| E6 | [Asset strings & polish](./epics/06-assets-and-polish.md) | Could | Manifest picker, ImGui inspector, prefs | [10](./tasks/06-assets-and-polish.md) |
| E7 | [Editor chrome (menus)](./epics/07-editor-ui.md) | Should | File / Edit / Object / View / Settings menu bar, undo | [11](./tasks/07-editor-ui.md) |
| E8 | [Real asset preview](./epics/08-asset-preview.md) | Should | Source PNG/glTF preview, project profile, no `.xnb` mode | [17](./tasks/08-asset-preview.md) |
| E9 | [Asset import & content registration](./epics/09-asset-import.md) | Should | Load-model command, copy into content, `Content.mgcb` entry | [11](./tasks/09-asset-import.md) (done) |
| E10 | [Asset browser](./epics/10-asset-browser.md) | Should | Assets panel, create folder/file, dock Inspector/Assets/Worlds, import to `assets/` root, retarget refs | [10](./tasks/10-asset-browser.md) |
| E11 | [Lighting & effects preview](./epics/11-lighting-and-effects-preview.md) | Could (after-MVP) | Extra lights, shadow maps (occluders darken receivers), custom `Effect` and mask maps by path. Animation stays deferred. Point cubemaps are E14. | [7](./tasks/11-lighting-and-effects-preview.md) (done) |
| E12 | [AOT publishing & verification](./epics/12-aot-publishing.md) | MVP | Core AOT smoke; editor JIT publish | [9](./tasks/12-aot-publishing.md) |
| E13 | [Authoring speed](./epics/13-authoring-speed.md) | MVP | Multi-select, duplicate/copy/paste, rotate/scale gizmos, object list, drag-from-Assets | [6](./tasks/13-authoring-speed.md) |
| E14 | [Point-light cubemap shadows](./epics/14-point-light-cubemap-shadows.md) | Could (after-MVP) | Six 90° depth faces per point light so a lamp occludes above and beside a cube. Directional/spot stay 2D. | [6](./tasks/14-point-light-cubemap-shadows.md) (done) |
| E15 | [Runtime performance](./epics/15-runtime-performance.md) | Should (after-MVP) | Collision broad phase, camera and per-light culling, no per-frame garbage, cached point-light shadows | [10](./tasks/15-runtime-performance.md) (planned) |

Implementation-level breakdown for every story lives in [tasks/](./tasks/README.md).

## Reference consumer (SuperSmasher)

Proving the format in a real game is tracked separately — not required for SmashingEditor to be “done”:

→ [SuperSmasher consumer integration](./consumers/supersmasher.md)

## Delivery order

```mermaid
flowchart LR
  E1 --> E2
  E2 --> E3
  E3 --> E4
  E4 --> E5
  E5 --> E6
  E6 --> E7
  E4 --> E8
  E8 --> E9
  E9 --> E10
  E10 --> E13
  E3 --> E13
  E7 --> E13
  E8 --> E11
  E11 --> E14
  E14 --> E15
  E1 --> E12
```

Build **E1 → E4** for a usable standalone editor. E5–E6 improve 2.5D workflows and the ImGui inspector. **E7** adds a File / Edit / Object menu bar (undo, primitives). **E8 → E9** turn the editor from a layout tool into one that shows and imports real art. **E10** is the Assets panel and docking (import copies into `assets/` with no destination prompt). **E13** is MVP authoring speed (multi-select, duplicate, rotate/scale gizmos, object list, drag-from-Assets). **E11** is done: authored lights, shadow maps (object-on-object), plus custom-effect / mask preview; animation stays deferred. **E14** is done: cubemap point shadows (six 90° faces in a 4×2 atlas on the existing 2D map); E11’s single point frustum is replaced. **E15** is planned: runtime performance (collisions, culling, allocations, shadow caching). **E12** is done: Core Native AOT (AotProbe) and a self-contained JIT editor publish, with CI on linux-x64 and win-x64. SuperSmasher integration can start after E1 and is validated after E4.

E12's Core AOT smoke test should be run opportunistically from E1 onward — serialization breakage is much cheaper to find early than after a game integrates.

## File conventions

| | World code (primary) | JSON (interchange) |
|---|---|---|
| Extension | `.cs` in a `GameName.World` project | `.scene.json` |
| Versioning | none — refuse files that do not fit the subset | top-level `version` field |
| Location | author's choice inside the game's project | author's choice |
| Samples | `SmashingEditor/samples/world/` (class library; worlds are `Compile` items with `<Category>Scene</Category>`) | `SmashingEditor/samples/*.scene.json` |

A `GameName.World` project holds world files and their types only — **no `Content.mgcb` and no assets.** Assets stay in the game's existing content project, which is what the editor previews from (E8) and appends entries to (E9); the project the editor rewrites contains nothing but data and compiles without a content build.

## Related docs

- [Architecture](./architecture.md)
- [World code format](./world-code-format.md) · [Roslyn AOT spike](./spikes/roslyn-aot.md)
- [Data model](./data-model.md)
- [Asset preview](./asset-preview.md) · [Asset import & pipeline integration](./asset-pipeline-integration.md) · [Asset browser](./asset-browser.md) · [Authoring speed](./authoring-speed.md) · [Lighting & effects preview](./lighting-and-effects-preview.md) · [Point-light cubemap shadows](./point-light-cubemap-shadows.md) · [Runtime performance](./runtime-performance.md)
- [Known issues](./issues/README.md) (shadow-map DesktopGL traps: [ISS-E11-01](./issues/e11-shadow-map-preview.md))
- [.NET 10 & Native AOT constraints](./aot-constraints.md)
- [Tasks](./tasks/README.md)
- [Backlog](./backlog.md)
- [SuperSmasher consumer](./consumers/supersmasher.md) · [tasks](./tasks/consumers-supersmasher.md)
