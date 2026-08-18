# Tasks — E13: Authoring speed

Epic: [../epics/13-authoring-speed.md](../epics/13-authoring-speed.md) · Design: [../authoring-speed.md](../authoring-speed.md)

## Status: complete

Implemented in `SmashingEditor/SmashingEditor.App/`. Verified on .NET 10 / linux-x64:

- `dotnet build SmashingEditor.sln` — succeeds, 0 warnings.
- `dotnet run --project SmashingEditor.App -- --world-selftest` — multi-select, duplicate, paste, undo, rename, and place-from-existing-asset all pass.

Lighting/animation: lights and custom effects are [E11](./11-lighting-and-effects-preview.md); animation stays deferred.

### E13-T01 — Ordered multi-select in `EditorSceneState`

**Story:** E13-US1 · **Depends on:** E3-T08 · **Size:** M

Replace the single `_selectedId` with an ordered list. Keep `SelectedObject` / `SelectedId` as the primary (last id). Mutations that today touch the primary (nudge, inspector setters, delete) apply to **every** selected object. Undo snapshots capture the full id list. Switching worlds still restores that world's selection.

**Done when**
- [x] Shift/Ctrl click modifiers and `SelectAll` have a state API (viewport wires them in T02).
- [x] `RemoveSelected` deletes the whole set in one undo step.
- [x] `--world-selftest` covers multi-delete and selection restore on undo.

### E13-T02 — Viewport modifiers and box select

**Story:** E13-US1 · **Depends on:** E13-T01 · **Size:** M

Wire Shift+click / Ctrl+click. Drag on empty ground draws a screen-space rectangle and selects visible objects whose origin projects inside it. Gizmo hits still win over box select. Draw every selected object's highlight.

**Done when**
- [x] Empty click clears; Shift+empty does not.
- [x] Box select replaces, Shift+box adds.
- [x] Overlay shows `id + N` when the set is larger than one.

### E13-T03 — Duplicate, copy, paste

**Story:** E13-US2 · **Depends on:** E13-T01 · **Size:** M

Clone `SceneObject` (including transform/render/tags). Duplicate and paste assign fresh ids and offset +1 on X. Process-local clipboard. **Edit** menu items and Ctrl+D / Ctrl+C / Ctrl+V. Ctrl+A selects all.

**Done when**
- [x] Duplicate of a mesh with an asset string yields a second object with a new id and the same asset.
- [x] Undo after paste restores object count and the previous selection.
- [x] Covered in `--world-selftest`.

### E13-T04 — Rotate and scale gizmo modes

**Story:** E13-US3 · **Depends on:** E3-T16, E13-T01 · **Size:** L

W/E/R switch translate / rotate / scale. Rotate: RGB rings, world-axis through the centroid, objects orbit the pivot. Scale: axis cubes + uniform centre; reject zero components. Group drags are one coalesced undo step.

**Done when**
- [x] A rotate drag changes `transform.rotation` (and positions when the set is larger than one).
- [x] A scale drag changes `transform.scale` and keeps every component non-zero.
- [x] Inspector rotation/scale still work, including with several objects selected.

### E13-T05 — Objects panel

**Story:** E13-US4 · **Depends on:** E10-T01, E13-T01 · **Size:** M

Dockable **Objects** window. First-run: split the left dock so Worlds sits above Objects. View menu + `ShowObjects` in editor settings. List order = scene order. Visibility toggle, inline rename of `id`, Delete when focused.

**Done when**
- [x] Hidden objects are selectable from the list and appear in the inspector.
- [x] Rename refuses a duplicate or empty id; the world file is not written until save.
- [x] Settings round-trip includes `showObjects`.

### E13-T06 — Drag from Assets onto the ground

**Story:** E13-US5 · **Depends on:** E10-T03, E9-T04 · **Size:** M

When an Assets file drag is released over the passthrough viewport (not over Inspector / Assets / Worlds / Objects / the menu bar), place one object: classify, `AssetImportName`, ground hit. Folder drags and in-panel moves stay E10.

**Done when**
- [x] Placing `assets/props/crate.glb` stores `props/crate` on a mesh at the hit point.
- [x] An unknown extension does not add an object.
- [x] `--world-selftest` covers the place-from-relative-path helper (ImGui drag itself is manual).
