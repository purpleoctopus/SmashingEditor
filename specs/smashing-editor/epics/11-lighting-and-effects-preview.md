# Epic E11 — Lighting & effects preview

**Priority:** Could (after-MVP) — deferred; not required for the layout MVP.  
**Depends on:** E8 (source-asset preview)  
**Outcome:** The viewport can light a scene with more than the current fixed `BasicEffect` rig, and can bind a custom `Effect` plus extra maps (masks, etc.) by path, so layout can be judged closer to the running game without loading game assemblies. Until then, preview is a **still**: no animation, no extra lights, no custom shaders.  
**Tasks:** [../tasks/11-lighting-and-effects-preview.md](../tasks/11-lighting-and-effects-preview.md)

This epic **was E11, then E10**. Story/task IDs are now `E11-US*` / `E11-T*`. Asset browser is [E10](./10-asset-browser.md).

Design and limits: [../lighting-and-effects-preview.md](../lighting-and-effects-preview.md). E8 stays the fallback: missing effect, missing map, or unsupported technique still shows `BasicEffect` geometry. This epic does **not** import Blender shader graphs, play mode, or `Assembly.Load` of game code.

Feasible because the **editor is JIT** and already owns the draw path. Core and games stay Native AOT; any new types that land in `WorldSettings` must stay source-generator friendly.

## User stories

### E11-US1 — Multiple light types in the viewport

**As a** level designer  
**I want** directional, point, and spot lights in the editor view  
**So that** I can judge form and silhouettes instead of a single fill light.

**Acceptance criteria**

- [ ] At least directional, point, and spot, with colour, intensity, and (for point/spot) range.
- [ ] The current single-rig `BasicEffect` lighting remains the default when no extra lights are configured.
- [ ] Lights can be toggled without reopening the world.
- [ ] Failure of one light does not blank the viewport.

---

### E11-US2 — Decide whether lights are authored or view-only

**As a** developer  
**I want** a recorded decision on storing lights in the world vs keeping them editor-only  
**So that** we do not silently change the scene format.

**Acceptance criteria**

- [ ] Decision written in [../lighting-and-effects-preview.md](../lighting-and-effects-preview.md): either `WorldSettings` lights (consumer obligation, like camera presets) or session/view lights that never touch the world file.
- [ ] If authored: world-code subset and JSON schema updated together; omit/default keeps existing files loading.
- [ ] If view-only: they live in editor settings or the project profile, not in `Settings` / `Objects`.

---

### E11-US3 — Preview a custom effect by path

**As a** level designer  
**I want** a mesh to draw with an `.fx` / compiled effect the profile names  
**So that** masks and lighting models I use in the game can show in the editor.

**Acceptance criteria**

- [ ] Effect resolved like art: path under the profile, never by loading a game assembly.
- [ ] DesktopGL-compatible compiled effect (or a documented compile step the editor owns). `.fx` source that needs MGCB is not compiled into the world save.
- [ ] Missing or incompatible effect falls back to `BasicEffect` with one status line.
- [ ] SuperSmasher-specific shaders stay in the game repo; the editor only reads files.

---

### E11-US4 — Bind extra maps (masks) as effect parameters

**As a** level designer  
**I want** a mask or similar texture attached to an object’s preview  
**So that** cutouts and layered looks can be checked in layout.

**Acceptance criteria**

- [ ] Extra maps are files under `assetRoot`, same resolution rules as E8 (no `..` escape).
- [ ] Parameter names come from a small, documented convention or a per-asset material sidecar the editor did not invent in Blender.
- [ ] A missing map keeps the mesh visible with `BasicEffect` or the effect’s default sampler.
- [ ] Preview still cannot write the world file (E8-US5 unchanged).

---

### E11-US5 — Preview cannot require the game to have been built

**As a** level designer  
**I want** lighting and effects preview on a fresh clone  
**So that** this epic does not reintroduce built-`.xnb` coupling (cancelled E8-US6).

**Acceptance criteria**

- [ ] No `Content.Load` of game assemblies or game `.xnb` effects.
- [ ] Source textures still load via E8; effects load from files the profile can see.
- [ ] A project with no effect files still opens and edits as today.

## Definition of done (epic)

A world can be lit with more than one light type in the viewport, and a mesh can preview with a custom effect and extra maps resolved by path. `BasicEffect` remains the fallback. The editor still references no game assembly, compiles nothing in the game, and never lets a failed effect corrupt a save. Blender materials and animation stay out of scope.
