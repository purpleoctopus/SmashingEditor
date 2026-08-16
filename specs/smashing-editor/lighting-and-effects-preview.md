# Lighting & effects preview (after-MVP)

Scheduled as [Epic E10](./epics/10-lighting-and-effects-preview.md). E8 preview stays `BasicEffect` plus one diffuse map until this epic is built.

## Why this is possible

The editor is **JIT** and already owns mesh draw calls. MonoGame DesktopGL can:

- Drive `BasicEffect` with multiple `DirectionalLight` slots, or a small custom lighting `Effect`.
- Load an `Effect` from a file the editor compiled or from a precompiled `.mgfxo` on disk.
- Bind extra `Texture2D`s (masks, extras) as shader parameters.

None of that requires `Assembly.Load` of a game. The same independence rules as E8/E9 apply: **paths in a profile**, not a project reference.

## Why E8 did not include it

Layout is the editor’s job. Blender shader graphs, PBR layers, and game-specific HLSL do not round-trip through the hand-written glTF reader, and pretending they do would make preview look “final” when it is not. E8 documents that mismatch and tells authors to check the running game. E10 narrows the gap **without** promising pixel match.

## Lights

Two placements; **E10-US2 must pick one** before code:

| Placement | Saved where | Consumer impact |
|---|---|---|
| View-only rig | Editor settings or `editor.profile.json` | None. Like orbit speed. |
| Authored lights | `WorldSettings` (and JSON `settings`) | Every consumer that wants parity must apply the same lights. Omit/default so existing worlds load. |

Default until that decision: a **view-only** rig that does not touch the world file. Authored lights are the larger change and need a data-model bump discussion (additive fields, no `version` bump if omitted values match today’s look).

Types in scope: **directional, point, spot** (colour, intensity, range, inner/outer cone for spot). Out of scope for this epic: area lights, shadows, lightmaps, IBL.

## Custom effects

The editor must not run SuperSmasher (or any game) shader *code* by referencing the game. It may:

1. Resolve an effect file relative to the profile (`effects/toon.mgfxo`, or an `.fx` the editor compiles with a documented DesktopGL profile).
2. Map an object (or an asset name) to that effect plus optional extra maps.
3. Fall back to `BasicEffect` when the file is missing, the technique is incompatible, or a parameter is unbound.

Blender materials are **not** an input. Export stays glTF + PNG maps. Masks are extra textures under `assetRoot`, same as albedo. The game binds the same files in its own `Effect`; the editor binds them only if the profile (or a small sidecar JSON next to the asset) names the parameter.

Do not revive built-`.xnb` effect preview as the only path (E8-T14). A compiled effect file the *editor* understands is allowed; a `ContentManager` pointed at the game’s output folder is not the product.

## Fallback (non-negotiable)

Same as E8: every failure is a placeholder or `BasicEffect`, reported once, never a crash, never a dirty world. Save isolation is unchanged.

## Out of scope

- Animation, skinning, morph targets (still [backlog](./backlog.md)).
- Authoring HLSL inside the editor.
- Matching Cycles/EEVEE.
- In-editor play mode or physics.
- Loading `SuperSmasher.Client` or any consumer assembly.
