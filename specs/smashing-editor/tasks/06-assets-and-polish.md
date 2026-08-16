# Tasks — E6: Asset strings & polish

Epic: [../epics/06-assets-and-polish.md](../epics/06-assets-and-polish.md)

## Status: complete

Manifest picker, ImGui inspector, bounds-accurate selection, and editor preferences. The editor is JIT (`IsAotCompatible=false`); Core stays AOT. Verified on .NET 10 / linux-x64:

- `dotnet build SmashingEditor.sln` — succeeds, 0 warnings.
- `dotnet run --project SmashingEditor.AotProbe -- --selftest`
- `dotnet run --project SmashingEditor.App -- --world-selftest` — inspector mutations (rotation, scale, kind, tags, visible) go through `EditorSceneState`.

Deviations from the task text, all deliberate:

| Task | Deviation |
|------|-----------|
| E6-T01, E6-T02 | Moved to E8; picker and inspector still set `asset` via `TrySetSelectedAsset`. |
| E6-T05 | Originally an AOT spike. Adopted ImGui.NET **because App is no longer AOT**. Native cimgui is App-only. |
| E6-T08 | Already true from E3 `WorldCorners`; this epic adds a self-test. |
| E6-T12 | Settings round-trip in `--world-selftest`. App is not AOT-published. |

## Asset strings

### E6-T01, E6-T02 — **moved to [E8-T15 and E8-T16](./08-asset-preview.md)**

Editing the `asset` field and distinguishing assigned objects moved to E8, where the string actually resolves to something the editor can render. IDs retained as pointers; do not reuse them.

## Asset manifest

### E6-T03 — Manifest schema and Core DTO

**Story:** E6-US2 · **Depends on:** E1-T07 · **Size:** M

Define a minimal user-supplied manifest — an array of `{ "id", "label" }` — as a Core DTO registered in `SceneJsonContext` (or its own source-generated context). Document the format in `SmashingEditor/README.md`. Consumers ship their own manifests; none live inside SmashingEditor.

**Done when**
- [x] DTO deserialized through source generation, no reflection.
- [x] Format documented with an example.

---

### E6-T04 — Load manifest and show picker

**Story:** E6-US2 · **Depends on:** E6-T03, E6-T01 · **Size:** M

Let the user point the editor at a manifest path, list entries in an overlay panel, and set `asset` on the selection from the list. Missing or malformed manifests warn without blocking editing.

**Done when**
- [x] Entries listed and selectable.
- [x] Choosing an entry sets `asset` on the selection.
- [x] Bad manifest path warns and leaves editing usable.

## Property panel

### E6-T05 — Spike: ImGui binding (editor JIT)

**Story:** E6-US3 · **Depends on:** E2-T12 · **Size:** ?

Adopt ImGui.NET for the editor now that App is JIT. Native cimgui per RID is acceptable in App and still forbidden in Core/games. Record the verdict in [../aot-constraints.md](../aot-constraints.md).

**Done when**
- [x] Verdict recorded in [../aot-constraints.md](../aot-constraints.md) dependency table.
- [x] If adopted: the editor renders an ImGui window (`dotnet run`).
- [ ] If rejected: rationale written and E6-T06/T07 cancelled.

**Verdict:** adopted. Editor JIT + ImGui.NET 1.91.6.1 + MonoGame renderer.

---

### E6-T06 — Integrate ImGui rendering

**Story:** E6-US3 · **Depends on:** E6-T05 · **Size:** L

Wire the binding into `EditorGame`'s draw loop and input handling, ensuring ImGui keyboard/mouse capture suppresses editor shortcuts exactly as the E3 command input does.

**Done when**
- [x] ImGui draws over the 3D viewport without corrupting render state.
- [x] Editor shortcuts suppressed while ImGui wants keyboard or mouse.

---

### E6-T07 — Property panel fields

**Story:** E6-US3 · **Depends on:** E6-T06 · **Size:** M

Panel for the selection: position, rotation, scale, kind, asset, layer, visible, billboard, filter, tags. Edits apply live and mark the scene dirty.

**Done when**
- [x] All listed fields editable with live viewport updates.
- [x] Values stay in sync when selection changes or the scene reloads.

## Picking polish

### E6-T08 — Bounds-accurate selection box

**Story:** E6-US4 · **Depends on:** E3-T09 · **Size:** M

Scale the selection wireframe to the object's actual bounds instead of a fixed-size box, so selection reads correctly on non-uniformly scaled objects.

**Done when**
- [x] Box matches object bounds under non-uniform scale and rotation.

---

### E6-T09 — Axis helper lines — **superseded by [E3-T16](./03-scene-editing.md)**

E3 now draws a draggable RGB translate gizmo on the selection. A second set of non-interactive axis lines would duplicate it. ID kept as a pointer.

**Story:** E6-US4 · **Depends on:** E6-T08 · **Size:** S

---

### E6-T10 — Click empty space to deselect — **moved to [E3-T19](./03-scene-editing.md)**

Clearing selection on an empty click is part of being able to use the translate gizmo, so it moved into E3. ID kept as a pointer.

## Preferences

### E6-T11 — Preferences model

**Story:** E6-US5 · **Depends on:** E1-T07 · **Size:** M

Define `EditorSettings` (grid cell size, camera speed, last opened folder, optionally last scene path) with a source-generated JSON context. Store no game-specific paths by default.

**Done when**
- [x] Type serialized via source generation.
- [x] Sensible defaults when the file is absent.

---

### E6-T12 — Load and save preferences

**Story:** E6-US5 · **Depends on:** E6-T11 · **Size:** S

Read `editor.settings.json` on startup and write on exit, tolerating a missing or corrupt file by falling back to defaults rather than failing to launch.

**Done when**
- [x] Settings persist across restarts.
- [x] Corrupt file logs a warning and defaults are used.
- [x] Round-trip verified via source-generated JSON (`--world-selftest`). App is JIT.

`EditorSettings` round-trips through App's source-generated `EditorJsonContext` in `--world-selftest`. App is JIT; Core's manifest path is exercised by AotProbe `--selftest`.
