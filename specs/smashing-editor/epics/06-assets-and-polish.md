# Epic E6 — Asset strings & polish

**Priority:** Could (post-MVP)  
**Depends on:** E4  
**Outcome:** Easier editing UX and optional asset hints — still no hard link to one game’s Content Pipeline.  
**Tasks:** [../tasks/06-assets-and-polish.md](../tasks/06-assets-and-polish.md)

## User stories

### E6-US1 — Edit asset string on object — **moved to [E8-US7](./08-asset-preview.md)**

Assigning an asset turned out to be a prerequisite for real preview being useful at all, not a polish item: E8 renders whatever a world names, and nothing else in the editor lets an author name anything. The ID stays here as a pointer per the no-renumbering rule; `E6-T01` and `E6-T02` moved to `E8-T15` and `E8-T16`.

---

### E6-US2 — Optional asset manifest

**As a** level designer  
**I want** to load a user-provided manifest JSON listing asset ids  
**So that** I get autocomplete without game coupling.

Reconsider once E8 exists: the project profile already names an asset root, so scanning it may make a hand-maintained manifest redundant.

**Acceptance criteria**

- [x] User points editor at manifest path (session or settings).
- [x] Manifest format documented in SmashingEditor README (simple string array or `{ "id", "label" }[]`).
- [x] Manifest deserialized through the source-generated JSON context, not reflection.
- [x] SuperSmasher can ship its own manifest in Client repo — not inside SmashingEditor.

---

### E6-US3 — ImGui property panel

**As a** level designer  
**I want** a property panel  
**So that** I can edit transforms and metadata visually.

The editor is JIT, so ImGui.NET + native cimgui is allowed in App. Core and games stay AOT.

**Acceptance criteria**

- [x] Fields: position, rotation, scale, asset, layer, tags, visible.
- [x] Inspector groups **Transform** on every object (not a component), then the object's `Components` list (**Mesh** or **Primitive Mesh** / **Sprite** / **Light** / **Camera**) as Unity-style foldouts. Objects have no type. A mesh object shows Primitive Mesh when `asset` is empty and Mesh when a model is assigned. Component `enabled` lives on the `Component` base; object Active is `render.visible`. Right-click a component header removes it (not Transform; not Camera on Main). **Add Component** at the bottom offers Primitive Mesh, Mesh, Sprite, Light, Camera (searchable). Renderer types stay exclusive; Light and Camera can stack.
- [x] Live viewport update on change.
- [x] Chosen ImGui binding verified for the **editor** (JIT + native cimgui); AOT-publishable is no longer required for App.

---

### E6-US4 — Improved picking

**As a** level designer  
**I want** clearer selection and click-empty to deselect  
**So that** editing is faster.

**Acceptance criteria**

- [x] Selection bounds scale with object.
- [ ] Axis helper lines — done as the E3 translate gizmo; this bullet is kept so the story id stays stable.
- [x] Click empty clears selection — implemented as [E3-T19](./03-scene-editing.md).

---

### E6-US5 — Editor preferences file

**As a** level designer  
**I want** remembered grid size, camera speed, last folder  
**So that** restarts are painless.

**Acceptance criteria**

- [x] Local `editor.settings.json` (user app data or beside last project folder).
- [x] Settings type registered in the source-generated JSON context.
- [x] No game-specific paths stored by default.

## Definition of done (epic)

Asset strings, optional manifest, and an ImGui inspector improve workflow. SmashingEditor still references zero game projects. Core still publishes AOT warning-free; the editor itself is JIT.
