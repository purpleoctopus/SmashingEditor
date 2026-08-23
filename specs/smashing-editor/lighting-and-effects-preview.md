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

Types in scope: **directional, point, spot** (colour, intensity, range, inner/outer cone for spot). **Shadow maps** are in scope as E11-T07 (occluders darken receivers). Out of scope: area lights, cascaded shadow maps, lightmaps, IBL.

### Shadow maps (E11-T07)

The viewport renders a depth map from each preview light (same three-light cap as the `BasicEffect` pack) and samples it when drawing meshes (2×2 PCF, slope and normal bias). A cube behind another cube along the sun is dark. The ground stays a grid — there is no fake floor blob.

**Known limits (accepted):** grazing faces can still acne; a point light is one frustum, not a cubemap; several “correct” HLSL changes make meshes vanish or empty the map on DesktopGL. Diagnosis, references, and a do-not-retry list: [issues/e11-shadow-map-preview.md](./issues/e11-shadow-map-preview.md).

- **Directional:** the map is an orthographic fit around the scene along the sun **direction**. Moving the gizmo does not change the map; rotation does.
- **Spot:** perspective from the light origin, field of view from the outer cone, far plane = range.
- **Point:** one perspective map from the origin toward the scene (not a cubemap). Occluders in that frustum darken receivers; faces the lamp sits on are not a full cubemap.
- No authored lights → one map from the default key-light direction.
- Hidden lights skip. A missing `Lighting.xnb` (or a GPU that cannot allocate the maps) keeps `BasicEffect` with no shadows. Failure never blanks the frame or dirties the world.

`Lighting.fx` is compiled with MGCB's EffectProcessor through Wine/`fxc` (`scripts/compile-editor-effects.sh`). The editor loads the committed `Content/Lighting.xnb`. CI does not compile HLSL.

### Preview cap

DesktopGL `BasicEffect` has three directional slots. The editor packs up to **three** enabled, valid lights into those slots. Point and spot are approximated from the **shaded object's origin** (direction toward the object, distance attenuation, spot cone). Invalid or disabled lights are skipped; extras over the cap are skipped. One status line names the skip; the frame still draws. Light markers (cross + direction arrow) draw in the viewport.

A host-compiled `Lighting.fx` drives mesh lighting and shadow maps when `Content/Lighting.xnb` loads. Without it, the three-slot `BasicEffect` pack remains the fallback. Compile with Wine via `scripts/compile-editor-effects.sh`. **Settings → Render lights** turns the preview off (unlit meshes, no shadow maps); light gizmos still draw. The preference persists in `editor.settings.json`.

## Cameras

Each world has a **Main Camera** object (`Kind = Camera`, `Main = true`, default id `main`) plus optional extras from **Object → Add Camera**. Eye is `Position`; aim is `Rotation` (identity looks along −Z); FOV is `FovDegrees`. The frustum marker is half the default grid width deep. `V` toggles free orbit and Main. Extra cameras are under **View → Cameras**. Legacy `Settings.Camera` is still read; capture writes the looked-through camera object, not that settings field.

## Custom effects

The editor must not run SuperSmasher (or any game) shader *code* by referencing the game. It may:

1. Resolve an effect file relative to the profile (`effects/tint` → `.mgfxo` preferred, then `.fx`).
2. Map an object to that effect plus optional extra maps (`render.effect`, `render.maps`).
3. Fall back to `BasicEffect` when the file is missing, the technique is incompatible, or a parameter is unbound.

**Compiled `.mgfxo` is the loadable format** for *world* effects (`new Effect(device, File.ReadAllBytes(path))`). Raw world `.fx` is **not** compiled while the editor is running. Assigning `.fx` reports one status line and keeps `BasicEffect`. Authors compile with MGCB EffectProcessor and commit the `.mgfxo`. The editor's own `Lighting.fx` is a separate, precompiled `Lighting.xnb` (Wine, `scripts/compile-editor-effects.sh`). Sample source: `SmashingEditor/samples/world/assets/effects/tint.fx` — not assigned on the sample crate.

Blender materials are **not** an input. Export stays glTF + PNG maps. Masks are extra textures under `assetRoot`, same as albedo. Parameter names are authored on the object (`Maps = [ new WorldEffectMap { Parameter = "MaskTexture", Asset = "decals/poster" } ]`). The conventional extra-map name is **`MaskTexture`**, with `MaskEnabled` / `TextureEnabled` as float-or-bool flags the editor sets when those parameters exist. The game binds the same files in its own `Effect`.

Do not revive built-`.xnb` effect preview as the only path (E8-T14). A compiled effect file the *editor* understands is allowed; a `ContentManager` pointed at the game’s output folder is not the product.

## Fallback (non-negotiable)

Same as E8: every failure is a placeholder or `BasicEffect`, reported once, never a crash, never a dirty world. Save isolation is unchanged. A missing effect path still writes to the world file; absence of the file on disk does not.

## Out of scope

- Animation, skinning, morph targets (still [backlog](./backlog.md)).
- Authoring HLSL inside the editor.
- Matching Cycles/EEVEE.
- Cascaded shadow maps, cubemap point-light shadows, or lightmaps (E11 is a single 2D map per preview light).
- In-editor play mode or physics.
- Loading `SuperSmasher.Client` or any consumer assembly.
- Compiling `.fx` on Linux without Wine.
