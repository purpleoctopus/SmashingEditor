# Tasks — E3: Scene editing

Epic: [../epics/03-scene-editing.md](../epics/03-scene-editing.md)

## Status: complete

All 15 tasks implemented in `SmashingEditor/SmashingEditor.App/`. Verified on .NET 10 / linux-x64:

- `dotnet build SmashingEditor.sln` — succeeds, 0 warnings (warnings-as-errors in force).
- `dotnet run --project SmashingEditor.App -- --screenshot <path>` — empty scene still captures a frame; overlay lists the new bindings.
- `dotnet run --project SmashingEditor.App -- --demo --screenshot <path>` — one orange cube at `(0, 0.5, 0)` and one cyan billboarded quad at `(2, 0.5, 0)`, with a yellow selection wireframe **and RGB translate arrows** on the sprite.

Deviations from the task text, all deliberate:

| Task | Deviation |
|------|-----------|
| E3-T01 | `SceneData` is not exposed at all, rather than exposed read-only: `Objects` is an `IReadOnlyList`, and every write goes through `EditorSceneState` so the dirty flag cannot be skipped. |
| E3-T04 / T06 | Placeholders are **centered** on the transform (cube/sphere/quad from −0.5 to 0.5). Ground-plane clicks store `GroundY + 0.5` so a new object still rests on the floor. |
| E3-T06 | Billboard is Y-axis (cylindrical), not spherical, so sprites stay vertical in a 2.5D view. Maths live in `ObjectTransform.BillboardWorld`. |
| E3-T08 | Picker returns no hit on empty space. Clearing the selection on that miss is E3-T19. |
| E3-T10 | Y nudge is **Ctrl+Up/Down**; Left/Right are ignored while Ctrl is held so a modifier cannot also slide on X. |
| — | Added `--demo` so placeholder rendering is verifiable without injecting input. `--screenshot` alone stays an empty scene for the E2/E7 baseline. |
| E3-T16–T18 | Translate gizmo added after the first E3 slice. Rotate/scale handles moved to [E13](../epics/13-authoring-speed.md). |
| — | Types under `Editing/` use the flat `SmashingEditor.App` namespace, matching `Viewport/`. |

## Scene state

### E3-T01 — `EditorSceneState` wrapper

**Story:** E3-US1 · **Depends on:** E2-T03 · **Size:** M

Add `Editing/EditorSceneState.cs` owning the current `SceneData`, the last-saved file path, and an `IsDirty` flag. All mutations go through this type so the dirty flag cannot be bypassed — E4 depends on it being trustworthy.

**Done when**
- [x] Starts with an empty scene named `untitled`.
- [x] Every mutating method sets `IsDirty`.
- [x] Direct external mutation of the `SceneData` instance is not possible (expose read-only access).

---

### E3-T02 — Unique object id generation

**Story:** E3-US2, E3-US3 · **Depends on:** E3-T01 · **Size:** S

Generate ids from a kind prefix plus the lowest unused counter, e.g. `mesh_01`, `sprite_03`. Must remain unique after deletions and after loading a file that already contains ids.

**Done when**
- [x] Ids are unique within the scene in all three cases: fresh, post-delete, post-load.
- [x] Ids are readable and stable in the JSON diff.

---

### E3-T03 — Cursor-to-ground raycast

**Story:** E3-US2 · **Depends on:** E2-T06 · **Size:** M

Add `Viewport/GroundPicker.cs` intersecting `EditorCamera.ScreenPointToRay` with the `Y = settings.groundY` plane. Handle the near-parallel case (camera looking along the plane) by returning no hit rather than a huge coordinate.

**Done when**
- [x] Returns a world position under the cursor on the ground plane.
- [x] Returns no hit when the ray is parallel to or points away from the plane.

---

## Placement

### E3-T04 — Placeholder cube renderer

**Story:** E3-US2 · **Depends on:** E2-T05 · **Size:** M

