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
- No extra cubemap-only world fields. Per-light **shadow** type / color / strength / resolution / bias / near are the E11 inspector fields; cubemap sampling still uses those plus Settings atlas size / strength. Six faces pack into a 4×2 block on the **shared** square atlas (`face = tile / 4`). GPU atlas is the Settings size (1024 / 2048 / 4096 / 8192). Shader slots stay three; extra packed casters sample the same atlas.
- Casters, bias, PCF, thin-vs-closed cull, Y-flip, and `Lighting.xnb` via Wine stay the E11 rules unless T01 records a cubemap-specific exception.

## DesktopGL

`Lighting.fx` is `ps_3_0` / `vs_3_0`. `MeshLit` already interpolates `Normal`, `TexCoord`, `WorldPos` and samples three `sampler2D` maps. ISS-E11-01: extra interpolators, `ddx`, a second VP in DepthPS, and linear-depth packing **blank meshes** or **empty the map**.

Cubemap sampling must use that existing `WorldPos` (or an equivalent that already compiles) to pick a face and compare. Do not add a world-space depth interpolator “because textbooks store distance.”

## E14-T01 decision (DesktopGL)

**Keep three `sampler2D` maps.** Each point light writes six 90° faces into that same square RT as a **4×2 atlas** (two cells unused). Face size is `atlas / 4` for one lamp. GPU atlas equals Settings (no 4× bump). Allocate-failure path unchanged.

**Do not use `TextureCube` / `texCUBElod` / extra `samplerCUBE`.** MeshLit already samples three `Texture2D`s; `effects/diffuse` is packed to `ps_uniforms_vec4[32]`. A second sampler type plus cube lod is the class of change that blanked meshes in ISS-E11-01. Depth store stays clip `z/w` per face (`ShadowDepth` unchanged). Sampling maps `worldPos - lightPos` onto the matching face’s axes (same as `CreateLookAt`, no in-shader `float4x4` — see ISS-E11-01) and `tex2Dlod`s the atlas cell. Y-flip stays.

Gizmo rotation does not aim faces. Far plane is range. Scene AABB / union of casters does not steer any face.

Depth per face still follows the working store: `ShadowDepth` writes `z/w` from `clip.zw` in a TEXCOORD, one `LightWorldViewProjection` per draw. Six draws (or six RT slices), not a geometry-shader replicate.

## Runtime parity

The editor and `WorldShadows` (scaffolder **write-if-missing**) must depth-render the same faces. Stock `effects/diffuse` samples them when it already declares `ShadowMap0`. Do not overwrite a game’s existing Runtime files. SuperSmasher stays a path consumer, not a project reference.

## Out of scope

Cascaded directional maps, hardware comparison samplers, SM4+, raising the light cap, lightmaps. Face seams and grazing acne remain preview-quality unless a fix is already on the ISS-E11-01 “what actually works” list.
