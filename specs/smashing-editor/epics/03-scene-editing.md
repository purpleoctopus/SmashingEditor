# Epic E3 — Scene editing

**Priority:** MVP  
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

- [ ] Editor owns `SceneData` (empty default or sample load).
- [ ] Mutations update model immediately.
- [ ] Dirty flag when differs from last saved file.

---

### E3-US2 — Place mesh placeholder

**As a** level designer  
**I want** to add a mesh object on the ground plane  
**So that** I can block out 3D props.

**Acceptance criteria**

- [ ] Action spawns `kind: mesh` with unique generated `id`.
- [ ] Position from raycast to `groundY`.
- [ ] Renders as distinct colored cube (1×1×1 default).

---

### E3-US3 — Place sprite placeholder

**As a** level designer  
**I want** to add a sprite object  
**So that** I can block out 2D elements in a 2.5D layout.

**Acceptance criteria**

- [ ] Separate action spawns `kind: sprite`.
- [ ] Renders as quad/billboard distinct from mesh.
- [ ] World-space transform stored in JSON.

---

### E3-US4 — Select object

**As a** level designer  
**I want** to click to select  
**So that** I can edit one object at a time.

**Acceptance criteria**

- [ ] Left-click picks nearest object under cursor.
- [ ] Visible selection highlight.
- [ ] Single selection (MVP).

---

### E3-US5 — Move with keyboard

**As a** level designer  
**I want** arrow-key nudging  
**So that** I can position objects precisely.

**Acceptance criteria**

- [ ] Arrows move on X/Z; modifier for Y.
- [ ] Step size default 1.0; shift for 0.1 (or documented).
- [ ] Updates `SceneData` same frame.

---

### E3-US6 — Numeric position input

**As a** level designer  
**I want** to type coordinates  
**So that** I can set exact positions.

**Acceptance criteria**

- [ ] MVP: command line e.g. `pos 1.5 0 -2` in overlay input.
- [ ] Invalid input rejected with feedback.
- [ ] Parsing uses `CultureInfo.InvariantCulture` (required by `InvariantGlobalization`).

---

### E3-US7 — Delete selection

**As a** level designer  
**I want** Delete to remove the selected object  
**So that** I can fix mistakes.

**Acceptance criteria**

- [ ] Object removed from `objects`; selection cleared; scene dirty.

---

### E3-US8 — Selection summary

**As a** level designer  
**I want** object count and selected id in the overlay  
**So that** I know scene contents at a glance.

**Acceptance criteria**

- [ ] Overlay shows count + selected `id`.
- [ ] Optional Tab to cycle selection.

## Definition of done (epic)

Place mesh + sprite, select, nudge, delete, see selection in overlay — all without saving yet.
