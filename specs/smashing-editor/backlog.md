# Backlog — SmashingEditor

Future work for the **standalone editor**. SuperSmasher-specific items live in [consumers/supersmasher.md](./consumers/supersmasher.md).

## Editor UX

- Undo / redo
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

## Project profiles (optional)

- `.smashing-project.json` beside a game repo: default asset root hint, camera preset labels, tag vocabulary
- Editor loads profile when user opens a folder — still no hard reference to a specific game assembly

## Assets

- Asset manifest file (user-provided JSON list) for picker dropdown
- Thumbnail previews from folder scan
- Drag-from-list into viewport

## Quality

- Unit tests for Core serialization and validation
- Golden-file tests for sample scenes
- Schema documentation generated from Core types
- Automated AOT smoke test in CI (publish, launch headless, round-trip a sample)
