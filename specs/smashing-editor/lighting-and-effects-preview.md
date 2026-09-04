# Lighting & effects preview

Scheduled as [Epic E11](./epics/11-lighting-and-effects-preview.md). E8 preview stays `BasicEffect` plus one diffuse map unless this epic's fields are set.

## Why this is possible

The editor is **JIT** and already owns mesh draw calls. MonoGame DesktopGL can:

- Drive `BasicEffect` with multiple `DirectionalLight` slots, or a small custom lighting `Effect`.
- Load an `Effect` from a precompiled `.mgfxo` on disk.
- Bind extra `Texture2D`s (masks, extras) as shader parameters.

None of that requires `Assembly.Load` of a game. The same independence rules as E8/E9 apply: **paths in a profile**, not a project reference.

## Why E8 did not include it

Layout is the editor’s job. Blender shader graphs, PBR layers, and game-specific HLSL do not round-trip through the hand-written glTF reader, and pretending they do would make preview look “final” when it is not. E8 documents that mismatch and tells authors to check the running game. E11 narrows the gap **without** promising pixel match.

## Lights — authored as scene objects (E11-T01)

**Decision:** lights are **scene objects** (`Kind = Light`), the same list as meshes, sprites, and cameras. They use the same gizmos and transform controls. `transform.position` is the origin; `transform.rotation` aims directional and spot (identity aims down); `render.visible` is enabled. Omit light objects, or hide them all, to keep the editor's default `BasicEffect` rig (`EnableDefaultLighting`). Do **not** bump `version`.

Rationale: a separate Lights panel made lights second-class and hid them from the same placement/gizmo workflow as everything else. Consumers that want editor/game parity apply light objects; consumers that ignore them still compile. SuperSmasher's obligation is recorded in [consumers/supersmasher.md](./consumers/supersmasher.md).

Legacy `WorldSettings.Lights` / JSON `settings.lights` is still **read** and promoted into objects on load. A save writes light objects and drops the settings list.

Types in scope: **directional, point, spot** (colour, intensity, range, inner/outer cone for spot). Each light has Unity-style **shadow** fields: type (None / Hard / Soft), shadow color, strength, requested tile resolution, bias, normal bias, near plane. **Shadow maps** are in scope as E11-T07 (occluders darken receivers). Out of scope: area lights, cascaded shadow maps, lightmaps, IBL.

### Shadow maps (E11-T07)

The viewport renders **one** shared depth atlas (`SceneLighting.MaxAtlasLights` casters packed Unity-URP-style). The shader still has three primary shadow slots; a 4th packed lamp samples the same atlas from the additional-light buffer. Hard is 1 tap; Soft is 2×2 PCF on directional/spot (point Soft stays 1 tap — cubemap 2×2 grew crosses). Slope and normal bias. A cube behind another cube along the sun is dark. The ground stays a grid — there is no fake floor blob. **Settings → Shadow resolution** is the GPU atlas (1024 / 2048 / 4096 / 8192). **Settings → Shadow strength** scales every lamp. Each light can override type / color / strength / tile resolution / bias / near in the inspector.

**Known limits (accepted):** grazing faces can still acne; point cubemap faces can seam; several “correct” HLSL changes make meshes vanish or empty the map on DesktopGL. Diagnosis, references, and a do-not-retry list: [issues/e11-shadow-map-preview.md](./issues/e11-shadow-map-preview.md).

- **Directional:** the map is an orthographic fit around the scene along the sun **direction**. Moving the gizmo does not change the map; rotation does.
- **Spot:** perspective from the light origin, field of view from the outer cone, far plane = range.
- **Point:** six 90° faces from the origin in a 4×2 atlas on the same 2D map ([E14](./epics/14-point-light-cubemap-shadows.md)). Far = range; near = 0.2. Gizmo rotation and scene AABB do not aim the faces. Directional/spot stay one frustum.
- No authored lights → one map from the default key-light direction.
- Hidden lights skip. A missing `Lighting.xnb` (or a GPU that cannot allocate the maps) keeps `BasicEffect` with no shadows. Failure never blanks the frame or dirties the world.

`Lighting.fx` is compiled with MGCB's EffectProcessor through Wine/`fxc` (`scripts/compile-editor-effects.sh`). The editor loads the committed `Content/Lighting.xnb`. CI does not compile HLSL.

### Preview cap

DesktopGL `BasicEffect` has three directional slots (fallback only). Authored preview collects up to **256** visible lights (URP desktop per-camera cap). Each mesh is lit by up to **9** of those (1 main + 8 additional, URP Forward). **One shared shadow atlas** holds as many casters as fit (`MaxAtlasLights` = 8); the pixel shader has three `LightViewProjection` / `ShadowRect` slots, and packed extras sample the same atlas from the additional-light buffer. Lights that do not fit a tile still illuminate. Invalid or disabled lights are skipped; extras over 256 are skipped. One status line names the skip; the frame still draws. Light markers (cross + direction arrow; a spot also draws inner/outer cone edges at **range**) draw in the viewport.

A host-compiled `Lighting.fx` drives mesh lighting and shadow maps when `Content/Lighting.xnb` loads. Without it, the three-slot `BasicEffect` pack remains the fallback. Compile with Wine via `scripts/compile-editor-effects.sh`. **Settings → Render lights** turns the preview off (unlit meshes, no shadow maps); light gizmos still draw. The preference persists in `editor.settings.json`.

