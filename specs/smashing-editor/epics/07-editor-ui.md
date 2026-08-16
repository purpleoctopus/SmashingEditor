# Epic E7 — Editor chrome (menus)

**Priority:** Should  
**Depends on:** E4, E6 (ImGui in App)  
**Outcome:** A top-of-viewport menu bar (File / Edit / Object / View / Settings) is the primary UI. There is no command overlay.  
**Tasks:** [../tasks/07-editor-ui.md](../tasks/07-editor-ui.md)

This epic occupies the old E7 slot in the delivery order. AOT publishing moved to [E12](./12-aot-publishing.md) so E8/E9 task IDs stay stable. Asset browser is [E10](./10-asset-browser.md). Lighting & effects preview is [E11](./11-lighting-and-effects-preview.md).

## User stories

### E7-US1 — Menu bar on the viewport

**As a** level designer  
**I want** a File / Edit / Object / View / Settings menu bar across the top of the editor  
**So that** I do not have to memorize overlay commands for everyday work.

**Acceptance criteria**

- [x] ImGui main menu bar is always visible at the top of the window.
- [x] 3D picking, gizmos, and the status overlay sit below the bar (clicks on the bar never select in the world).
- [x] Keyboard shortcuts listed in the menus still work when ImGui does not want the keyboard.

---

### E7-US2 — File menu

**As a** level designer  
**I want** Open, Save, Save All, New, and related items in **File**  
**So that** project I/O matches a normal desktop tool.

**Acceptance criteria**

- [x] **Open…** — world file or `.csproj` (native file dialog; ImGui path prompt if no dialog tool). Unsaved Open/New offers Save / Discard / Cancel.
- [x] **Save** / **Save All** — current world / every dirty world. If no project is open yet (untitled), same folder picker as **Save As…**.
- [x] **New…** — scaffold a world project (folder or `.csproj`), including a default `editor.profile.json` and empty `assets/`.
- [x] **New World** — in-memory extra world in the open project (`newworld`).
- [x] **Save As…** / **Export JSON…** — same meaning as `saveas` / `export`.
- [x] **Quit** — prompts Save / Discard / Cancel when the project is dirty (window close too).
- [x] Unsaved-change prompts already used by E4 still apply.
- [x] Each item calls the existing `WorldFileCommands` / `EditorSceneState` path — no second persistence stack.

---

### E7-US3 — Edit menu (undo / redo)

**As a** level designer  
**I want** Undo and Redo  
**So that** a bad nudge or delete is not a reload from disk.

**Acceptance criteria**

- [x] **Undo** / **Redo** reverse and reapply scene mutations (place, delete, transform, inspector fields, kind, tags, ground, camera preset).
- [x] Open / switch world / load from disk clears or snapshots the stack so undo cannot resurrect a previous file.
- [x] Save does not clear the stack.
- [x] Menu items and `Ctrl+Z` / `Ctrl+Y` (and `Ctrl+Shift+Z`) stay in sync and disable when empty.
- [x] **Delete** in Edit matches the existing Delete key.

---

### E7-US4 — Object menu

**As a** level designer  
**I want** to add primitives and sprites from a menu  
**So that** placement is discoverable from the menu, not hidden on number keys.

**Acceptance criteria**

- [x] **Add Primitive → Cube** — same as today's mesh placeholder (`kind: mesh`, cube preview).
- [x] **Add Primitive → Sphere** — mesh placeholder with a sphere preview; the shape survives save/reopen.
- [x] **Add Sprite** — same as today's sprite placeholder.
- [x] New objects appear on the ground in front of the camera (or under the cursor if a ground hit exists) and become the selection.
- [x] **Import Mesh…** is visible in the menu but **not implemented**: disabled or a one-line “comes in E9” message. Do not invent a second importer here.

---

### E7-US5 — View menu

**As a** level designer  
**I want** camera and ground controls in **View**  
**So that** I can switch presets and set the ground plane without a command prompt.

**Acceptance criteria**

- [x] **Free Camera** / **Scene Camera Preset** — same as `V`.
- [x] **Capture Camera Preset** / **Replace Camera Preset** — write `settings.camera` (replace overwrites an existing preset).
- [x] **Ground Y** — numeric field; commit on deactivate.

---

### E7-US6 — Settings menu

**As a** level designer  
**I want** editor prefs and the asset manifest in **Settings**  
**So that** grid size, orbit speed, and the id list are discoverable.

**Acceptance criteria**

- [x] **Grid size** / **Orbit speed** — numeric fields; persist in editor settings.
- [x] **Load Manifest…** — native JSON dialog (ImGui path prompt if no dialog tool).
- [x] **Clear Manifest** — unloads the current list.

---

## Out of scope

- Rotate/scale gizmos, multi-select, object list, copy/paste — moved to [E13](./13-authoring-speed.md).
- Actually importing models or writing `Content.mgcb` — [E9](./09-asset-import.md).

## Definition of done (epic)

File, Edit, Object, View, and Settings menus drive the same mutations as the former overlay commands. Undo/redo works across inspector and viewport edits. Import Mesh is scheduled, not faked. There is no text command prompt.
