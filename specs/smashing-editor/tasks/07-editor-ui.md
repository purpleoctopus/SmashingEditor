# Tasks — E7: Editor chrome (menus)

Epic: [../epics/07-editor-ui.md](../epics/07-editor-ui.md)

ImGui is already in App (E6). This epic adds a main menu bar and wires it to existing command/state APIs. The command overlay has been removed; leftover verbs live on View / Settings.

## Menu bar

### E7-T01 — Main menu bar chrome

**Story:** E7-US1 · **Depends on:** E6-T06 · **Size:** M

Draw `ImGui.BeginMainMenuBar()` every frame with File, Edit, Object, View, and Settings. Measure bar height and offset picking, camera screen-to-ray, status overlay, and side lists so they do not sit under the bar. `WantCaptureMouse` over the bar already blocks viewport input; still keep a layout gap so the 3D view is not covered.

**Done when**
- [x] Bar is visible and does not cover overlay text or steal world clicks intended for the viewport below it.
- [x] Window resize keeps the bar full width.

---

### E7-T02 — File menu actions

**Story:** E7-US2 · **Depends on:** E7-T01, E4-T12 · **Size:** M

Wire **Open…**, **Save**, **Save All**, **New…**, **New World**, **Save As…**, **Export JSON…**, **Quit** to `WorldFileCommands` / `EditorGame.Exit`. Show native OS file/folder dialogs for path-picking items (editor is JIT). If a dialog cannot run, fall back to an ImGui path prompt. Unsaved Open/New/Quit (and window close) uses Save / Discard / Cancel. Escape does not quit. **Save** / **Ctrl+S** on an untitled session is **Save As** (pick a project folder).

**Done when**
- [x] Every File item has the same effect as the matching command/shortcut, including unsaved-change guards.
- [x] Dialog failure still leaves the editor usable.

---

## Edit / undo

### E7-T03 — Undo/redo stack

**Story:** E7-US3 · **Depends on:** E3-T01 · **Size:** L

Record reversible scene mutations in App (not Core). One entry per discrete user action (place, delete, gizmo-drag end, inspector commit, command that touches the scene). Opening or switching worlds must not undo into a different file. Inspector drags should coalesce (one undo step per drag, not per pixel).

**Done when**
- [x] Undo/redo restores objects, selection, and dirty flags correctly.
- [x] World switch / open resets the stack.
- [x] Covered by `--world-selftest` (or an equivalent App self-test) for place → undo → redo.

---

### E7-T04 — Edit menu

**Story:** E7-US3 · **Depends on:** E7-T03 · **Size:** S

**Undo**, **Redo**, **Delete**. Shortcuts `Ctrl+Z`, `Ctrl+Y` / `Ctrl+Shift+Z`, `Delete`. Disable Undo/Redo when the stack is empty. Do not steal these keys while ImGui text fields are focused.

**Done when**
- [x] Menu and shortcuts stay in sync.
- [x] Delete still no-ops when nothing is selected.

---

## Object menu

### E7-T05 — Add Primitive → Cube

**Story:** E7-US4 · **Depends on:** E7-T01, E3-T03 · **Size:** S

Menu item places the existing cube mesh placeholder, in front of the camera on the ground plane if the cursor has no ground hit.

**Done when**
- [x] Cube from the menu places a mesh (kind, default transform, selection, dirty).

---

### E7-T06 — Add Primitive → Sphere

**Story:** E7-US4 · **Depends on:** E7-T05 · **Size:** M

Add a sphere placeholder. Keep `kind: mesh`. Persist an additive optional shape hint on the object (default cube so existing worlds are unchanged) and draw a UV-sphere in `PlaceholderRenderer` when set. Round-trip through world files and JSON. Do not bump `version`.

**Done when**
- [x] Sphere is distinguishable from a cube in the viewport.
- [x] Reopen after save still draws a sphere.
- [x] Existing cube worlds load unchanged.

---

### E7-T07 — Add Sprite

**Story:** E7-US4 · **Depends on:** E7-T01, E3-T04 · **Size:** S

Menu item places the existing sprite placeholder, same placement rule as E7-T05.

**Done when**
- [x] Sprite from the menu places a sprite (kind, default transform, selection, dirty).

---

### E7-T08 — Import Mesh stub (E9)

**Story:** E7-US4 · **Depends on:** E7-T01 · **Size:** S

Add **Object → Import Mesh…** to the menu. Disable it (tooltip “Scheduled for E9”) or, if clicked, only show overlay feedback that import lands in [E9](../epics/09-asset-import.md). Do not copy files, touch `Content.mgcb`, or parse models.

**Done when**
- [x] Item is visible and cannot be mistaken for a working importer.
- [x] No asset files are written.

---

## Docs and shortcuts

### E7-T09 — Overlay help and README

**Story:** E7-US1 · **Depends on:** E7-T02, E7-T04, E7-T07, E7-T10, E7-T11 · **Size:** S

Document the menu bar (File / Edit / Object / View / Settings). There is no command overlay and no key-binding cheat sheet on the HUD. List remaining shortcuts. Note Import Mesh is E9.

**Done when**
- [x] `SmashingEditor/README.md` editor-controls table is accurate.
- [x] Status overlay shows file/scene/camera/selection plus transient messages only.

---

## View / Settings

### E7-T10 — View menu

**Story:** E7-US5 · **Depends on:** E7-T01, E5 · **Size:** S

**Free Camera**, **Scene Camera Preset**, **Capture Camera Preset**, **Replace Camera Preset**, **Ground Y**. Same mutations as the old `V` / `camerapreset` / `ground` verbs.

**Done when**
- [x] Camera toggle matches the `V` key.
- [x] Ground Y commits through `EditorSceneState` (undoable).

---

### E7-T11 — Settings menu

**Story:** E7-US6 · **Depends on:** E7-T01, E6 · **Size:** S

**Grid size**, **Orbit speed**, **Load Manifest…**, **Clear Manifest**. Native JSON dialog for load; ImGui path prompt if no dialog tool.

**Done when**
- [x] Grid rebuilds when cell size commits.
- [x] Manifest load/clear matches the former `manifest` verb.