## Cameras

Each world has a **Main Camera** object (`Kind = Camera`, `Main = true`, default id `main`) plus optional extras from **Object → Add Camera**. Eye is `Position`; aim is `Rotation` (identity looks along −Z); FOV is `FovDegrees`. The frustum marker is half the default grid width deep. `V` toggles free orbit and Main. Extra cameras are under **View → Cameras**. Legacy `Settings.Camera` is still read; capture writes the looked-through camera object, not that settings field.

## Custom effects

The editor must not run SuperSmasher (or any game) shader *code* by referencing the game. It may:

1. Resolve an effect file relative to the profile (`effects/tint` → `.mgfxo` preferred, then `.fx`).
2. Map an object to that effect plus optional extra maps and scalar/vector overrides (`render.effect`, `render.maps`, `render.params`).
3. Fall back to `BasicEffect` when the file is missing, the technique is incompatible, or a parameter is unbound.

**Compiled `.mgfxo` is the loadable format** for *world* effects (`new Effect(device, File.ReadAllBytes(path))`). Assigning a `.fx` compiles a sibling `.mgfxo` with MGCB EffectProcessor **off the draw thread** when the tool is available (Wine/`MGFXC_WINE_PATH` on Linux) and, if the file sits inside the attached content project, appends it to `Content.mgcb`. MGCB is given a short timeout and a **headless** environment (no editor `DISPLAY` / `LD_LIBRARY_PATH`, so Wine does not block on the OpenGL window). The preview bind identity is the profile/asset root, so a world without `editor.profile.json` does not restart compile every frame. While MGCB runs, the viewport uses the same full-screen blocker as a native file dialog, labelled **Compiling shaders...**. The viewport keeps `BasicEffect` until that compile finishes. Failure (missing tool, Wine, timeout, GPU load, DesktopGL constant-pack overflow, or a draw exception) reports one status line and keeps `BasicEffect`; the world is not dirtied. Success does not spam the status line. The editor's own `Lighting.fx` is a separate, precompiled `Lighting.xnb` (Wine, `scripts/compile-editor-effects.sh`). Every new world project copies `Library/` into `assets/` (today `effects/diffuse.fx`: Lambert + quadratic spec, tint, emissive, optional albedo/mask, and the preview shadow maps). Sample extras: `SmashingEditor/samples/world/assets/effects/tint.fx`. Neither is assigned on the sample crate until you pick it.

Blender materials are **not** an input. Export stays glTF + PNG maps. Masks are extra textures under `assetRoot`, same as albedo. Parameter names are authored on the object (`Maps = [ new WorldEffectMap { Parameter = "MaskTexture", Asset = "decals/poster" } ]`). Scalar and vector uniforms go in `Params` (`Params = [ new WorldEffectParam { Name = "TintColor", Value = [1.15f, 0.95f, 0.75f] } ]`). The inspector lists each authorable uniform from the compiled `.mgfxo` (or `.fx` source when the compiled file is not loaded). Engine-owned matrices, `DiffuseColor`, the object's albedo `Texture` / `TextureEnabled`, and packed light uniforms (`AmbientColor`, `LightCount`, `LightColor0`…) are omitted. The conventional extra-map name is **`MaskTexture`**, with `MaskEnabled` / `TextureEnabled` as float-or-bool flags the editor sets when those parameters exist; an authored `Params` entry wins over the automatic flag. Custom effects that declare `LightCount` receive the same three scene lights as `Lighting.fx`. Those that also declare `ShadowMap0` sample the shared atlas (same 2×2 PCF and bias as `Lighting.fx`, plus `ShadowRect0–2`). Stock `effects/diffuse.fx` does this. **Settings → Shadow resolution** (1024 / 2048 / 4096 / 8192) is the GPU atlas; **Shadow strength** (0–1) scales every lamp. Each light can override type / color / strength / tile resolution / bias / near in the inspector. A game Runtime draws the same atlas when `effects/shadow_depth` is in Content (`WorldShadows`); if that effect is missing it sets `ShadowStrength` to 0 so unbound samplers do not darken the mesh. The game binds the same files and values in its own `Effect`.

Do not revive built-`.xnb` effect preview as the only path (E8-T14). A compiled effect file the *editor* understands is allowed; a `ContentManager` pointed at the game’s output folder is not the product.

## Fallback (non-negotiable)

Same as E8: every failure is a placeholder or `BasicEffect`, reported once, never a crash, never a dirty world. Save isolation is unchanged. A missing effect path still writes to the world file; absence of the file on disk does not.

## Out of scope

- Animation, skinning, morph targets (still [backlog](./backlog.md)).
- Authoring HLSL inside the editor.
- Matching Cycles/EEVEE.
- Cubemap point-light shadows — [E14](./epics/14-point-light-cubemap-shadows.md) (atlas of six 90° faces on the existing 2D map).
- Cascaded shadow maps or lightmaps (E11 is one shared 2D atlas, not CSM).
- In-editor play mode or physics.
- Loading `SuperSmasher.Client` or any consumer assembly.
- Compiling `.fx` on Linux without Wine.
