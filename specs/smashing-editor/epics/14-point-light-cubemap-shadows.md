# Epic E14 — Point-light cubemap shadows

**Priority:** Could (after-MVP)  
**Status:** Complete — see [../tasks/14-point-light-cubemap-shadows.md](../tasks/14-point-light-cubemap-shadows.md) for verification evidence.  
**Depends on:** E11 (preview lights, `Lighting.fx` / `Lighting.xnb`, per-light 2D maps, three-light cap)  
**Outcome:** A point light occludes in every direction around its origin, so a lamp above a cube darkens the floor under it and a lamp beside a cube darkens the floor behind it. Directional and spot maps stay 2D.  
**Tasks:** [../tasks/14-point-light-cubemap-shadows.md](../tasks/14-point-light-cubemap-shadows.md)

Design and DesktopGL constraints: [../point-light-cubemap-shadows.md](../point-light-cubemap-shadows.md). ISS-E11-01 still applies to acne and MeshLit traps. E11’s single point frustum is replaced by six 90° faces.

## User stories

### E14-US1 — Omnidirectional point occlusion

**As a** level designer  
**I want** a point light to shadow meshes all around it  
**So that** I am not choosing between “umbra under the lamp” and “umbra beside the lamp.”

**Acceptance criteria**

- [x] A lamp **above** a cube on a floor darkens the floor around the cube’s footprint (contact umbra visible, not only the cube’s own shading).
- [x] A lamp **beside** a cube darkens the floor behind the cube along the light–cube axis.
- [x] Raising or moving the lamp changes umbra length the way a perspective light should (farther lamp → longer umbra on the floor behind a side cube; overhead lamp still covers the floor under it).
- [x] Gizmo rotation still does not aim a point light (omnidirectional). Spot and directional cameras are unchanged.

---

### E14-US2 — Several lamp-and-cube pairs

**As a** level designer  
**I want** each point light to occlude with its own cube  
**So that** a row of lamps along a long slab is not one shared frustum.

**Acceptance criteria**

- [x] Two or more visible point lights, each with a cube under it on a long thin floor, each show a local umbra in that lamp’s pool (within the three-light preview cap).
- [x] A long floor does not steer any point map (no scene-AABB / union-of-cubes look).
- [x] Extra lights over the cap still skip maps (same as E11); their fill may wash umbrae — accepted and unchanged.

---

### E14-US3 — Editor and game draw the same maps

**As a** developer  
**I want** the Runtime shadow helper and stock `effects/diffuse` to sample cubemap point lights  
**So that** preview and the running game do not diverge on point occlusion.

**Acceptance criteria**

- [x] `WorldShadows` (scaffolder write-if-missing) depth-renders the same six faces for point lights as the editor.
- [x] Stock `effects/diffuse` samples those maps when `ShadowMap0` (and siblings) are declared; missing Runtime effect still sets `ShadowStrength` to 0 rather than darkening unbound samplers.
- [x] SuperSmasher Runtime is not overwritten if the game already has the files (write-if-missing unchanged).

---

### E14-US4 — DesktopGL meshes still draw

**As a** developer  
**I want** `MeshLit` to keep drawing solid meshes with lights on  
**So that** cubemap sampling does not revive ISS-E11-01 traps.

**Acceptance criteria**

- [x] After a full editor restart with the new `Lighting.xnb`, meshes stay visible with **Render lights** on.
- [x] Failure to allocate cubemaps (or a compile/bind miss) falls back like E11: `BasicEffect` or 2D maps, one status line, world not dirtied, frame not blank.
- [x] Approaches on the ISS-E11-01 do-not-retry list are not reintroduced. New HLSL is proven on DesktopGL before it is kept.

## Out of scope

- Cascaded directional maps, hardware comparison samplers, SM4+ (still [backlog](../backlog.md)).
- Raising the three **shadow-map** cap. Lighting may collect more visible lights than maps (URP-style additional lights without a depth texture). Area lights, lightmaps, IBL.
- Pixel match with Unity / Cycles. Face-edge seams and remaining grazing acne stay preview-quality (ISS-E11-01) unless a cheap fix is already in-profile.
- Changing the world-file light schema (no new authored cubemap flag).

## Definition of done (epic)

A point lamp above a cube and a point lamp beside a cube both cast a visible umbra on a receiving floor in the editor, and a row of such pairs on a long slab does not lose the local contact shadows. Directional and spot stay one 2D map each. `Lighting.xnb` is rebuilt through Wine; Runtime scaffolding matches; DesktopGL still draws meshes. Animation, CSM, and SM4+ stay out.