Add `Viewport/PlaceholderRenderer.cs` with a unit cube built once into a shared vertex/index buffer and drawn per object with a world matrix from the object's transform. Give meshes a distinct colour from sprites so the two kinds are separable at a glance.

**Done when**
- [x] Cube geometry allocated once, not per frame.
- [x] Position, rotation, and scale from the transform are all respected.

---

### E3-T05 — Place mesh action

**Story:** E3-US2 · **Depends on:** E3-T02, E3-T03, E3-T04 · **Size:** S

Bind a key (document it in the overlay) that adds a `kind: mesh` object at the ground raycast hit with default scale `(1,1,1)`. No-op when the raycast misses.

**Done when**
- [x] New object appears under the cursor and is added to `SceneData.Objects`.
- [x] Scene becomes dirty; overlay count increments.

---

### E3-T06 — Placeholder quad renderer

**Story:** E3-US3 · **Depends on:** E3-T04 · **Size:** M

Extend the placeholder renderer with a vertical unit quad for sprites, oriented to face the camera (billboard) by default. Keep the billboard maths in one place — E5 makes it configurable, and E8 may draw a real texture on this quad.

**Done when**
- [x] Sprite placeholders visually distinct from mesh cubes.
- [x] Quad faces the camera as it orbits.

---

### E3-T07 — Place sprite action

**Story:** E3-US3 · **Depends on:** E3-T02, E3-T06 · **Size:** S

A separate key from mesh placement adds a `kind: sprite` object at the ground hit, storing a world-space transform.

**Done when**
- [x] Sprite object added with correct kind and world position.
- [x] Binding listed in the overlay help.

## Selection

### E3-T08 — Object bounds and ray picking

**Story:** E3-US4 · **Depends on:** E3-T03 · **Size:** L

Add `Editing/ObjectPicker.cs` computing a `BoundingBox` per object from its transform, then testing the cursor ray against each and choosing the nearest hit. Simple per-object iteration is fine at MVP scale; note in code that spatial indexing is a later concern.

**Done when**
- [x] Clicking an object selects it, including when objects overlap on screen (nearest wins).
- [x] Clicking empty space produces no hit.
- [x] Picking works from any camera angle and zoom level.

---

### E3-T09 — Selection state and highlight

**Story:** E3-US4 · **Depends on:** E3-T08 · **Size:** M

Track the selected object id in `EditorSceneState` and draw a wireframe bounding box around it. Selection must survive unrelated scene mutations and clear automatically if the selected object disappears.

**Done when**
- [x] Exactly one object can be selected at a time.
- [x] Highlight follows the object as it moves.
- [x] Selection clears when the selected object is deleted.

## Transform editing

### E3-T10 — Keyboard nudge

**Story:** E3-US5 · **Depends on:** E3-T09 · **Size:** M

Arrow keys move the selection on the X/Z plane relative to world axes; a modifier switches to Y. Default step `1.0`, with Shift for `0.1`. Move in discrete steps on key press rather than continuous per-frame drift, so placement stays predictable.

**Done when**
- [x] X/Z movement via arrows, Y via modifier.
- [x] Coarse and fine step sizes both work.
- [x] Transform updates in the model and renders the same frame.

---

### E3-T11 — Command input overlay

**Story:** E3-US6 · **Depends on:** E2-T10 · **Size:** M

Add a single-line text input toggled by a key (e.g. `/` or Enter) that captures typed characters, supports backspace, submits on Enter, and cancels on Escape. While the input is active, editing shortcuts must be suppressed so typing does not also nudge objects.

**Done when**
- [x] Input captures text and renders it in the overlay.
- [x] Editing keybindings are disabled while typing.
- [x] Escape cancels without applying anything.

---

### E3-T12 — `pos` command parser

**Story:** E3-US6 · **Depends on:** E3-T11 · **Size:** M

