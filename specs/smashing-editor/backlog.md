# Backlog — SmashingEditor

Future work for the **standalone editor**. SuperSmasher-specific items live in [consumers/supersmasher.md](./consumers/supersmasher.md).

## Editor UX

- Undo / redo — promoted to [E7-US3](./epics/07-editor-ui.md)
- Multi-select, box select, copy / paste / duplicate, rotate/scale gizmos, object list — promoted to [E13](./epics/13-authoring-speed.md)
- Snap-to-grid toggle, configurable cell size
- Prefabs
- Recent files and pinned folders

## Portability & distribution

- Publish `SmashingEditor.Core` to NuGet (flagged `IsAotCompatible`)
- CI build matrix (Linux / Windows) with AOT publish per RID — done in [E12](./epics/12-aot-publishing.md)
- Optional `SmashingEditor.Cli` (AOT) to validate / migrate scenes
- Extract `SmashingEditor/` to dedicated git repository
- macOS (`osx-arm64`) AOT publish target
- Binary size / startup-time budget tracked per release

## Project profiles

Promoted to [Epic E8](./epics/08-asset-preview.md) — the profile carries asset roots, extensions, and the content project path. Still open here:

- Camera preset labels and tag vocabulary in the same profile
- Editor loads a profile when opening a folder rather than a single file

## Assets

Preview and import are now [E8](./epics/08-asset-preview.md) and [E9](./epics/09-asset-import.md). The Assets panel is [E10](./epics/10-asset-browser.md). Lighting and custom effects preview is [E11](./epics/11-lighting-and-effects-preview.md) (done). Still backlog:

- Thumbnails in the asset browser
- Drag-from-browser into the viewport — promoted to [E13-US5](./epics/13-authoring-speed.md)
- Hot reload: re-resolve a preview when its file changes on disk
- Animation, skinning, and morph-target preview (deferred; still out of E8 and E11)
- Compiling world `.fx` at editor runtime (E11 still loads `.mgfxo` for object effects; editor `Lighting.fx` is precompiled)
- Cubemap point-light shadows — promoted to [E14](./epics/14-point-light-cubemap-shadows.md) (done: six 90° faces in a 4×2 atlas).
- Cascaded directional shadow maps (E11/E14 directional maps stay a single ortho fit). Grazing acne and DesktopGL shader traps: [ISS-E11-01](./issues/e11-shadow-map-preview.md).
- Removing or renaming a `Content.mgcb` entry, not just appending one

## Performance

Collisions, culling, draw allocations and shadow caching are planned as [E15](./epics/15-runtime-performance.md). Still backlog:

- One renderer shared by the editor and `SmashingEditor.World.Runtime`, so lighting and shadow changes are made once

## Quality

- Unit tests for Core serialization and validation
- Golden-file tests for sample scenes
- Schema documentation generated from Core types
- Automated AOT smoke test in CI (publish, `--selftest`, `--world-selftest`) — done in [E12](./epics/12-aot-publishing.md); headless screenshot still local
