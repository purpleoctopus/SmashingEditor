# Authoring speed

Scheduled as [Epic E13](./epics/13-authoring-speed.md). Viewport picking and the translate gizmo stay [E3](./epics/03-scene-editing.md); menus and undo stay [E7](./epics/07-editor-ui.md); the Assets tree stays [E10](./epics/10-asset-browser.md).

This is the layout-speed slice that E3 left out: groups, copies, rotate/scale handles, an object list, and drag-to-place from the browser. It is **MVP**. Animation stays deferred. Extra lights and custom shaders are [E11](./epics/11-lighting-and-effects-preview.md).

## Selection

The editor keeps an **ordered set** of selected ids. The last id added is the **primary** (inspector heading, overlay name). The gizmo pivot is the **centroid** of selected positions, not the primary origin. Inspector **Edit** on Collider / Collider 2D moves that pivot to the centroid of those collider world centers until **Done**.

| Input | Result |
|---|---|
| Click object | Replace selection |
| Shift+click object | Add |
| Ctrl+click object | Toggle |
| Click empty | Clear |
| Shift+click empty | Keep selection |
| Drag rectangle on empty ground | Replace with objects whose **origin** projects inside the rect |
| Shift+drag rectangle | Add those objects |
| Ctrl+A | Every object in the current world |
| Tab / Shift+Tab | Replace with the next/previous object in list order (E3) |

Invisible objects (`render.visible = false`) are skipped by the picker and the box, but they still appear in the Objects panel.

Group transforms share one undo step. Delete, duplicate, and paste operate on the whole set.

## Duplicate and clipboard

Duplicate and paste clone `SceneObject` in memory: kind, asset, shape, transform, render, tags. New ids use the existing `mesh_NN` / `sprite_NN` generator. Copies are offset by **one world unit on +X** (not a second OS-clipboard format). The clipboard is process-local; it clears when the editor exits, not when switching worlds.

## Gizmos

| Key | Mode | Handles |
|---|---|---|
| W | Translate | RGB arrows (E3) |
| E | Rotate | RGB rings, world axes through the centroid |
| R | Scale | RGB cubes on axes; grey centre cube = uniform |

Same size-over-distance and depth-disabled draw as translate. Rotation is world-axis, written back as Euler degrees on each object (orbit positions around the centroid as well). Scale multiplies each object's scale; uniform uses the same factor on X/Y/Z. Components may not become zero.

Inspector numeric fields remain. With several objects selected, a field that shows a single value is common to the set; editing it writes that value on every selected object. Mixed values still write through when the author commits a new number.

## Objects panel

A tree of parent/child links (`parent` on each object). Roots in list order, children indented under the parent. First-run dock: **left column, under Worlds**. Existing `imgui.ini` layouts are not rewritten; **View → Objects** shows the window.

- Click / Shift / Ctrl match the viewport.
- Drag a row onto another object to parent (world transform is preserved). Drop on **(scene)** to unparent.
- An eye (or equivalent) toggles visibility.
- F2 / double-click renames `id` (unique, non-empty, no `/` or whitespace). Child `parent` fields are rewritten.
- Delete with the panel focused removes the selected scene objects **and their descendants**. Assets and Worlds keep stealing Delete when *they* are focused.

**Object → Parent** parents the rest of the selection to the primary (last selected). **Unparent** clears `parent` and keeps world placement. Inspector **Parent** is the same field. Gizmo and arrow-key nudges apply to selection roots only so a selected child is not moved twice.

## Drag from Assets

ImGui drag-drop already moves files inside the Assets tree (payload `SMASH_ASSET`). A **file** released over the passthrough 3D centre places one object:

1. Classify by profile extensions (same as import).
2. `asset` = path relative to `assetRoot`, forward slashes, no extension (`AssetImportName`).
3. Position = ground-plane ray hit under the cursor, lifted by 0.5 for mesh/sprite so a centered primitive still rests on the floor; else the look-at fallback used by Object → Add.

A folder drop on the view is ignored. A drop that ImGui accepts as a **move** inside Assets is not also a place. Files outside `assetRoot` still go through Import (copy, then place).

## Out of scope

- Prefabs, OS clipboard, thumbnails, snap-to-grid toggle (still [backlog](./backlog.md)).
- Animation / skinning / morphs (still [backlog](./backlog.md)). Extra lights and custom `Effect` are [E11](./epics/11-lighting-and-effects-preview.md).
