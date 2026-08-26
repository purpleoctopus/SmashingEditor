# Epic E11 — Lighting & effects preview

**Priority:** Could (after-MVP)  
**Status:** Complete — see [../tasks/11-lighting-and-effects-preview.md](../tasks/11-lighting-and-effects-preview.md) for verification evidence.  
**Depends on:** E8 (source-asset preview)  
**Outcome:** The viewport can light a scene with more than the current fixed `BasicEffect` rig, can shadow meshes from those lights, can bind a custom `Effect` plus extra maps (masks, etc.) by path, and can look through authored cameras (Main plus extras). Animation stays deferred.  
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

- [x] At least directional, point, and spot, with colour, intensity, and (for point/spot) range.
- [x] The current single-rig `BasicEffect` lighting remains the default when no extra lights are configured.
- [x] Lights can be toggled without reopening the world.
- [x] Failure of one light does not blank the viewport.

---

### E11-US2 — Decide whether lights are authored or view-only

**As a** developer  
**I want** a recorded decision on storing lights in the world vs keeping them editor-only  
**So that** we do not silently change the scene format.

**Acceptance criteria**

- [x] Decision written in [../lighting-and-effects-preview.md](../lighting-and-effects-preview.md): authored lights as scene objects (same gizmos as meshes). Legacy `WorldSettings.Lights` is still read and promoted.
- [x] World-code subset and JSON schema updated together; omit/default keeps existing files loading.

---

### E11-US3 — Preview a custom effect by path

**As a** level designer  
**I want** a mesh to draw with an `.fx` / compiled effect the profile names  
**So that** masks and lighting models I use in the game can show in the editor.

**Acceptance criteria**

- [x] Effect resolved like art: path under the profile, never by loading a game assembly.
- [x] DesktopGL-compatible compiled effect (`.mgfxo`). `.fx` source that needs MGCB is not compiled into the world save; Linux hosts without Wine stay on `BasicEffect` with one status line.
- [x] Missing or incompatible effect falls back to `BasicEffect` with one status line.
- [x] SuperSmasher-specific shaders stay in the game repo; the editor only reads files.

---

### E11-US4 — Bind extra maps (masks) as effect parameters

**As a** level designer  
**I want** a mask or similar texture attached to an object’s preview  
**So that** cutouts and layered looks can be checked in layout.

**Acceptance criteria**

- [x] Extra maps are files under `assetRoot`, same resolution rules as E8 (no `..` escape).
- [x] Parameter names come from a per-object `Maps` list (conventional `MaskTexture`); the editor did not invent them in Blender.
- [x] A missing map keeps the mesh visible with `BasicEffect` or the effect’s default sampler.
- [x] Preview still cannot write the world file (E8-US5 unchanged).

---

### E11-US5 — Preview cannot require the game to have been built

**As a** level designer  
**I want** lighting and effects preview on a fresh clone  
**So that** this epic does not reintroduce built-`.xnb` coupling (cancelled E8-US6).

**Acceptance criteria**

- [x] No `Content.Load` of game assemblies or game `.xnb` effects.
- [x] Source textures still load via E8; effects load from files the profile can see.
- [x] A project with no effect files still opens and edits as today.

---

### E11-US6 — Shadow maps in the viewport

**As a** level designer  
**I want** meshes to cast real shadows on other meshes  
**So that** a cube behind another cube is dark, not fully lit.

**Acceptance criteria**

- [x] Visible meshes (and sprites) render into a shadow map per preview light.
- [x] Receivers sample that map; an occluder along the light darkens what is behind it.
- [x] Directional maps follow sun rotation and ignore gizmo position. Spot/point project from the light origin (point is one frustum toward the scene, not a cubemap — omnidirectional maps are [E14](./14-point-light-cubemap-shadows.md)).
- [x] The ground stays a grid (no planar floor blob). Missing `Lighting.xnb` falls back to `BasicEffect` without crashing.
- Remaining preview acne / GL compiler traps are recorded as [ISS-E11-01](../issues/e11-shadow-map-preview.md) (not blocking E11 done).

## Definition of done (epic)

A world can be lit with more than one light type in the viewport, occluders darken receivers through shadow maps, and a mesh can preview with a custom effect and extra maps resolved by path. `BasicEffect` remains the fallback. The editor still references no game assembly, compiles nothing in the game, and never lets a failed effect corrupt a save. Blender materials, animation, cascaded shadows, and cubemap point lights stay out of scope ([E14](./14-point-light-cubemap-shadows.md) is cubemap).
