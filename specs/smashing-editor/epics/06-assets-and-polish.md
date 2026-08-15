# Epic E6 — Asset strings & polish

**Priority:** Could (post-MVP)  
**Depends on:** E4  
**Outcome:** Easier editing UX and optional asset hints — still no hard link to one game’s Content Pipeline.  
**Tasks:** [../tasks/06-assets-and-polish.md](../tasks/06-assets-and-polish.md)

## User stories

### E6-US1 — Edit asset string on object

**As a** level designer  
**I want** to set the `asset` field on selection  
**So that** consumers know which content to spawn.

**Acceptance criteria**

- [ ] Text input for `asset` (command or panel).
- [ ] Empty → placeholder rendering in editor.
- [ ] Typing a name that E8 can resolve previews it; this story is the text input, not the loading.

---

### E6-US2 — Optional asset manifest

**As a** level designer  
**I want** to load a user-provided manifest JSON listing asset ids  
**So that** I get autocomplete without game coupling.

Reconsider once E8 exists: the project profile already names an asset root, so scanning it may make a hand-maintained manifest redundant.

**Acceptance criteria**

- [ ] User points editor at manifest path (session or settings).
- [ ] Manifest format documented in SmashingEditor README (simple string array or `{ "id", "label" }[]`).
- [ ] Manifest deserialized through the source-generated JSON context, not reflection.
- [ ] SuperSmasher can ship its own manifest in Client repo — not inside SmashingEditor.

---

### E6-US3 — ImGui property panel

**As a** level designer  
**I want** a property panel  
**So that** I can edit transforms and metadata visually.

**Acceptance criteria**

- [ ] Fields: position, rotation, scale, kind, asset, layer, tags, visible.
- [ ] Live viewport update on change.
- [ ] Chosen ImGui binding verified AOT-publishable before adoption; otherwise keep the overlay UI.

---

### E6-US4 — Improved picking

**As a** level designer  
**I want** clearer selection and click-empty to deselect  
**So that** editing is faster.

**Acceptance criteria**

- [ ] Selection bounds scale with object.
- [ ] Optional axis helper lines on selection.
- [ ] Click empty clears selection.

---

### E6-US5 — Editor preferences file

**As a** level designer  
**I want** remembered grid size, camera speed, last folder  
**So that** restarts are painless.

**Acceptance criteria**

- [ ] Local `editor.settings.json` (user app data or beside last project folder).
- [ ] Settings type registered in the source-generated JSON context.
- [ ] No game-specific paths stored by default.

## Definition of done (epic)

Asset strings and optional manifest improve workflow; SmashingEditor still builds and runs with zero game projects referenced, and still publishes AOT warning-free.
