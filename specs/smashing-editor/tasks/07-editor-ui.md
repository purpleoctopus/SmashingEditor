# Tasks — E7: Editor chrome (menus)

Epic: [../epics/07-editor-ui.md](../epics/07-editor-ui.md)

ImGui is already in App (E6). This epic adds a main menu bar and wires it to existing command/state APIs. Command overlay is **not** removed.

## Menu bar

### E7-T01 — Main menu bar chrome

**Story:** E7-US1 · **Depends on:** E6-T06 · **Size:** M

Draw `ImGui.BeginMainMenuBar()` every frame with File, Edit, and Object. Measure bar height and offset picking, camera screen-to-ray, status overlay, and side lists so they do not sit under the bar. `WantCaptureMouse` over the bar already blocks viewport input; still keep a layout gap so the 3D view is not covered.

**Done when**
- [ ] Bar is visible and does not cover overlay text or steal world clicks intended for the viewport below it.
- [ ] Window resize keeps the bar full width.

---

### E7-T02 — File menu actions

**Story:** E7-US2 · **Depends on:** E7-T01, E4-T12 · **Size:** M

Wire **Open…**, **Save**, **Save All**, **New…**, **New World**, **Save As…**, **Export JSON…**, **Quit** to `WorldFileCommands` / `EditorGame.Exit`. Show native OS file/folder dialogs for path-picking items (editor is JIT). If a dialog cannot run, fall back to opening the command overlay with `open `, `new `, `saveas `, or `export ` prefilled (including last-folder, as Ctrl+O does today).

**Done when**
- [ ] Every File item has the same effect as the matching command/shortcut, including unsaved-change guards.
- [ ] Dialog failure still leaves the editor usable.

---

## Edit / undo

### E7-T03 — Undo/redo stack

**Story:** E7-US3 · **Depends on:** E3-T01 · **Size:** L

Record reversible scene mutations in App (not Core). One entry per discrete user action (place, delete, gizmo-drag end, inspector commit, command that touches the scene). Opening or switching worlds must not undo into a different file. Inspector drags should coalesce (one undo step per drag, not per pixel).

**Done when**
- [ ] Undo/redo restores objects, selection, and dirty flags correctly.
- [ ] World switch / open resets the stack.
- [ ] Covered by `--world-selftest` (or an equivalent App self-test) for place → undo → redo.

---

### E7-T04 — Edit menu

**Story:** E7-US3 · **Depends on:** E7-T03 · **Size:** S

**Undo**, **Redo**, **Delete**. Shortcuts `Ctrl+Z`, `Ctrl+Y` / `Ctrl+Shift+Z`, `Delete`. Disable Undo/Redo when the stack is empty. Do not steal these keys while ImGui text fields are focused.

**Done when**
- [ ] Menu and shortcuts stay in sync.
- [ ] Delete still no-ops when nothing is selected.

---

## Object menu

### E7-T05 — Add Primitive → Cube

**Story:** E7-US4 · **Depends on:** E7-T01, E3-T03 · **Size:** S

Menu item places the existing cube mesh placeholder (same as the `1` key), in front of the camera on the ground plane if the cursor has no ground hit.

**Done when**
- [ ] Cube from the menu matches a `1`-key place (kind, default transform, selection, dirty).

---

### E7-T06 — Add Primitive → Sphere

**Story:** E7-US4 · **Depends on:** E7-T05 · **Size:** M

Add a sphere placeholder. Keep `kind: mesh`. Persist an additive optional shape hint on the object (default cube so existing worlds are unchanged) and draw a UV-sphere in `PlaceholderRenderer` when set. Round-trip through world files and JSON. Do not bump `version`.

**Done when**
- [ ] Sphere is distinguishable from a cube in the viewport.
- [ ] Reopen after save still draws a sphere.
- [ ] Existing cube worlds load unchanged.

---

### E7-T07 — Add Sprite

**Story:** E7-US4 · **Depends on:** E7-T01, E3-T04 · **Size:** S

Menu item places the existing sprite placeholder (same as the `2` key), same placement rule as E7-T05.

**Done when**
- [ ] Sprite from the menu matches a `2`-key place.

---

### E7-T08 — Import Mesh stub (E9)

**Story:** E7-US4 · **Depends on:** E7-T01 · **Size:** S

Add **Object → Import Mesh…** to the menu. Disable it (tooltip “Scheduled for E9”) or, if clicked, only show overlay feedback that import lands in [E9](../epics/09-asset-import.md). Do not copy files, touch `Content.mgcb`, or parse models.

**Done when**
- [ ] Item is visible and cannot be mistaken for a working importer.
- [ ] No asset files are written.

---

## Docs and shortcuts

### E7-T09 — Overlay help and README

**Story:** E7-US1 · **Depends on:** E7-T02, E7-T04, E7-T07 · **Size:** S

Document the menu bar, File/Edit/Object items, and that `/` commands still exist. List new shortcuts. Note Import Mesh is E9.

**Done when**
- [ ] `SmashingEditor/README.md` editor-controls table is accurate.
- [ ] Status overlay help mentions the menu bar.
