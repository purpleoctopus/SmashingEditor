# Epic E13 — Authoring speed

**Priority:** MVP  
**Status:** Complete — see [../tasks/13-authoring-speed.md](../tasks/13-authoring-speed.md) for verification evidence.  
**Depends on:** E3 (select / translate), E7 (menus / undo), E10 (Assets panel)  
**Outcome:** Authors can select several objects, duplicate them, rotate and scale with gizmos, find hidden objects in a list, and drag an existing asset from the Assets panel into the viewport.  
**Tasks:** [../tasks/13-authoring-speed.md](../tasks/13-authoring-speed.md)

Design: [../authoring-speed.md](../authoring-speed.md).

E3 shipped single-select and a translate-only gizmo. That is too slow for laying out a street of posts or hunting an object buried in a pile. This epic is still **layout**, not preview: animation stays deferred; extra lights and custom shaders are [E11](./11-lighting-and-effects-preview.md).

## User stories

### E13-US1 — Multi-select

**As a** level designer  
**I want** to select more than one object  
**So that** I can move or delete a group instead of repeating the same click.

**Acceptance criteria**

- [x] Click replaces the selection with the nearest object under the cursor (same as E3).
- [x] Shift+click adds that object; Ctrl+click toggles it. Clicking empty space clears, unless Shift is held (keeps the current set).
- [x] Dragging a rectangle on empty ground selects every visible object whose origin projects inside the rectangle. Shift+drag adds; without Shift it replaces.
- [x] Ctrl+A selects every object in the current world.
- [x] Tab / Shift+Tab still cycle, and replace the selection with that one object.
- [x] The translate (and E13 rotate/scale) gizmo sits at the selection centroid. A drag applies the same delta to every selected object. Delete removes the whole set. One undo step covers the group action.
- [x] Selection highlight draws on every selected object. The overlay names the primary id and the count when more than one is selected.

### E13-US2 — Duplicate, copy, and paste

**As a** level designer  
**I want** to copy a placed object  
**So that** ten similar posts are not placed from scratch one by one.

**Acceptance criteria**

- [x] **Edit → Duplicate** / Ctrl+D clones the selection with new unique ids, offset by one grid cell on +X, and selects the copies.
- [x] **Edit → Copy** / Ctrl+C stores the selection in an editor clipboard (not the OS clipboard). **Paste** / Ctrl+V inserts clones with new ids and the same offset, then selects them.
- [x] Paste with an empty clipboard is a no-op. Duplicate with nothing selected is a no-op.
- [x] Clones copy kind, asset, shape, transform, render flags, and tags. Undo restores the scene and the previous selection.

### E13-US3 — Rotate and scale gizmos

**As a** level designer  
**I want** to rotate and scale in the viewport  
**So that** I am not limited to inspector numeric fields.

**Acceptance criteria**

- [x] **W** translate (existing arrows), **E** rotate (RGB rings), **R** scale (RGB cubes plus a centre cube for uniform scale). Mode is session-only.
- [x] Rotate drags around the matching world axis through the selection centroid. Scale drags along that axis; the centre handle scales uniformly. Scale components stay non-zero.
- [x] Handles use the same distance-based size and depth-disabled draw as the translate gizmo. Hovered and active handles are distinct.
- [x] Inspector position / rotation / scale remain valid and write the same fields. Multi-select inspector edits apply to every selected object.

### E13-US4 — Object list

**As a** level designer  
**I want** a list of every object in the current world  
**So that** I can select something that is hidden or overlapping in the view.

**Acceptance criteria**

- [x] Dockable **Objects** panel. Default first-run dock: left column under Worlds. **View → Objects** restores it.
- [x] Rows are the current world's objects as a parent/child tree (added after E13; `parent` is optional on each object). Click selects; Shift/Ctrl match the viewport. A visibility control toggles `render.visible` without requiring a viewport click.
- [x] F2 or double-click renames the object `id` in place (unique, non-empty). Delete while the panel is focused removes the selected objects (same as the viewport).
- [x] Closing the panel hides it; layout survives restart.

### E13-US5 — Drag from Assets into the viewport

**As a** level designer  
**I want** to drag a file from Assets onto the ground  
**So that** assigning an existing asset is not typing the string or using the old manifest list.

**Acceptance criteria**

- [x] Drag a **file** from Assets onto the 3D view (the passthrough centre, not onto another panel) and release: one object is placed at the ground-plane hit under the cursor, `asset` set from that file (relative to `assetRoot`, no extension, same rule as import).
- [x] Kind follows the profile extensions (sprite vs mesh). An unknown extension does not place an object; one status line explains.
- [x] Folders cannot be dropped on the view. Dropping onto the Assets tree still **moves** the file (E10). Import of a file from outside the project is unchanged (copy then place).
- [x] The world file is not written until save.

## Out of scope

- Prefabs, box-select through gizmos, OS clipboard, thumbnails.
- Animation stays [backlog](../backlog.md). Extra lights and custom shaders are [E11](./11-lighting-and-effects-preview.md).

## Definition of done (epic)

A designer can shift-click or box-select a group, duplicate it, rotate and scale with E/R, pick a buried object from the Objects list, and drag a PNG, glTF, or OBJ from Assets onto the ground. Lighting and custom-effect preview are [E11](./11-lighting-and-effects-preview.md).
