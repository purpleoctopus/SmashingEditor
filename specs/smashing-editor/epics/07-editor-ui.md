# Epic E7 — Editor chrome (menus)

**Priority:** Should  
**Depends on:** E4, E6 (ImGui in App)  
**Outcome:** A top-of-viewport menu bar is the primary UI for file, edit, and object actions. The command overlay remains as a fallback, not the only way to work.  
**Tasks:** [../tasks/07-editor-ui.md](../tasks/07-editor-ui.md)

This epic occupies the old E7 slot in the delivery order. AOT publishing moved to [E10](./10-aot-publishing.md) so E8/E9 task IDs stay stable.

## User stories

### E7-US1 — Menu bar on the viewport

**As a** level designer  
**I want** a File / Edit / Object menu bar across the top of the editor  
**So that** I do not have to memorize overlay commands for everyday work.

**Acceptance criteria**

- [ ] ImGui main menu bar is always visible at the top of the window.
- [ ] 3D picking, gizmos, and the status overlay sit below the bar (clicks on the bar never select in the world).
- [ ] Keyboard shortcuts listed in the menus still work when ImGui does not want the keyboard.

---

### E7-US2 — File menu

**As a** level designer  
**I want** Open, Save, Save All, New, and related items in **File**  
**So that** project I/O matches a normal desktop tool.

**Acceptance criteria**

- [ ] **Open…** — world file or `.csproj` (native file dialog; command `open <path>` remains as fallback).
- [ ] **Save** / **Save All** — current world / every dirty world.
- [ ] **New…** — scaffold a world project (folder or `.csproj`).
- [ ] **New World** — in-memory extra world in the open project (`newworld`).
- [ ] **Save As…** / **Export JSON…** — same meaning as `saveas` / `export`.
- [ ] **Quit** — same as Esc when the command line is closed.
- [ ] Unsaved-change prompts already used by E4 still apply.
- [ ] Each item calls the existing `WorldFileCommands` / `EditorSceneState` path — no second persistence stack.

---

### E7-US3 — Edit menu (undo / redo)

**As a** level designer  
**I want** Undo and Redo  
**So that** a bad nudge or delete is not a reload from disk.

**Acceptance criteria**

- [ ] **Undo** / **Redo** reverse and reapply scene mutations (place, delete, transform, inspector fields, kind, tags, ground, camera preset).
- [ ] Open / switch world / load from disk clears or snapshots the stack so undo cannot resurrect a previous file.
- [ ] Save does not clear the stack.
- [ ] Menu items and `Ctrl+Z` / `Ctrl+Y` (and `Ctrl+Shift+Z`) stay in sync and disable when empty.
- [ ] **Delete** in Edit matches the existing Delete key.

---

### E7-US4 — Object menu

**As a** level designer  
**I want** to add primitives and sprites from a menu  
**So that** placement is discoverable without the `1` / `2` keys.

**Acceptance criteria**

- [ ] **Add Primitive → Cube** — same as today's mesh placeholder (`kind: mesh`, cube preview).
- [ ] **Add Primitive → Sphere** — mesh placeholder with a sphere preview; the shape survives save/reopen.
- [ ] **Add Sprite** — same as today's sprite placeholder.
- [ ] New objects appear on the ground in front of the camera (or under the cursor if a ground hit exists) and become the selection.
- [ ] **Import Mesh…** is visible in the menu but **not implemented**: disabled or a one-line “comes in E9” message. Do not invent a second importer here.

---

## Out of scope

- Rotate/scale gizmos, multi-select, hierarchy tree, copy/paste (still [backlog](../backlog.md)).
- Replacing the command overlay entirely — leftover verbs (`ground`, `layer`, `manifest`, `camspeed`, …) stay until later epics grow menus for them.
- Actually importing models or writing `Content.mgcb` — [E9](./09-asset-import.md).

## Definition of done (epic)

File, Edit, and Object menus drive the same mutations as today's shortcuts and commands. Undo/redo works across inspector and viewport edits. Import Mesh is scheduled, not faked.
