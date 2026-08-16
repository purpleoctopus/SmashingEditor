# Epic E2 — Editor shell & viewport

**Priority:** MVP  
**Status:** Complete — see [../tasks/02-editor-viewport.md](../tasks/02-editor-viewport.md) for verification evidence.  
**Depends on:** E1  
**Outcome:** `SmashingEditor.App` opens with a navigable 3D viewport and reference grid.  
**Tasks:** [../tasks/02-editor-viewport.md](../tasks/02-editor-viewport.md)

## User stories

### E2-US1 — Launch SmashingEditor.App

**As a** level designer  
**I want** to start SmashingEditor as a desktop app  
**So that** I can author scenes without running a game.

**Acceptance criteria**

- [ ] MonoGame **DesktopGL** WinExe under `SmashingEditor/SmashingEditor.App/`, targeting `net10.0`.
- [ ] `PublishAot=true` set; WindowsDX explicitly not used (incompatible with trimming).
- [ ] MonoGame package version verified to resolve and run under `net10.0`.
- [ ] References `SmashingEditor.Core` only.
- [ ] Window title includes “SmashingEditor”.
- [ ] Runs on Linux and Windows (primary targets). *Linux verified; Windows publish deferred to E11 — Native AOT cannot cross-compile (AotProbe / games). The editor is JIT.*

---

### E2-US2 — Render a ground grid

**As a** level designer  
**I want** a ground grid at `settings.groundY`  
**So that** I can judge scale when placing objects.

**Acceptance criteria**

- [ ] Grid at Y = 0 by default, configurable cell size (default 1 unit).
- [ ] Origin at world (0, 0, 0).
- [ ] Grid does not obscure objects.

---

### E2-US3 — Orbit camera

**As a** level designer  
**I want** to orbit the camera with the mouse  
**So that** I can inspect the scene from different angles.

**Acceptance criteria**

- [ ] Right-mouse drag orbits focal point (default: origin).
- [ ] Pitch clamped to avoid flip if needed.
- [ ] Frame-rate independent input.

---

### E2-US4 — Pan and zoom

**As a** level designer  
**I want** pan and zoom  
**So that** I can navigate larger scenes.

**Acceptance criteria**

- [ ] Middle-mouse pan (or documented alternate binding).
- [ ] Mouse wheel zoom toward orbit target.
- [ ] Min/max distance limits.

---

### E2-US5 — Status overlay

**As a** level designer  
**I want** on-screen status text  
**So that** I see file path, selection, and key bindings.

**Acceptance criteria**

- [ ] Shows current scene path or “Unsaved”.
- [ ] Lists core key bindings.
- [ ] Readable on top of 3D view.

---

### E2-US6 — Load editor content under AOT

**As a** developer  
**I want** editor content (font, placeholder visuals) to load in an AOT-published build  
**So that** the overlay and viewport are not JIT-only features.

**Acceptance criteria**

- [ ] Editor assets go through MGCB; only built-in content types used where possible.
- [ ] Any content type failing after trimming is registered via `ContentTypeReaderManager.AddTypeCreator(...)` in the `EditorGame` constructor.
- [ ] No `XmlSerializer` or `Assembly.LoadFile` usage in the app.
- [ ] AOT-published build renders grid, overlay text, and placeholders identically to `dotnet run`.

## Definition of done (epic)

`dotnet run --project SmashingEditor.App` → orbit/pan/zoom grid viewport with status overlay, and the same behavior in an AOT-published binary.
