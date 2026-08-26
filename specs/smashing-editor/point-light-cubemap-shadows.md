# Point-light cubemap shadows

Scheduled as [Epic E14](./epics/14-point-light-cubemap-shadows.md). E11 preview lighting and the three-light cap stay [lighting-and-effects-preview.md](./lighting-and-effects-preview.md). DesktopGL traps stay [ISS-E11-01](./issues/e11-shadow-map-preview.md) — read that do-not-retry list before changing `Lighting.fx`.

## Why E11’s one frustum is not enough

E11 stores **one** perspective depth map per point light (not six). Look and FOV are a compromise:

| Aim / FOV | Lamp above a cube | Lamp beside a cube |
|-----------|-------------------|--------------------|
| Always down, ~90° | Floor umbra under the lamp | Top-down stamp; umbra behind is short or missing |
| At the **union** of every closed caster | Local cube often outside the frustum; floor pools stay fully lit | Same shared look; a long hallway of cubes aims at empty air in the middle |
| At **one** cube, FOV fitted to that AABB | Cube is in the map; the floor *around* the footprint is outside it — no visible contact umbra | Silhouette and floor *behind* along the look axis work |

Unity’s point shadows are a **cubemap**: six 90° faces from the origin (±X, ±Y, ±Z). The −Y face is the overhead floor map; a side face is the “lamp beside cube” map. One 2D look cannot be both. Further 2D aim/FOV tweaks are the wrong fix; that work stays on E11 as accepted preview limits.

## What E14 changes

- **Point** lights: six 90° depth faces from the light origin, far plane = range. Sample by direction `worldPos - lightPos` (cubemap or equivalent face select). Gizmo rotation still ignored.
- **Directional** and **spot**: unchanged 2D maps (sun fitted to the scene; spot cone from origin).
- No new world fields. **Settings → Shadow resolution / strength** still apply. Six faces cost more VRAM and draw time than one map: the implementation may use a **per-face** size smaller than the 2D setting (decision in E14-T01). The three-light cap stays.
- Casters, bias, PCF, thin-vs-closed cull, Y-flip, and `Lighting.xnb` via Wine stay the E11 rules unless T01 records a cubemap-specific exception.

## DesktopGL

`Lighting.fx` is `ps_3_0` / `vs_3_0`. `MeshLit` already interpolates `Normal`, `TexCoord`, `WorldPos` and samples three `sampler2D` maps. ISS-E11-01: extra interpolators, `ddx`, a second VP in DepthPS, and linear-depth packing **blank meshes** or **empty the map**.

Cubemap sampling must use that existing `WorldPos` (or an equivalent that already compiles) to pick a face and compare. Do not add a world-space depth interpolator “because textbooks store distance.” T01 exists to prove `TextureCube` vs six `Texture2D` faces vs `texCUBElod` on this compiler **before** rewriting the depth pass.

Depth per face still follows the working store: `ShadowDepth` writes `z/w` from `clip.zw` in a TEXCOORD, one `LightWorldViewProjection` per draw. Six draws (or six RT slices), not a geometry-shader replicate.

## Runtime parity

The editor and `WorldShadows` (scaffolder **write-if-missing**) must depth-render the same faces. Stock `effects/diffuse` samples them when it already declares `ShadowMap0`. Do not overwrite a game’s existing Runtime files. SuperSmasher stays a path consumer, not a project reference.

## Out of scope

Cascaded directional maps, hardware comparison samplers, SM4+, raising the light cap, lightmaps. Face seams and grazing acne remain preview-quality unless a fix is already on the ISS-E11-01 “what actually works” list.
