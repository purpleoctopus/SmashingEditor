# Tasks — E10: Asset browser

Epic: [../epics/10-asset-browser.md](../epics/10-asset-browser.md) · Design: [../asset-browser.md](../asset-browser.md)

## Status: complete

Depends on E8 profile + E9 staging. Do **E10-T01** first so later panels have a dock host. **E10-T05** can land independently (import destination) if docking is not ready.

### E10-T01 — Docking host over the viewport

**Story:** E10-US3 · **Depends on:** E7-T01 · **Size:** M

Enable ImGui docking (`ImGuiConfigFlags.DockingEnable`). Each frame, a dock host below the menu bar with `PassthruCentralNode` so the MonoGame 3D view stays in the middle and panels occupy edges. Confirm `ImGui.NET` 1.91.x already ships the docking API (no extra package). Do not open a second `GameWindow`.

**Done when**
- [x] Inspector and a dummy panel can dock to edges without covering the whole backbuffer.
- [x] Viewport orbit/pick still work in the uncovered centre (`WantCaptureMouse` on docked panels only).

---

### E10-T02 — Inspector default: floating

**Story:** E10-US3 · **Depends on:** E10-T01 · **Size:** S

First-run layout: Inspector is an undocked ImGui window (current size/position is fine). Persist imgui.ini next to editor settings (or the existing settings file if that already stores UI). **View → Inspector** toggles visibility.

**Done when**
- [x] Fresh settings: Inspector is floating, not stuck to an edge.
- [x] Dragging its title bar onto an edge docks it; dragging out undocks it.
- [x] Restart restores the last dock/float state.

---

### E10-T03 — Assets panel lists `assetRoot`

**Story:** E10-US1 · **Depends on:** E10-T01, E8-T03 · **Size:** M

New `AssetsPanel` (App only). First-run: docked to the **bottom**. Tree of directories then files; skip `.*`, `bin/`, `obj/`, and `*.mgcb`. Missing profile: one line of explanation. Use `AssetPathSafety` so listed paths stay inside the root. **View → Assets** toggles visibility.

**Done when**
- [x] Sample `samples/world/assets` shows `decals/` and `props/` and their files.
- [x] No profile: panel does not enumerate `$HOME` or the editor folder.

---

### E10-T04 — New Folder and New File

**Story:** E10-US2 · **Depends on:** E10-T03 · **Size:** M

Buttons or context menu on the selected directory. ImGui name prompt. Create directory or a 0-byte file. Refuse empty names, existing names, and anything that is not a single segment. Refresh the tree.

**Done when**
- [x] New folder appears in the tree and on disk under `assetRoot`.
- [x] New empty file appears the same way.
- [x] `../secret` and `a/b` as names are refused.
- [x] World file bytes unchanged.

---

### E10-T05 — Import copies into the asset root

**Story:** E10-US4 · **Depends on:** E9-T03 · **Size:** S

Stop the destination folder dialog / `ImportDest` prompt. `AssetStager.TryPlan` with a null destination copies into `ResolvedAssetRoot`. In-root files still reuse in place. Explicit destination remains on the API for tests, unused by the import UI.

**Done when**
- [x] Import Mesh/Sprite and file-drop never open a folder picker.
- [x] Outside `box.glb` becomes `assets/box.glb` and asset string `box`.
- [x] Existing `assets/box.glb` still refuses overwrite.
- [x] Self-tests updated (`AssetSelfTest`, `EditorSessionSelfTest`).

---

### E10-T06 — Refresh after import and create

**Story:** E10-US1 · **Depends on:** E10-T03, E10-T05 · **Size:** S

After a successful import or E10-T04 create, rebuild the tree without restarting. Optional: refresh when the panel is focused if the folder changed on disk (no file watcher required).

**Done when**
- [x] Importing a PNG shows it in Assets on the next frame.

---

### E10-T07 — Browser and docking self-test notes

**Story:** E10-US2 · **Depends on:** E10-T04 · **Size:** S

`--world-selftest` covers create-folder/create-file path safety and import-to-root. Docking layout is a screenshot/manual check (ImGui.ini is not asserted).

**Done when**
- [x] Unsafe names refused in the self-test.
- [x] Import-to-root assertions pass.

---

### E10-T08 — Flatten listing and drag-to-move

**Story:** E10-US1 · **Depends on:** E10-T03 · **Size:** S

Do not draw the `assetRoot` folder as a tree row — show its children. Drag a file or folder onto a folder (or the empty panel area for the root) to `AssetBrowser.TryMove`. Same inside-root / no-overwrite rules as create.

**Done when**
- [x] Sample listing shows `decals/` and `props/` at the top level, not nested under `assets`.
- [x] Move file/folder self-test covers success, no-op, into-self, overwrite, and root escape.

---

### E10-T09 — Context menu: create, rename, delete

**Story:** E10-US2 · **Depends on:** E10-T04, E10-T08 · **Size:** M

Remove the New Folder / New File toolbar buttons. Right-click empty space (or the empty hint) for create-in-root; right-click a folder to create inside it; right-click a file to create in its parent. Rename and delete on the clicked item (delete confirms; folders are recursive). `AssetBrowser.TryRename` / `TryDelete` stay inside `assetRoot`.

**Done when**
- [x] No New Folder / New File buttons on the Assets panel.
- [x] Rename and delete self-tests cover success, overwrite, unsafe names, and root escape.

---

### E10-T10 — Worlds panel and asset retarget

**Story:** E10-US1, E10-US3 · **Depends on:** E10-T09 · **Size:** M

Replace the SpriteBatch worlds overlay with a dockable **Worlds** ImGui window (same host as Inspector and Assets). First-run: dock left. **View → Worlds** toggles visibility. Click a row to switch worlds (`[` / `]` stay). After a successful Assets move or rename, rewrite matching `SceneObject.Asset` strings on every world in the project (load unvisited worlds into buffers; do not write files until save). Folder moves use a path-prefix match so `decalsfoo` is not treated as `decals`. Delete does not clear leftover refs. Do not rewrite `Content.mgcb`.

**Done when**
- [x] Worlds is an ImGui window; the SpriteBatch world list is gone.
- [x] Fresh settings: Worlds docked left, Assets bottom, Inspector floating.
- [x] Rename/move of a file or folder updates `asset` on objects in the active world and in other project worlds (including ones not yet visited this session).
- [x] `AssetSelfTest` covers `RewriteAsset`; `EditorSessionSelfTest` covers cross-world retarget and `ShowWorlds` settings round-trip.
