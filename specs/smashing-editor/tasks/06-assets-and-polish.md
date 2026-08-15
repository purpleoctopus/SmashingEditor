# Tasks — E6: Asset strings & polish

Epic: [../epics/06-assets-and-polish.md](../epics/06-assets-and-polish.md)

## Asset strings

### E6-T01 — Edit the `asset` field

**Story:** E6-US1 · **Depends on:** E3-T12 · **Size:** S

Add an `asset <path>` command (and `asset` with no argument to clear) writing to the selected object. The editor stores the string verbatim and never tries to load it — resolution is each consumer's job.

**Done when**
- [ ] Value set, cleared, persisted, and shown in the overlay.
- [ ] No `Content.Load` call is made for game assets in the editor.

---

### E6-T02 — Distinguish assigned vs placeholder objects

**Story:** E6-US1 · **Depends on:** E6-T01 · **Size:** S

Tint or badge objects that have a non-empty `asset` so authors can see at a glance which placeholders are still unassigned.

**Done when**
- [ ] Assigned and unassigned objects are visually distinct.
- [ ] Distinction visible at typical working zoom levels.

## Asset manifest

### E6-T03 — Manifest schema and Core DTO

**Story:** E6-US2 · **Depends on:** E1-T07 · **Size:** M

Define a minimal user-supplied manifest — an array of `{ "id", "label" }` — as a Core DTO registered in `SceneJsonContext` (or its own source-generated context). Document the format in `SmashingEditor/README.md`. Consumers ship their own manifests; none live inside SmashingEditor.

**Done when**
- [ ] DTO deserialized through source generation, no reflection.
- [ ] Format documented with an example.

---

### E6-T04 — Load manifest and show picker

**Story:** E6-US2 · **Depends on:** E6-T03, E6-T01 · **Size:** M

Let the user point the editor at a manifest path, list entries in an overlay panel, and set `asset` on the selection from the list. Missing or malformed manifests warn without blocking editing.

**Done when**
- [ ] Entries listed and selectable.
- [ ] Choosing an entry sets `asset` on the selection.
- [ ] Bad manifest path warns and leaves editing usable.

## Property panel

### E6-T05 — Spike: ImGui binding under AOT

**Story:** E6-US3 · **Depends on:** E2-T12 · **Size:** ?

Evaluate an ImGui binding for MonoGame by publishing a trivial integration with `PublishAot=true` and exercising a window at runtime. P/Invoke to native cimgui is usually fine, but confirm no reflection-based marshalling or dynamic delegate generation is involved. If it cannot be made warning-free, keep the overlay UI and close E6-US3 as rejected.

**Done when**
- [ ] Verdict recorded in [../aot-constraints.md](../aot-constraints.md) dependency table.
- [ ] If adopted: an AOT-published build renders an ImGui window.
- [ ] If rejected: rationale written and E6-T06/T07 cancelled.

---

### E6-T06 — Integrate ImGui rendering

**Story:** E6-US3 · **Depends on:** E6-T05 · **Size:** L

Wire the binding into `EditorGame`'s draw loop and input handling, ensuring ImGui keyboard capture suppresses editor shortcuts exactly as the E3 command input does.

**Done when**
- [ ] ImGui draws over the 3D viewport without corrupting render state.
- [ ] Editor shortcuts suppressed while an ImGui field has focus.

---

### E6-T07 — Property panel fields

**Story:** E6-US3 · **Depends on:** E6-T06 · **Size:** M

Panel for the selection: position, rotation, scale, kind, asset, layer, visible, billboard, tags. Edits apply live and mark the scene dirty.

**Done when**
- [ ] All listed fields editable with live viewport updates.
- [ ] Values stay in sync when selection changes or the scene reloads.

## Picking polish

### E6-T08 — Bounds-accurate selection box

**Story:** E6-US4 · **Depends on:** E3-T09 · **Size:** M

Scale the selection wireframe to the object's actual bounds instead of a fixed-size box, so selection reads correctly on non-uniformly scaled objects.

**Done when**
- [ ] Box matches object bounds under non-uniform scale and rotation.

---

### E6-T09 — Axis helper lines

**Story:** E6-US4 · **Depends on:** E6-T08 · **Size:** S

Draw short colour-coded X/Y/Z lines at the selection origin as an orientation aid. This is deliberately not a draggable gizmo — dragging stays out of scope.

**Done when**
- [ ] Axis lines drawn with conventional colours and consistent screen-space length.

---

### E6-T10 — Click empty space to deselect

**Story:** E6-US4 · **Depends on:** E3-T08 · **Size:** S

A left-click that hits no object clears the selection, distinguished from a camera drag by a small movement threshold so an accidental drag does not deselect.

**Done when**
- [ ] Clicking empty space clears selection.
- [ ] Camera drags do not clear selection.

## Preferences

### E6-T11 — Preferences model

**Story:** E6-US5 · **Depends on:** E1-T07 · **Size:** M

Define `EditorSettings` (grid cell size, camera speed, last opened folder, optionally last scene path) with a source-generated JSON context. Store no game-specific paths by default.

**Done when**
- [ ] Type serialized via source generation.
- [ ] Sensible defaults when the file is absent.

---

### E6-T12 — Load and save preferences

**Story:** E6-US5 · **Depends on:** E6-T11 · **Size:** S

Read `editor.settings.json` on startup and write on exit, tolerating a missing or corrupt file by falling back to defaults rather than failing to launch.

**Done when**
- [ ] Settings persist across restarts.
- [ ] Corrupt file logs a warning and defaults are used.
- [ ] Verified in an AOT-published build.
