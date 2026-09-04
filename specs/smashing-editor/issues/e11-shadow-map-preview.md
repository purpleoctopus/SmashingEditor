# ISS-E11-01 — Shadow-map artifacts and DesktopGL shader traps

**Status:** Open — E11 ships object-on-object shadows; remaining acne/aliasing at some angles is **accepted** for now.  
**Epic:** [E11](../epics/11-lighting-and-effects-preview.md) · design: [lighting-and-effects-preview.md](../lighting-and-effects-preview.md)  
**Code:** `SmashingEditor.App/Content/Lighting.fx` (+ committed `Lighting.xnb`), `Viewport/SceneShadows.cs`, `Viewport/ShadowProjection.cs`, `Viewport/PlaceholderRenderer.cs`  
**Do not “just tweak the .fx” without reading [Do not retry](#do-not-retry).** Several “correct” textbook changes make meshes vanish or empty the map on DesktopGL.

## What shipped (keep this)

- Per-light tiles in **one** shared 2D depth atlas (`SurfaceFormat.Single`, `Depth24`, **Settings → Shadow resolution** is the GPU edge: Low 1024, Medium 2048, High 4096, Very High 8192). `SceneShadows.PointAtlasSize` is that value (no 4× bump — Medium/High used to collapse to 8192). `RenderTargetUsage.PreserveContents`. Shader slots stay **3** (`SceneLighting.MaxShaderShadowSlots`); up to **8** casters pack into the atlas (`MaxAtlasLights`). Lighting collects up to **256** visible lights; each mesh samples up to **9** (3 primary slots + additional from a 72×1 buffer: 9 texels/light, including atlas rect + VP rows). Packed extras sample `ShadowMap0` with that rect. Per-light type / color / strength / bias / near live in a **16×1** `ShadowLightParams` buffer (2 texels × 8 casters) so MeshLit does not grow extra `LightBias0` uniforms. **Settings → Shadow strength** (0–1) scales every lamp. Inspector **Shadow Type None** skips the atlas (the light still illuminates). Soft is 2×2 PCF on directional/spot; point Soft stays 1 tap. **Shadow Resolution** on a light is a requested tile capped by the Settings atlas.
- Depth technique `ShadowDepth`: vertex shader writes clip to `POSITION` and copies **`clip.zw` into a TEXCOORD**; pixel shader stores `z/w`. **Do not** copy `POSITION.zw` after MGFX remap. **Do not** add `LightViewProjection` beside `LightViewProjection0`. **Do not** store per-pixel depth from a world-pos interpolator × extra VP.
- Lit technique `MeshLit`: Lambert + attenuation + cone; primary lights sample **the shared atlas** at `ShadowRect0–2`. `LitPS` always outputs **alpha 1**. Untextured meshes bind a 1×1 white albedo.
- Compare (XNA / Felsir / MonoGame forum): UV `xy * 0.5 + 0.5`, then **`uv.y = 1 - uv.y`**. In shadow if `current - bias > stored`. Clip Z is already `[0, 1]` (MonoGame/DX matrices) — **do not** apply LearnOpenGL’s `z * 0.5 + 0.5`.
- Depth raster: **thin** meshes (min AABB / max AABB < 0.25 — floors, cards) **front-cull** (`CullCounterClockwiseFace`) so the receiving face is not in its own map. **Closed** meshes (cubes) and sprites use **`CullMode.None`**: a top-down point map otherwise stores only the farther bottom, which shrinks in perspective and leaves a lit ring around a cube sitting on a slab. Closed casters also **inset along the normal** (`CasterInset = 16 / mapSize`) on **directional/spot** maps so extra CullNone fronts do not self-shadow. **Point cubemap faces skip that offset** (each face translating along its own normal leaves the −Y square larger than the side trapezoid) but still pass a non-zero `CasterInset` as a closed-mesh flag. They also **`clip(N·(light − pos))`** when `CasterInset > 0` and the light is a point/spot so only faces toward the light write: `CullNone` otherwise keeps cube sides that face *away* from an overhead lamp, and those overlap the top at each 90° corner. Do not use `clip.w` for this (look-axis depth does not change on vertical sides). Thin casters keep inset 0 and skip the clip. Do not `CullClockwise` on the shadow RT. Color pass stays `CullClockwise`.
- Bias in the kept shader: min `0.001`, slope `0.01 * (1 - N·L)` plus `10 * texelSize * (1 - N·L)` so Low/Medium maps get more acne protection. Receiver offset is **along the light ray, away from the light** (`worldPos - toLight * 0.04`). Directional/spot use centered **2×2 PCF** in atlas UV. Point cubemap faces stay **1 tap** (not atlas 2×2 — that grew crosses). Receiver PCF does **not** shrink lamp-move stair-steps: those are the caster silhouette quantized to face texels, projected × umbra length. Each Settings step doubles the atlas (1024 / 2048 / 4096 / 8192) so quality is visible; Low point faces are 256² and stair-step more. C# `BindReceivers` overwrites the .fx defaults. Changing `SampleShadow` / `DepthVS` requires a **Lighting.xnb rebuild** and a full editor restart.
- **Directional:** ortho fitted to scene bounds along travel. Gizmo **position ignored**.
- **Spot:** perspective from origin, FOV = `2 * outerCone`. Near/far fitted from the scene **AABB in light view** (a large floor's bounding sphere would leave near at 0.2 and flatten distant cubes). Near floor `0.2`.
- **Point:** six faces from the origin packed in a 4×2 **block** on the shared atlas ([E14](../epics/14-point-light-cubemap-shadows.md)). HLSL face UV is `(0.25, 0.5) * ShadowRect.zw` (block aspect), not `0.25` on both axes (that was the old square per-light map and samples the wrong cells). Face pick is the 90° largest-axis octant. Render/sample FOV is **90° + 4° guard** (Unity URP `fovBias` / HDRP guard angle): a caster on the 45° join is inside the face instead of on the clip plane. Soft filter: **1 tap**. GPU atlas equals Settings (Low 1024 … Very High 8192). Point cubemap faces **skip `CasterInset` along the normal** (that offset made the −Y square larger than the side trapezoid). `CasterInset` still flags closed meshes for `clip(N·(light − pos))`. Gizmo rotation and scene AABB do not aim the faces. Do not union adjacent faces. Do not widen to 120°.
- Casters: visible meshes and sprites. Cameras/lights skip. Custom-effect meshes still **cast**; they **receive** when the effect declares `ShadowMap0` (stock `diffuse.fx` does).
- Grid is **lines only**, drawn **after** the shadow RT switch (DesktopGL discards the backbuffer).
- Missing `Lighting.xnb` → `BasicEffect`; never crash / never dirty the world. Recompile: `SmashingEditor/scripts/compile-editor-effects.sh` (Wine). **Do not** add `Lighting.fx` to `Content.mgcb` (CI has no Wine). Reload the effect with a **full editor restart** (`Content.Load` once).

Planar “blob” shadows on `groundY` and a fake ground quad were rejected: the floor is a grid.

## Symptoms (still expected)

| What you see | Cause |
|--------------|--------|
| Dark jagged blotch / oval on a **tilted** face, often under a **close point or spot** | Shadow acne: one map texel covers a range of depths; fragments on the far side of the texel fail the compare. Perspective + a light almost on the mesh makes a hard disc (near-plane hole at the gizmo, shadowed ring around it). |
| Stair-step shadow silhouettes; long umbrae jump more when the lamp moves | Face texel projected × umbra length. Receiver PCF does not move that edge. Raise **Shadow resolution**; each step doubles the atlas. |
| Cube behind an occluder still bright until you hide other lights | Each light has its own map. Lamp/spot fill in what the sun occludes unless those maps also cover that direction. Point lights occlude on the cubemap face that sees the receiver. |
| Face the lamp sits on self-shadows | Thin slabs / sprites still write both sides (`CullNone`). Closed cubes write **back faces** only; the lit front should not acne. |

This is preview quality, not cascaded / contact-hardening shadows. Cubemap point lights are [E14](../epics/14-point-light-cubemap-shadows.md), not an ISS-E11-01 code tweak.

## References (what we compared)

| Source | What we took | What we must not copy blindly |
|--------|----------------|------------------------------|
| [LearnOpenGL — Shadow Mapping](https://learnopengl.com/Advanced-Lighting/Shadows/Shadow-Mapping) | Slope bias `max(k * (1 - N·L), minBias)`; compare `current - bias > closest`; front-cull **only** for thick closed meshes | `proj.z * 0.5 + 0.5` (GL NDC `[-1, 1]`). MonoGame clip Z is already `[0, 1]`. `k = 0.05` is sized for a ~6-unit ortho; our sun frustum is larger → peter panning. |
| XNA Community `DrawModel.fx` / [Felsir MonoGame chapter 4.3](https://github.com/Felsir/MonogameTetrisTutorial) | Store `z/w`; UV Y flip; `ourdepth = z/w - bias`; `if (stored < ourdepth)` shadow; `SurfaceFormat.Single`; clear to white | Dividing `z/w` in the VS is wrong for **perspective** large triangles, but copying `POSITION` to a texcoord **breaks this GL compiler**. |
| [XNA How To: Implement Shadow Mapping](https://learn.microsoft.com/en-us/previous-versions/windows/xna/bb975671(v=xnagamestudio.30)) | Same UV; inverted depth `1 - z/w` in that sample | Mixing inverted store with non-inverted compare (or the reverse) lights or darkens everything. |
| [Riemer / IT Carlow ShadowMap](https://glasnost.itcarlow.ie/~powerk/xna/shading/ShadowMapping.html) | Divide `z/w` in the **pixel** shader | Requires a clip-space interpolator. See [Do not retry](#do-not-retry). |
| [MonoGame forum — shadow mapping](https://community.monogame.net/t/shadow-mapping-on-monogame/8212) | Y flip; `clamp(0.001 * tan(acos(N·L)), 0, DepthBias)`; optional PCF; `SamplerStates[1] = PointClamp` | Large PCF kernels + `ddx` blew up self-shadow or killed `MeshLit` here. |
| [Microsoft — improve shadow depth maps](https://learn.microsoft.com/en-us/windows/win32/dxtecharts/common-techniques-to-improve-shadow-depth-maps) | Tighten near/far; slope-scale bias | Hardware `RasterizerState.DepthBias` does **not** offset **color-stored** depth (our VS `TEXCOORD`). |

## Why DesktopGL is the hard part

`Lighting.fx` compiles to **ps_3_0 / vs_3_0** (`#if OPENGL`). MGFX translates HLSL → GLSL. Several legal SM3 programs produce a `MeshLit` that **does not draw** (meshes invisible with Render lights on) or a `ShadowDepth` that **writes 1** (map looks cleared; nothing is in shadow).

There is no useful GL compiler log in the editor. The test is: full restart, meshes still solid, occluder still darkens a receiver.

### Do not retry

These were tried. They either blank meshes, empty the map, or eat contact shadows. Do not reintroduce them “just to match a tutorial.”

| Approach | What happened |
|----------|----------------|
| `ddx` / `ddy` slope bias in `MeshLit` | Meshes **invisible** whenever lights are on. |
| Extra `LitVS` interpolators (world/light clip per light, linear depth, type-split depth) | Same: `MeshLit` dies on GL. |
| Copy `output.DepthZW = output.Position.zw` and divide in `DepthPS` | `w` often 0 after MGFX remaps `POSITION`. Store saturates to **1**. Compare never shadows. Color pass still draws. |
| LearnOpenGL `z * 0.5 + 0.5` on store **and** sample | Consistent but uses half the `[0, 1]` range → more acne. |
| That remap on only one side | Everything lit or everything shadowed. |
| `CullClockwise` on the **shadow** target | OpenGL RT Y-flip reverses winding; fronts culled; map stays **white**; no occlusion. |
| `CullCounterClockwiseFace` on **sprites / thin slabs** | The plane is culled or back ≈ front; no cast. Meshes keep this cull; sprites stay `CullNone`. |
| Large constant NDC bias + `worldPos + normal * k` | Peter panning; a cube sitting just behind another stayed lit. |
| Skip point/spot maps (white dummy) | Those lights **never occlude**. Lamp/spot fill the back of a sun-shadowed cube. |
| Multiply **all** lighting by the directional shadow | Hides the fill, but then lamp/spot do not have their own occlusion. |
| Hardware `DepthBias` / `SlopeScaleDepthBias` on the depth raster | Does not change the **color** depth we store. |
| Linear distance `length(world - light) / range` in both passes | Right for close point lights; needed extra depth interpolators / branches that broke `MeshLit`. |
| Extra `float4x4 LightViewProjection` beside `LightViewProjection0` | fxc packs them as one array. Depth PS stores garbage / world-Z; whole faces self-shadow at any lamp distance. |
| Extra `LightBias0–2` / `LightSoft0–2` uniforms for per-light inspector fields | `diffuse.fx` is already at `ps_uniforms_vec4[32]`. Pack per-light bias / strength / tint / near into the 16×1 `ShadowLightParams` texture instead. |
| DepthPS `WorldPos × ShadowViewProjection` (or any second VP) | DepthPS compiles to `ps_uniforms_vec4[2]`; stored depth is not the light camera. Large face triangles, independent of lamp. |
| Aim the point map at the scene AABB centre, or let a floor push FOV to 170° | Umbra sits at the far/oblique edge of the map → trapezoid on the floor; cube starved of texels. Do not aim at the floor. |
| Always look the point map straight down (single frustum) | A lamp beside a cube stores a top-down stamp; the umbra behind is missing. E14 uses six 90° faces instead. |
| TextureCube / extra `samplerCUBE` / `texCUBElod` in MeshLit | Not used. Extra sampler types and cube lod sit next to the interpolator/pack traps that blanked MeshLit. E14 samples six faces from the existing `Texture2D` atlas with `tex2Dlod`. |
| Reconstruct `CreateLookAt` × 90° as a `float4x4` in `SamplePointShadow` | Uniform VPs are transposed on upload; a matrix built in the pixel shader is not. −Y’s 3×3 equals its transpose, so overhead umbra still lined up. +X does not: a lamp beside a cube only showed the short −Y stamp under it. Sample with per-axis UV/`z/w` (`TryPointFaceUvDepth`). |
| Point-map compare in clip `z/w` with `ShadowBias + 8 * texelSize` | `far = range` packs z/w to ~0.98 by ~8 units. That NDC fudge is bigger than the cube-vs-floor delta, so contact peter-pans and the umbra vanishes at High while Very High still shows it (looks like range shrank). DepthPS still stores `z/w`; `SamplePointShadow` inverts to look-axis distance and biases in **world** units. |
| 2×2 PCF in **atlas UV** on cubemap point umbrae | A square UV kernel grows **both** edges past each 90° corner, so an overhead cube shows axis-aligned “crosses” at Low/Medium. Point maps stay **1 tap**; directional/spot keep atlas 2×2. |
| Point PCF with Unity’s fixed `1/128` offset | Sub-texel on our atlas — no visible change to lamp-move stair-steps. |
| Sample point faces with `0.25 * rect.zw` on **both** axes after shared 4×2 packing | A packed point block is 4 faces × 2 faces (`rect.w` is half a square map). That UV reads the wrong cells; every lamp’s umbra is garbage. Face size is `float2(0.25, 0.5) * rect.zw`. |
| Dual-sample `min(lit)` + 120° overlap | Adjacent 120° silhouettes are different perspectives of the same cube. Union glues a narrow strip to a wider trapezoid. Keep 90°+4° guard and 1 tap. Do not fit FOV to the floor AABB (170° trap). |
| Dual-sample `max(lit)` at the 45° join | Intersection eats pits in the trapezoid. Stay 1 tap. |
| `CasterInset` along the normal on point cubemap faces | Each face translates along its own normal: the top’s XZ outline stays, the wall moves in. The square is larger than the trapezoid (stacked offset quads). Point faces skip the offset; spot/directional keep it. |
| `clip.xy *= 1 - CasterInset` to eat overhead pluses | Normal inset does not shrink the top in XZ, but scaling clip toward the look centre only peter-pans. |
| `clip.w - clipN.w` to drop cube sides | `clip.w` is look-axis depth. Overhead cube sides barely change `w`, so they still write. |
| 1-tap still leaving pluses on an overhead cube | Point maps stay 1 tap. The pluses are `CullNone` **back faces** (cube sides) overlapping the top at corners. A close lamp (~0.6 above the top in the saved EmptyWorld) puts those corners at NDC ~0.8; zooming the camera turns 1–2 extra texels into teeth. Closed casters (`CasterInset > 0` and a point/spot origin) `clip(N·(light − pos))` so only faces toward the light write. Thin/sprites keep inset 0 and skip the clip. Do not `CullClockwise` on the RT. Do not add a new light-position uniform (use `LightPosition0` / `LightType0` already on MeshLit). |

## What actually works (constraints for a future fix)

1. **Keep `MeshLit` interpolators as they are** (`Normal`, `TexCoord`, `WorldPos`). Add complexity only in `SampleShadow` / uniforms, and test that meshes still draw.
2. **Keep `ShadowDepth` on `LightWorldViewProjection` only.** Per-pixel `z/w` is `clip.zw` in a TEXCOORD (the mul result, not `POSITION.zw`). Extra DepthPS matrices/`WorldPos` alias or pack into two vec4s. Point **sampling** may invert that stored `z/w` to look-axis distance; do not store linear depth in DepthPS.
3. **Y-flip UV always** on DesktopGL when sampling these RTs.
4. **`tex2Dlod`** for the map (ps_3_0 after a branch). Point filter, clamp.
5. **Thin meshes front-cull on the depth pass** (write back faces). **Closed cubes and sprites `CullNone`**. Do not `CullClockwise` on the shadow RT (empties the map on DesktopGL).
6. **Per-light shadow multiply**, not a single sun mask.
7. **Restart the process** after changing `Lighting.xnb`. Reloading the world is not enough.
8. **Do not compile `Lighting.fx` through `Content.mgcb` in CI.**

A later quality pass that is still in-profile for E11: more PCF taps (watch ps_3_0 sample count), tighter directional near/far, texel-snapped directional maps. Cubemap point lights are [E14](../epics/14-point-light-cubemap-shadows.md). Still backlog: cascaded directional maps, hardware comparison samplers, SM4+.

## Files to touch for a real fix

- `SmashingEditor.App/Content/Lighting.fx` → `scripts/compile-editor-effects.sh` → commit `Lighting.xnb`
- `SceneShadows.cs` (size, bias uniforms, raster)
- `ShadowProjection.cs` (frustum; point look target; near plane)
- This issue: close it only when grazing acne is gone **and** meshes stay visible with lights on.
