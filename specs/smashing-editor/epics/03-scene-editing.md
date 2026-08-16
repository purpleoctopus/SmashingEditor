# Epic E3 — Scene editing

**Priority:** MVP  
**Status:** Complete — see [../tasks/03-scene-editing.md](../tasks/03-scene-editing.md) for verification evidence.  
**Depends on:** E2  
**Outcome:** Authors add, select, move, and remove mesh/sprite placeholders in the viewport.  
**Tasks:** [../tasks/03-scene-editing.md](../tasks/03-scene-editing.md)

Placeholders are what MVP renders, and they remain the permanent fallback for an asset that cannot be loaded. Real sprites and models arrive in [E8](./08-asset-preview.md), which replaces the visuals without changing the editing model built here.

## User stories

### E3-US1 — In-memory scene

**As a** level designer  
**I want** edits held in memory  
**So that** I can work before saving.

**Acceptance criteria**

- [x] Editor owns `SceneData` (empty default or sample load).
- [x] Mutations update model immediately.
- [x] Dirty flag when differs from last saved file.

---

### E3-US2 — Place mesh placeholder

**As a** level designer  
**I want** to add a mesh object on the ground plane  
**So that** I can block out 3D props.

**Acceptance criteria**

- [x] Action spawns `kind: mesh` with unique generated `id`.
- [x] Position from raycast to `groundY`.
- [x] Renders as distinct colored cube (1×1×1 default).

---

### E3-US3 — Place sprite placeholder

**As a** level designer  
**I want** to add a sprite object  
**So that** I can block out 2D elements in a 2.5D layout.

**Acceptance criteria**

- [x] Separate action spawns `kind: sprite`.
- [x] Renders as quad/billboard distinct from mesh.
- [x] World-space transform stored in JSON.

---

### E3-US4 — Select object

**As a** level designer  
**I want** to click to select  
**So that** I can edit one object at a time.

**Acceptance criteria**

- [x] Left-click picks nearest object under cursor.
- [x] Visible selection highlight.
- [x] Single selection (E3). Multi-select is [E13](./13-authoring-speed.md).
- [x] Clicking empty space clears the selection (gizmo hits do not).

---

### E3-US5 — Move with keyboard

**As a** level designer  
**I want** arrow-key nudging  
**So that** I can position objects precisely.

**Acceptance criteria**

- [x] Arrows move on X/Z; modifier for Y.
- [x] Step size default 1.0; shift for 0.1 (or documented).
- [x] Updates `SceneData` same frame.

---

### E3-US6 — Numeric position input

**As a** level designer  
**I want** to type coordinates  
**So that** I can set exact positions.

**Acceptance criteria**

- [x] MVP: command line e.g. `pos 1.5 0 -2` in overlay input.
- [x] Invalid input rejected with feedback.
- [x] Parsing uses `CultureInfo.InvariantCulture` (required by `InvariantGlobalization`).

---

### E3-US7 — Delete selection

**As a** level designer  
**I want** Delete to remove the selected object  
**So that** I can fix mistakes.

**Acceptance criteria**

- [x] Object removed from `objects`; selection cleared; scene dirty.

---

### E3-US8 — Selection summary

**As a** level designer  
**I want** object count and selected id in the overlay  
**So that** I know scene contents at a glance.

**Acceptance criteria**

- [x] Overlay shows count + selected `id`.
- [x] Optional Tab to cycle selection.

---

### E3-US9 — Translate gizmo

**As a** level designer  
**I want** to drag X/Y/Z arrows on the selection  
**So that** I can move an object with the mouse instead of only nudging it.

**Acceptance criteria**

- [x] Selected object shows colour-coded arrows (X red, Y green, Z blue) at its origin.
- [x] Dragging an arrow moves the object only along that world axis.
- [x] Arrow size stays readable as the camera zooms; arrows draw on top of the object.
- [x] Clicking an arrow does not change which object is selected.
- [x] Releasing the mouse ends the drag; the scene is dirty.
- [x] Hovered and active axes are visually distinct.

## Definition of done (epic)

Place mesh + sprite, select, nudge or gizmo-drag, delete, see selection in overlay — all without saving yet.
