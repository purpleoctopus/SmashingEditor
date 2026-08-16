# Backlog — SmashingEditor

Future work for the **standalone editor**. SuperSmasher-specific items live in [consumers/supersmasher.md](./consumers/supersmasher.md).

## Editor UX

- Undo / redo — promoted to [E7-US3](./epics/07-editor-ui.md)
- Multi-select, box select
- Copy / paste / duplicate
- Snap-to-grid toggle, configurable cell size
- Hierarchy tree with rename and visibility
- Recent files and pinned folders

## Portability & distribution

- Publish `SmashingEditor.Core` to NuGet (flagged `IsAotCompatible`)
- CI build matrix (Linux / Windows) with AOT publish per RID
- Optional `SmashingEditor.Cli` (AOT) to validate / migrate scenes
- Extract `SmashingEditor/` to dedicated git repository
- macOS (`osx-arm64`) AOT publish target
- Binary size / startup-time budget tracked per release

## Project profiles

Promoted to [Epic E8](./epics/08-asset-preview.md) — the profile carries asset roots, extensions, and the content project path. Still open here:

- Camera preset labels and tag vocabulary in the same profile
- Editor loads a profile when opening a folder rather than a single file

## Assets

Preview and import are now [E8](./epics/08-asset-preview.md) and [E9](./epics/09-asset-import.md). Lighting and custom effects preview is [E11](./epics/11-lighting-and-effects-preview.md) (after-MVP). Still backlog:

- Asset browser panel with thumbnails from an asset-root scan, superseding the E6-US2 manifest
- Drag-from-browser into the viewport
- Hot reload: re-resolve a preview when its file changes on disk
- Animation, skinning, and morph-target preview (still out of E8 and E11)
- Removing or renaming a `Content.mgcb` entry, not just appending one

## Quality

- Unit tests for Core serialization and validation
- Golden-file tests for sample scenes
- Schema documentation generated from Core types
- Automated AOT smoke test in CI (publish, launch headless, round-trip a sample)
