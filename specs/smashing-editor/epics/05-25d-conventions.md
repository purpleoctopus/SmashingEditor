# Epic E5 — 2.5D authoring conventions

**Priority:** Should (post-MVP)  
**Status:** Complete — see [../tasks/05-25d-conventions.md](../tasks/05-25d-conventions.md).  
**Depends on:** E4  
**Outcome:** SmashingEditor supports 2.5D-friendly authoring without coupling to one game’s runtime camera.  
**Tasks:** [../tasks/05-25d-conventions.md](../tasks/05-25d-conventions.md)

## User stories

### E5-US1 — Authoring camera presets

**As a** level designer  
**I want** named camera presets (free orbit + saved “game view”)  
**So that** I can preview layout from a fixed gameplay angle.

**Acceptance criteria**

- [x] Toggle between free camera and preset from `settings.camera` in scene JSON.
- [x] Edit preset stored in scene file (not hard-coded to SuperSmasher).
- [x] Consumers may adopt or ignore preset metadata.

---

### E5-US2 — Render layers

**As a** level designer  
**I want** to set `render.layer` per object  
**So that** draw order can be communicated to consumers.

**Acceptance criteria**

- [x] Layer editable on selection (integer, default 0).
- [x] Persisted in JSON; editor preview sorts sprites by layer.

---

### E5-US3 — Sprite billboard preview

**As a** level designer  
**I want** sprites to face the camera in preview  
**So that** 2D art reads correctly in 3D space.

**Acceptance criteria**

- [x] `render.billboard` on sprite objects (default true).
- [x] Preview respects flag in free and preset camera modes.

---

### E5-US4 — Ground height presets

**As a** level designer  
**I want** quick Y offsets for floor vs floating objects  
**So that** z-fighting is avoided in dense 2.5D scenes.

**Acceptance criteria**

- [x] Snap presets for Y (ground, +0.01, +0.1) on selected object.
- [x] `settings.groundY` editable per scene.

## Definition of done (epic)

2.5D-oriented metadata lives in generic JSON; editor preview matches documented rules; no SuperSmasher-specific code.

Sprite world size is **not** defined here. It is the single rule in [data-model.md — Sprite sizing](../data-model.md#sprite-sizing) (E8-T01): pixels ÷ `pixelsPerUnit`, then `transform.scale`.
