# Asset preview

The editor renders a world's **real sprites and models**, not placeholders. Placeholders remain only as the fallback for an asset that is missing, unresolvable, or in a format the editor cannot read.

Scheduled as [Epic E8](./epics/08-asset-preview.md). Importing new assets is [E9](./epics/09-asset-import.md). Custom lights and shader preview are [E11](./epics/11-lighting-and-effects-preview.md).

## Source-first, with a fidelity caveat

Two things could be loaded: the **source asset** an artist produced (`crate.png`, `crate.gltf`) or the **built `.xnb`** the game's MGCB produces from it. The editor loads sources by default:

- No dependency on the game having been built, so a fresh clone previews immediately.
- No MonoGame version coupling between editor and game, and no `.xnb` format drift.
- No AOT content-reader problem — the fragile part of MonoGame under AOT is exactly the reader lookup this avoids ([aot-constraints.md](./aot-constraints.md)).
- Assets appear the moment they are saved, without a content build.

The cost is that **preview is a close approximation, not a pixel-exact match**, because the pipeline transforms assets on the way to `.xnb`. The known differences are worth naming, since each one produces a specific visual mismatch:

| Pipeline behaviour | Effect if the editor ignores it | Editor's obligation |
|---|---|---|
| `TextureProcessor` premultiplies alpha by default | Transparent edges look brighter or haloed | Premultiply after decoding, matching the default |
| Textures may be resized to power-of-two or compressed (DXT) | Slight blur or colour banding in game, not in editor | Accept; document as expected |
| `ModelProcessor` may apply a scale or generate tangent frames | Model appears at a different size than in game | Read `/processorParam:Scale` from the profile's `contentProject` when present (default 1). Tangent frames are not generated in preview |
| Exporter axis conventions (Z-up vs Y-up) | Model lies on its side | glTF is Y-up; do not auto-rotate. Correct with object rotation (typically X = -90). HUD shows `axis glTF Y-up` |
| Materials, custom shaders, effects | Editor shows flat lit geometry | E8: `BasicEffect` only. Extra lights and custom `Effect` / maps: [E11](./epics/11-lighting-and-effects-preview.md) |

An author verifies once against the running game rather than trusting the editor for final appearance. That trade is deliberate: layout fidelity is what the editor is for, and it buys a preview that always works.

