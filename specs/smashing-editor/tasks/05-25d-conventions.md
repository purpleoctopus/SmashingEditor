# Tasks — E5: 2.5D authoring conventions

Epic: [../epics/05-25d-conventions.md](../epics/05-25d-conventions.md)

## Camera presets

### E5-T01 — Camera preset in Core settings

**Story:** E5-US1 · **Depends on:** E1-T06 · **Size:** M

Add `CameraSettings` (position, target, fovDegrees) as an optional member of `SceneData.Settings`, registered in `SceneJsonContext`. Keep it optional so existing `version: 1` files without it still load — this is additive, not a version bump.

**Done when**
- [ ] Field round-trips through the serializer.
- [ ] Files lacking `settings.camera` still load with the field null.
- [ ] Shape matches [../data-model.md](../data-model.md).

---

### E5-T02 — Toggle free camera and scene preset

**Story:** E5-US1 · **Depends on:** E5-T01, E2-T06 · **Size:** M

A key switches `EditorCamera` between free orbit and the scene's stored preset. When no preset exists, show a message rather than jumping to a default that the author never chose.

**Done when**
- [ ] Toggle switches modes and the overlay shows which is active.
- [ ] Orbit input is ignored (or clearly restricted) in preset mode.
- [ ] Absent preset handled gracefully.

---

### E5-T03 — Save current view as preset

**Story:** E5-US1 · **Depends on:** E5-T02 · **Size:** S

A command writes the current camera position, target, and FOV into `settings.camera` and marks the scene dirty, so the intended gameplay framing travels with the scene file.

**Done when**
- [ ] Preset captured from the live camera and persisted on save.
- [ ] Overwriting an existing preset is confirmed or clearly reported.

## Layers

### E5-T04 — Edit render layer

**Story:** E5-US2 · **Depends on:** E3-T09 · **Size:** S

Add a command (e.g. `layer <n>`) or key pair to change `render.layer` on the selection, default `0`. Show the value in the selection overlay.

**Done when**
- [ ] Layer editable, persisted, and visible in the overlay.
- [ ] Negative and positive values both accepted.

---

### E5-T05 — Sort sprites by layer in preview

**Story:** E5-US2 · **Depends on:** E5-T04 · **Size:** M

Draw sprite placeholders sorted by `layer` ascending, then by camera distance, and write the exact rule into [../data-model.md](../data-model.md) so consumers can match it. Editor and game disagreeing on sort order is the most likely source of "looks right in the editor" bugs.

**Done when**
- [ ] Overlapping sprites with different layers draw in the documented order.
- [ ] Rule documented in the data model, not only in code.

## Billboards and height

### E5-T06 — Billboard flag and preview

**Story:** E5-US3 · **Depends on:** E3-T06, E5-T01 · **Size:** M

Honour `render.billboard` (default `true` for sprites) in the placeholder renderer: billboarded quads face the camera, non-billboarded ones use their stored rotation. Add a command to toggle it on the selection.

**Done when**
- [ ] Both modes render correctly in free and preset camera modes.
- [ ] Flag persists through save/load.
- [ ] Mesh objects are unaffected by the flag.

---

### E5-T07 — Edit `settings.groundY`

**Story:** E5-US4 · **Depends on:** E5-T01 · **Size:** S

Let the author change the scene's ground height; the grid, ground raycast, and placement must all follow it rather than assuming zero.

**Done when**
- [ ] Grid and raycast use `groundY`, not a hard-coded 0.
- [ ] Value persists and is shown in the overlay.

---

### E5-T08 — Y snap presets

**Story:** E5-US4 · **Depends on:** E5-T07 · **Size:** S

Add quick actions to snap the selection's Y to ground, ground + 0.01, and ground + 0.1, covering the common floor-vs-floating z-fighting cases.

**Done when**
- [ ] All three snaps work relative to `groundY`.
- [ ] Bindings listed in the overlay help.

---

### E5-T09 — Document the 2.5D contract

**Story:** E5-US1–US4 · **Depends on:** E5-T05, E5-T06 · **Size:** S

Write the authoring rules consumers must honour into [../data-model.md](../data-model.md): sprite sort order, billboard default, ground offset conventions, and how `settings.camera` should be interpreted.

Reference the **sprite sizing** rule decided in [E8-T01](./08-asset-preview.md) rather than restating it — one definition, in [../data-model.md](../data-model.md).

**Done when**
- [ ] Each rule stated unambiguously enough for a consumer to implement without reading editor code.
- [ ] Consumer spec links to the section.
