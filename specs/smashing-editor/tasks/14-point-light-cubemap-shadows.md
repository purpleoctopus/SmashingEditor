# Tasks — E14: Point-light cubemap shadows

Epic: [../epics/14-point-light-cubemap-shadows.md](../epics/14-point-light-cubemap-shadows.md) · Design: [../point-light-cubemap-shadows.md](../point-light-cubemap-shadows.md)

## Status: planned

Do not start T02+ until T01 has a written decision. Read [ISS-E11-01](../issues/e11-shadow-map-preview.md) first. E11’s single 2D point frustum stays until this epic lands.

### E14-T01 — Prove cubemap sampling on DesktopGL

**Story:** E14-US4 · **Depends on:** E11-T07 · **Size:** ?

Spike, not a product shader. Allocate six faces (or a `TextureCube`) at a small size, bind them through a throwaway effect or a guarded branch in `Lighting.fx`, confirm `MeshLit` still draws with lights on after a **full editor restart**. Record: TextureCube vs six `Texture2D`; `texCUBElod` vs face-select + `tex2Dlod`; per-face resolution vs the 2D Settings slider; VRAM for three point lights.

**Done when**
- [ ] Decision and rationale written in [../point-light-cubemap-shadows.md](../point-light-cubemap-shadows.md) (including the resolution budget).
- [ ] A failed path (blank meshes, white maps, extra interpolators) is added to ISS-E11-01 do-not-retry if it is new.

---

### E14-T02 — Six depth faces per point light

**Story:** E14-US1 · **Depends on:** E14-T01 · **Size:** L

Replace the single point frustum in `ShadowProjection` / `SceneShadows` with ±X ±Y ±Z 90° cameras from the light origin, far = range. Directional and spot stay one 2D map. Hidden lights skip. Allocation failure does not blank the frame.

**Done when**
- [ ] A lamp above a cube stores the cube and the floor under it on the −Y (or equivalent) face.
- [ ] A lamp beside a cube stores the cube and the floor behind it on a side face.
- [ ] `--world-selftest` covers clip of those two receivers (overhead floor + side umbra).

---

### E14-T03 — Sample cubemap point lights in `Lighting.fx`

**Story:** E14-US1, E14-US4 · **Depends on:** E14-T01, E14-T02 · **Size:** L

`SampleShadow` for `type == Point` uses the T01 path. Spot/directional keep the 2D VP. Rebuild `Lighting.xnb` with `scripts/compile-editor-effects.sh`. Keep MeshLit interpolators; keep per-face DepthPS on one VP.

**Done when**
- [ ] Full restart: meshes visible, overhead contact umbra and side umbra both show in the viewport.
- [ ] Strength slider still scales the PCF term. UV Y-flip still applies to 2D faces on DesktopGL.

---

### E14-T04 — Several lamps do not share one look

**Story:** E14-US2 · **Depends on:** E14-T03 · **Size:** M

Remove point-map aim at the union of closed casters (and “look down only when none”). Each point light’s faces are from **its** origin only.

**Done when**
- [ ] Two point lights with a cube under each on a long thin slab each darken their own pool (within the three-light cap).
- [ ] Self-test: look/FOV no longer depends on a scene-wide caster AABB.

---

### E14-T05 — Runtime and stock `diffuse`

**Story:** E14-US3 · **Depends on:** E14-T03 · **Size:** M

Same six-face depth in the `WorldShadows` scaffolder template (write-if-missing). Stock `effects/diffuse` samples point cubemaps the same way as `Lighting.fx` when it already declares the shadow maps.

**Done when**
- [ ] New worlds get the template; existing SuperSmasher Runtime files are not overwritten.
- [ ] Missing Runtime depth effect still zeroes `ShadowStrength` rather than darkening unbound samplers.

---

### E14-T06 — Fallback and budget

**Story:** E14-US4 · **Depends on:** E14-T02 · **Size:** S

If cubemap allocate or bind fails, keep E11 fallback (`BasicEffect` or skip that light’s maps), one status line, world not dirty. Per-face size follows the T01 budget so three point lights at Very High do not take down the viewport.

**Done when**
- [ ] Forced allocate failure still shows meshes.
- [ ] Resolution policy is what Settings describes (document if cubemap faces are one step below 2D maps).