Built `.xnb` preview (E8-US6 / E8-T14) is **not implemented**. Source assets are the only preview path. See [Loading built content](#loading-built-content).

## Sprites

`Texture2D.FromStream` decodes PNG and JPEG with no content pipeline involved. DesktopGL's image path is already exercised under Native AOT by the `--screenshot` mode's `SaveAsPng`, so decoding is expected to work — confirm it in a published binary before relying on it, since that is inference rather than measurement.

**Sizing.** Decided in E8-T01 and written into [data-model.md](./data-model.md#sprite-sizing): world size is `(textureWidth / pixelsPerUnit) * scale.X` by `(textureHeight / pixelsPerUnit) * scale.Y`. Non-square art keeps its aspect; `scale` is a multiplier, not the only size. Default `pixelsPerUnit` is 100. A missing texture still uses the 1×1 placeholder quad. **The editor and every consumer must apply this same formula.**

**Filtering.** Sprites default to point (nearest-neighbour) filtering so low-resolution pixel art stays crisp. The inspector Filter combo writes `render.filter` (`point` or `linear`) on the sprite; preview samples with that mode. Meshes still use linear filtering.

## Models

MonoGame has no runtime model importer, so the editor needs a loader it owns.

**Decided: glTF 2.0 / GLB is the primary authored format.** It is self-contained and widely exported. The editor also previews **Wavefront OBJ** (MagicaVoxel's mesh export): triangles and n-gons, `mtllib` / `map_Kd`, and MagicaVoxel `v x y z r g b` vertex colours baked to a palette when no PNG is present. FBX is rejected as a source format: the pipeline reads it through native Assimp, which is a poor AOT dependency, so an FBX project could only ever preview through built content.

What remains open is the **loader**, not the format (E8-T05):

| Option | Verdict |
|---|---|
| Managed glTF library (e.g. SharpGLTF) | **Rejected** — AOT extras/UnknownNode. [Spike](./spikes/gltf-loader.md) |
| Hand-written minimal GLB / glTF reader | **Adopted.** JSON via source-generated context; vertex data from the binary chunk or external `.bin`. Positions, indices, normals, UVs, and a diffuse texture only. |
| Hand-written OBJ reader | **Adopted** (`ObjModelLoader`). Same mesh caps as glTF. MTL textures stay under the OBJ's folder. |

MGCB 3.8.5.1 **can** build `.glb` with `OpenAssetImporter` / `ModelProcessor` (verified on linux-x64). No conversion step.

Loaded geometry renders with `BasicEffect` and a light rig. The editor reads positions, indices, normals, and a diffuse texture — not materials, animation, skinning, or morph targets. Extra lights and custom `Effect` preview are [E11](./epics/11-lighting-and-effects-preview.md).

## Loading built content

**Decision (E8-T14): do not build this mode.** Source-asset preview is the product. Built `.xnb` preview would require a content build first, couple the editor to the game's MonoGame version and DesktopGL profile, and reintroduce the AOT content-reader problem the source path exists to avoid. The editor is JIT, so the remaining argument (FBX-only-via-xnb) is not worth a second pipeline; FBX stays out of source preview ([Models](#models)). Authors who need pixel-exact checks run the game.

## Resolution and configuration

Preview needs to know where assets live. That is editor-side configuration, so it lives in a profile committed alongside the game but **not compiled** into it, so teammates opening the same world get the same preview.

**File → New** and **Save As** (new project folder) write this default next to the csproj and copy `Library/` into `assets/` (write-if-missing). They never overwrite a profile that is already there. **File → Save** does not create or rewrite the profile — that path is world-file only ([Rules](#rules)).

```json
{
  "assetRoot": "assets",
  "spriteExtensions": [".png", ".jpg", ".jpeg"],
  "modelExtensions": [".gltf", ".glb", ".obj"],
  "pixelsPerUnit": 100
}
```

An existing game whose art already lives under `Content/` (or anywhere else) still adds or edits the file by hand, so the editor does not guess a wrong root:

```json
{
  "assetRoot": "SuperSmasher.Client/Content",
  "contentProject": "SuperSmasher.Client/Content/Content.mgcb",
  "builtContentRoot": "SuperSmasher.Client/bin/Debug/net10.0/Content",
  "spriteExtensions": [".png", ".jpg"],
  "modelExtensions": [".gltf", ".glb", ".obj"],
  "pixelsPerUnit": 100,
  "preferBuiltContent": false
}
```

Paths resolve relative to the profile file, so it is machine-independent. Every field is optional; an absent profile on an existing project means placeholders and a message saying why. It is read through the source-generated JSON context like all other JSON the editor touches.

An `Asset` string resolves as `<assetRoot>/<asset>.<ext>`, probing the configured extensions in order — the same name the game passes to `Content.Load`, which is why the convention is documented in [data-model.md](./data-model.md). `Asset` itself stays **opaque in the scene model and the world file**: resolution is a convention layered on top, never baked into the format.

## Rules

1. **Preview never affects what is saved.** Rendering is downstream of the scene model; no preview code path writes to it. A world saved with every asset missing must produce a byte-identical file to one saved with them all present.
2. **Every failure degrades to a placeholder** plus a one-line reason in the overlay. No crash, no modal, and each failure reported once per asset rather than every frame.
3. **Loading never blocks the frame.** A large texture or mesh loads off the update path; the object shows a placeholder until it is ready.
4. **The editor compiles nothing and loads no game assembly.** Unchanged and non-negotiable under AOT.
5. **Assets are cached by resolved path**, shared between objects referencing the same asset, disposed when the world/project closes, and capped at **256 MB**. Unused ready entries are evicted LRU; in-use assets are never evicted.
6. **Resolution cannot escape the asset root.** Paths come from a file the editor did not write, so `..` traversal is refused.
