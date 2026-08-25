# Asset browser

Scheduled as [Epic E10](./epics/10-asset-browser.md). Preview is still [E8](./epics/08-asset-preview.md); import/copy/MGCB is [E9](./epics/09-asset-import.md). This epic is the **folder UI** and **docking** around those.

## What it shows

The panel is a view of the project profile's `assetRoot` (created empty on **File → New**, usually `assets/` beside the world). It is not a content-pipeline browser and not an MGCB editor. `.xnb` under `Content/bin` is out of scope.

| Shown | Not shown |
|---|---|
| Directories and files **inside** `assetRoot` (no synthetic root row) | Files above the root, or `..` |
| Names the author created or imported | Dotfiles (`.*`), `bin/`, `obj/`, `*.mgcb` (pipeline output and the content project) |
| Immediate refresh after import / create / rename / delete / move | Live `FileSystemWatcher` (optional later) |

Selecting a file does **not** assign `Asset` on the scene object in this epic; the Inspector **Asset** and **Effect** fields are dropdowns of classified files under `assetRoot`. Drag-into-viewport is [E13](./epics/13-authoring-speed.md).

## Docking

Dear ImGui docking inside the existing MonoGame window (`ImGui.NET` 1.91.x). **Not** a second SDL/`GameWindow`.

- `DockSpaceOverViewport` + `PassthruCentralNode`: the 3D view is the uncovered centre.
- **Defaults (first run):** Assets docked **bottom**; Worlds docked **left**; Inspector **floating**.
- The author docks or undocks by dragging the window title bar onto or off a dock node.
- Layout is saved (`imgui.ini` beside editor settings, or equivalent). **View → Assets** / **View → Inspector** / **View → Worlds** re-show a closed panel.

Menu bar stays a main menu bar, not a docked window.

## Creating, renaming, deleting

Right-click in the Assets panel:

- Empty space → **New Folder** / **New File** under `assetRoot`.
- A folder → create inside that folder; **Rename** / **Delete** apply to the folder.
- A file → create in that file's parent; **Rename** / **Delete** apply to the file.

Rename edits the name in the tree (Enter or click away commits; Escape cancels). F2 or double-click starts rename on the selection. Delete (key or menu) asks for confirmation; folders delete contents. Names are a **single path segment**. Empty file is zero bytes with the name as typed (including extension if the author supplies one). The editor does not invent `.png` or `.txt`.

Overwrite is forbidden. The world file is not written by these actions. Moving or renaming a file or folder **does** rewrite matching scene `asset` strings on every world in the open project (in memory; save still writes the files). Delete does not clear leftover `asset` strings.

## Moving files

Drag a file or folder onto another folder to move it there. Drop on empty space in the panel to move to the asset root. Dropping onto a file uses that file's parent folder. Overwrite is forbidden. A folder cannot be moved into itself or a descendant. Matching scene `asset` strings are rewritten the same way as rename (exact file match, or folder prefix `old/` → `new/`). `Content.mgcb` entries are not rewritten.

## Import destination (E9 amendment)

E9 asked for a subfolder the author picked (`sprites/`, `models/`, …). E10 drops that prompt:

- Already under `assetRoot` → reuse in place.
- Otherwise → copy into `assetRoot` (the root folder itself).
- Companions copy next to the main file. Collision still fails closed.

Subfolders are for the Assets panel (create, then drag), not for the import dialog.

## Out of scope

- Thumbnails
- Drag from the panel onto the viewport — [E13](./epics/13-authoring-speed.md)
- Editing `Content.mgcb` entries other than E9 append
- Animation / extra lights / custom shaders — extra lights and effects are [E11](./epics/11-lighting-and-effects-preview.md); animation stays backlog
