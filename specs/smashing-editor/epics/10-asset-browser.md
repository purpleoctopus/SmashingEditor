# Epic E10 — Asset browser

**Priority:** Should  
**Depends on:** E8 (profile + `assetRoot`), E9 (import / staging)  
**Outcome:** The editor shows the project's `assets/` folder as a dockable panel: folders and files, create folder or empty file, dock/undock with the inspector. Import copies into the asset-root directory with no extra “where to put this” prompt.  
**Tasks:** [../tasks/10-asset-browser.md](../tasks/10-asset-browser.md)

Design: [../asset-browser.md](../asset-browser.md). Lighting and custom-effect preview stays [E11](./11-lighting-and-effects-preview.md). Thumbnails and drag-onto-viewport stay backlog.

The 3D view remains the centre of the window (ImGui docking with a passthrough central node). This is **not** a second OS window.

## User stories

### E10-US1 — See the asset folder

**As a** level designer  
**I want** a panel that lists folders and files under `assetRoot`  
**So that** I can see what the project actually contains without leaving the editor.

**Acceptance criteria**

- [x] Panel title **Assets**. Default dock: **bottom** of the editor window.
- [x] Tree (or equivalent) of directories and files **inside** the profile `assetRoot` (the root folder name is not a row). Hidden/`.*` names omitted.
- [x] No profile or missing `assets/` folder: panel explains that and stays empty rather than scanning the disk at large.
- [x] Paths cannot walk above `assetRoot` (`..` refused, same rule as E8).
- [x] Listing refreshes after import, create folder, create file, or move.
- [x] Drag a file or folder onto another folder (or empty space for the asset root) to move it. No overwrite; a folder cannot be moved into itself. World file is not rewritten.

---

### E10-US2 — Create a folder or empty file

**As a** level designer  
**I want** to make a new folder or empty file from the Assets panel  
**So that** I can organise content without switching to a file manager.

**Acceptance criteria**

- [x] Right-click **New Folder** / **New File** (empty, 0 bytes) prompt for a name in the UI.
- [x] Empty-space click creates under `assetRoot`; right-click on a folder creates inside that folder (on a file: that file's parent).
- [x] Name is a single path segment: no `/`, `\`, or `..`. Existing names are refused, not overwritten.
- [x] Right-click **Rename** / **Delete** (delete asks for confirmation; folders delete contents). Same path-safety rules. World file is not touched.
- [x] Failure is one status line; the world file is not touched.

---

### E10-US3 — Dock and undock Assets and Inspector

**As a** level designer  
**I want** to dock or float the Assets panel and the Inspector  
**So that** I can keep the viewport large or keep properties beside the 3D view.

**Acceptance criteria**

- [x] ImGui docking is enabled. The 3D viewport is the passthrough centre, not a second camera surface.
- [x] **Default:** Assets docked to the **bottom**; Inspector **floating** (undocked).
- [x] Either window can be docked to an edge or undocked to a floating ImGui window by dragging its title bar (Dear ImGui docking, not a second SDL window).
- [x] Closing a panel hides it; **View** restores Assets / Inspector.
- [x] Layout survives a restart (imgui.ini or editor settings).

---

### E10-US4 — Import lands in `assets/` with no destination prompt

**As a** level designer  
**I want** Import Mesh / Import Sprite / drop to copy into the asset root  
**So that** I am not asked for a subfolder every time.

**Acceptance criteria**

- [x] A file already under `assetRoot` is registered in place (unchanged from E9).
- [x] A file from elsewhere is copied into `assetRoot` (no destination prompt).
- [x] Collision still refuses overwrite. Companions still copy beside the main file.
- [x] Authors who want a subfolder create it from the Assets context menu, then drag files into it.

## Definition of done (epic)

With a world project open, the Assets panel lists the contents of `assetRoot` (not the root folder itself). Right-click creates a folder or empty file, and can rename or delete. Files and folders can be dragged between folders. The panel docks to the bottom by default, and the Inspector floats by default. Both can be docked or undocked. Import no longer asks where to copy; outside files land in the asset-root directory.