Parse `pos <x> <y> <z>` and apply it to the selection. Parse with `CultureInfo.InvariantCulture` — required because `InvariantGlobalization` is enabled. Report unparseable input in the overlay instead of throwing.

**Done when**
- [x] Valid input sets the exact position.
- [x] Invalid input shows an error message and changes nothing.
- [x] Parsing is culture-invariant.

---

### E3-T13 — Delete selection

**Story:** E3-US7 · **Depends on:** E3-T09 · **Size:** S

Delete key removes the selected object, clears selection, and marks the scene dirty. Ignore the key when nothing is selected.

**Done when**
- [x] Object removed from `SceneData.Objects`.
- [x] Selection cleared and scene dirty.

## Overlay integration

### E3-T14 — Show object count and selected id

**Story:** E3-US8 · **Depends on:** E3-T09 · **Size:** S

Fill the overlay slot left by E2-T10 with total object count, the selected id, and its kind and position. This doubles as the primary debugging aid for the rest of the epics.

**Done when**
- [x] Count and selection info update live.
- [x] Shows a clear "no selection" state.

---

### E3-T15 — Tab-cycle selection

**Story:** E3-US8 · **Depends on:** E3-T14 · **Size:** S

Tab selects the next object in list order, wrapping around; Shift+Tab goes back. Useful for reaching objects hidden behind others before real gizmos exist.

**Done when**
- [x] Tab cycles forward and wraps.
- [x] Works with an empty scene (no crash, no selection).

## Translate gizmo

Added after E3's first slice: keyboard nudge is too coarse for placing props by eye. Rotate and scale handles are [E13](../epics/13-authoring-speed.md). This slice is a **translate** gizmo only.

### E3-T16 — Draw world-axis arrows on the selection

**Story:** E3-US9 · **Depends on:** E3-T09 · **Size:** M

Add `Viewport/TranslateGizmo.cs`. Draw RGB arrows at the selected object's origin, scaled by camera distance so they stay a usable size when zoomed. Draw without depth so a mesh cannot swallow its own handles. Conventional colours: X red, Y green, Z blue.

**Done when**
- [x] Arrows appear only when something is selected.
- [x] Size is stable across zoom; they remain clickable at the default camera and when zoomed in.
- [x] Geometry is allocated once, not per frame.

---

### E3-T17 — Pick an axis under the cursor

**Story:** E3-US9 · **Depends on:** E3-T16 · **Size:** M

Hit-test the cursor ray against a cylinder around each arrow, using a pick radius that scales with the same size as the draw. When several axes are close (looking toward a corner), the nearest to the ray wins. Hovered axis is highlighted.

**Done when**
- [x] Hovering an arrow highlights it without moving the object.
- [x] A click on an arrow does not re-pick a different object behind it.

---

### E3-T18 — Drag along the chosen axis

**Story:** E3-US9 · **Depends on:** E3-T17 · **Size:** M

On press, record the object position and the axis parameter at the cursor. While held, project the cursor ray onto that world axis and write the new position through `EditorSceneState` so the dirty flag stays honest. Looking nearly along the axis (parallel ray) must hold the last good position rather than jumping. Mouse-up ends the drag.

**Done when**
- [x] Dragging X/Y/Z moves only that component.
- [x] The object does not jump on mouse-down.
- [x] Orbit (RMB) and pan (MMB) still work during a drag.
- [x] Overlay lists the binding.

---

### E3-T19 — Click empty space to deselect

**Story:** E3-US4 · **Depends on:** E3-T08, E3-T18 · **Size:** S

Moved from E6-T10. A left-click that hits no object and no gizmo axis clears the selection. Camera uses RMB/MMB, so an LMB press-release on empty ground is unambiguous.

**Done when**
- [x] Clicking empty space clears selection.
- [x] Clicking a gizmo arrow does not clear selection.
- [x] Orbit and pan do not clear selection.
