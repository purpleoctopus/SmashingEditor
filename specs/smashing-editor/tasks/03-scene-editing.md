# Tasks — E3: Scene editing

Epic: [../epics/03-scene-editing.md](../epics/03-scene-editing.md)

## Scene state

### E3-T01 — `EditorSceneState` wrapper

**Story:** E3-US1 · **Depends on:** E2-T03 · **Size:** M

Add `Editing/EditorSceneState.cs` owning the current `SceneData`, the last-saved file path, and an `IsDirty` flag. All mutations go through this type so the dirty flag cannot be bypassed — E4 depends on it being trustworthy.

**Done when**
- [ ] Starts with an empty scene named `untitled`.
- [ ] Every mutating method sets `IsDirty`.
- [ ] Direct external mutation of the `SceneData` instance is not possible (expose read-only access).

---

### E3-T02 — Unique object id generation

**Story:** E3-US2, E3-US3 · **Depends on:** E3-T01 · **Size:** S

Generate ids from a kind prefix plus the lowest unused counter, e.g. `mesh_01`, `sprite_03`. Must remain unique after deletions and after loading a file that already contains ids.

**Done when**
- [ ] Ids are unique within the scene in all three cases: fresh, post-delete, post-load.
- [ ] Ids are readable and stable in the JSON diff.

---

### E3-T03 — Cursor-to-ground raycast

**Story:** E3-US2 · **Depends on:** E2-T06 · **Size:** M

Add `Viewport/GroundPicker.cs` intersecting `EditorCamera.ScreenPointToRay` with the `Y = settings.groundY` plane. Handle the near-parallel case (camera looking along the plane) by returning no hit rather than a huge coordinate.

**Done when**
- [ ] Returns a world position under the cursor on the ground plane.
- [ ] Returns no hit when the ray is parallel to or points away from the plane.

---

## Placement

### E3-T04 — Placeholder cube renderer

**Story:** E3-US2 · **Depends on:** E2-T05 · **Size:** M

Add `Viewport/PlaceholderRenderer.cs` with a unit cube built once into a shared vertex/index buffer and drawn per object with a world matrix from the object's transform. Give meshes a distinct colour from sprites so the two kinds are separable at a glance.

**Done when**
- [ ] Cube geometry allocated once, not per frame.
- [ ] Position, rotation, and scale from the transform are all respected.

---

### E3-T05 — Place mesh action

**Story:** E3-US2 · **Depends on:** E3-T02, E3-T03, E3-T04 · **Size:** S

Bind a key (document it in the overlay) that adds a `kind: mesh` object at the ground raycast hit with default scale `(1,1,1)`. No-op when the raycast misses.

**Done when**
- [ ] New object appears under the cursor and is added to `SceneData.Objects`.
- [ ] Scene becomes dirty; overlay count increments.

---

### E3-T06 — Placeholder quad renderer

**Story:** E3-US3 · **Depends on:** E3-T04 · **Size:** M

Extend the placeholder renderer with a vertical unit quad for sprites, oriented to face the camera (billboard) by default. Keep the billboard maths in one place — E5 makes it configurable, and E8 may draw a real texture on this quad.

**Done when**
- [ ] Sprite placeholders visually distinct from mesh cubes.
- [ ] Quad faces the camera as it orbits.

---

### E3-T07 — Place sprite action

**Story:** E3-US3 · **Depends on:** E3-T02, E3-T06 · **Size:** S

A separate key from mesh placement adds a `kind: sprite` object at the ground hit, storing a world-space transform.

**Done when**
- [ ] Sprite object added with correct kind and world position.
- [ ] Binding listed in the overlay help.

## Selection

### E3-T08 — Object bounds and ray picking

**Story:** E3-US4 · **Depends on:** E3-T03 · **Size:** L

Add `Editing/ObjectPicker.cs` computing a `BoundingBox` per object from its transform, then testing the cursor ray against each and choosing the nearest hit. Simple per-object iteration is fine at MVP scale; note in code that spatial indexing is a later concern.

**Done when**
- [ ] Clicking an object selects it, including when objects overlap on screen (nearest wins).
- [ ] Clicking empty space produces no hit.
- [ ] Picking works from any camera angle and zoom level.

---

### E3-T09 — Selection state and highlight

**Story:** E3-US4 · **Depends on:** E3-T08 · **Size:** M

Track the selected object id in `EditorSceneState` and draw a wireframe bounding box around it. Selection must survive unrelated scene mutations and clear automatically if the selected object disappears.

**Done when**
- [ ] Exactly one object can be selected at a time.
- [ ] Highlight follows the object as it moves.
- [ ] Selection clears when the selected object is deleted.

## Transform editing

### E3-T10 — Keyboard nudge

**Story:** E3-US5 · **Depends on:** E3-T09 · **Size:** M

Arrow keys move the selection on the X/Z plane relative to world axes; a modifier switches to Y. Default step `1.0`, with Shift for `0.1`. Move in discrete steps on key press rather than continuous per-frame drift, so placement stays predictable.

**Done when**
- [ ] X/Z movement via arrows, Y via modifier.
- [ ] Coarse and fine step sizes both work.
- [ ] Transform updates in the model and renders the same frame.

---

### E3-T11 — Command input overlay

**Story:** E3-US6 · **Depends on:** E2-T10 · **Size:** M

Add a single-line text input toggled by a key (e.g. `/` or Enter) that captures typed characters, supports backspace, submits on Enter, and cancels on Escape. While the input is active, editing shortcuts must be suppressed so typing does not also nudge objects.

**Done when**
- [ ] Input captures text and renders it in the overlay.
- [ ] Editing keybindings are disabled while typing.
- [ ] Escape cancels without applying anything.

---

### E3-T12 — `pos` command parser

**Story:** E3-US6 · **Depends on:** E3-T11 · **Size:** M

Parse `pos <x> <y> <z>` and apply it to the selection. Parse with `CultureInfo.InvariantCulture` — required because `InvariantGlobalization` is enabled. Report unparseable input in the overlay instead of throwing.

**Done when**
- [ ] Valid input sets the exact position.
- [ ] Invalid input shows an error message and changes nothing.
- [ ] Parsing is culture-invariant.

---

### E3-T13 — Delete selection

**Story:** E3-US7 · **Depends on:** E3-T09 · **Size:** S

Delete key removes the selected object, clears selection, and marks the scene dirty. Ignore the key when nothing is selected.

**Done when**
- [ ] Object removed from `SceneData.Objects`.
- [ ] Selection cleared and scene dirty.

## Overlay integration

### E3-T14 — Show object count and selected id

**Story:** E3-US8 · **Depends on:** E3-T09 · **Size:** S

Fill the overlay slot left by E2-T10 with total object count, the selected id, and its kind and position. This doubles as the primary debugging aid for the rest of the epics.

**Done when**
- [ ] Count and selection info update live.
- [ ] Shows a clear "no selection" state.

---

### E3-T15 — Tab-cycle selection

**Story:** E3-US8 · **Depends on:** E3-T14 · **Size:** S

Tab selects the next object in list order, wrapping around; Shift+Tab goes back. Useful for reaching objects hidden behind others before real gizmos exist.

**Done when**
- [ ] Tab cycles forward and wraps.
- [ ] Works with an empty scene (no crash, no selection).
