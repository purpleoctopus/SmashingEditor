# Tasks — E8: Real asset preview

Epic: [../epics/08-asset-preview.md](../epics/08-asset-preview.md) · Design: [../asset-preview.md](../asset-preview.md)

16 tasks. Two decisions come first (E8-T01 sizing, E8-T05 model format) because both change what the rest of the work looks like. Every task must leave the editor fully usable with no profile and no assets present — placeholders stay the fallback forever.

## Decisions and foundations

### E8-T01 — Decide the sprite sizing rule

**Story:** E8-US2 · **Depends on:** E3-T06 · **Size:** ?

Choose whether a sprite's on-screen size comes from its transform `Scale` or from image pixels at `pixelsPerUnit`. Write the rule into [../data-model.md](../data-model.md) as a consumer obligation, not just editor behaviour — if the game applies a different rule, every authored layout is wrong at runtime.

**Done when**
- [ ] Rule stated with a worked example of non-square art.
- [ ] Consumer obligation recorded in [../consumers/supersmasher.md](../consumers/supersmasher.md).
- [ ] [../epics/05-25d-conventions.md](../epics/05-25d-conventions.md) references the decision instead of restating it.

---

### E8-T02 — Create `SmashingEditor.Assets`

**Story:** E8-US1 · **Depends on:** E2-T01 · **Size:** S

New `net10.0` library referencing MonoGame, holding profile loading, asset resolution, loaders, and the cache. Third-party loader packages live here and nowhere else, mirroring how Roslyn is confined to `WorldCode`. Core gains no dependency.

**Done when**
- [ ] `SmashingEditor.App` references it; `SmashingEditor.Core` does not.
- [ ] Solution builds with warnings-as-errors and `IsAotCompatible`.
- [ ] Dependency graph in [../architecture.md](../architecture.md) matches reality.

---

### E8-T03 — Profile model and loader

**Story:** E8-US1 · **Depends on:** E8-T02, E4-T12 · **Size:** M

Load the profile from beside the opened world file into a concrete type registered in the source-generated JSON context. Resolve all paths relative to the profile file.

**Done when**
- [ ] Absent profile means placeholders, with one message explaining how to add one.
- [ ] Malformed profile reports the problem and falls back rather than throwing.
- [ ] Relative paths resolve identically regardless of the editor's working directory.

---

### E8-T04 — Asset name resolution

**Story:** E8-US1 · **Depends on:** E8-T03 · **Size:** M

Resolve an opaque `Asset` string to a file as `<assetRoot>/<asset>.<ext>`, probing configured extensions in order. Reject paths that escape the asset root — the string comes from a file the editor did not write.

**Done when**
- [ ] Hit and miss both produce a definite result; no exception escapes.
- [ ] `..` traversal outside the asset root is refused and logged.
- [ ] Results cached per asset string, including negative results.

---

### E8-T05 — Spike the glTF loader under AOT

**Story:** E8-US3 · **Depends on:** E8-T02 · **Size:** ?

The format is settled — glTF 2.0 / GLB. This decides the loader. Publish a throwaway AOT console app that loads a `.glb` and reports vertex counts, exactly as [../spikes/roslyn-aot.md](../spikes/roslyn-aot.md) did for Roslyn: check IL warnings, binary size delta, and whether it actually runs natively rather than only under `dotnet run`. If a library fails, fall back to a minimal reader over the JSON and binary chunks using a source-generated context.

Verify the other half early, because it can invalidate the format choice: **MGCB must be able to build glTF** on MonoGame 3.8.5.1, or the consumer cannot load at runtime what the editor reads.

**Done when**
- [ ] Spike doc under [../spikes/](../spikes/) records the verdict with measurements, including a rejected-library note if applicable.
- [ ] MGCB confirmed to build a `.gltf`/`.glb` asset, or a conversion step agreed and documented.
- [ ] Third-party table in [../aot-constraints.md](../aot-constraints.md) updated with the outcome.
- [ ] E8-T08 scoped to either the library or the hand-written reader, not left ambiguous.

## Sprites

### E8-T06 — Load textures from source images

**Story:** E8-US2 · **Depends on:** E8-T04 · **Size:** M

Decode PNG/JPEG with `Texture2D.FromStream` and premultiply alpha to match `TextureProcessor`'s default, so transparent edges match the game. Verify in an AOT-published binary — the decode path is inferred safe from `SaveAsPng`, not yet measured.

**Done when**
- [ ] Real sprite art renders under both `dotnet run` and an AOT publish.
- [ ] A texture with soft alpha shows no bright halo against the grid.
- [ ] A corrupt or unreadable image degrades to a placeholder with a reason.

---

### E8-T07 — Draw textured sprite quads

**Story:** E8-US2 · **Depends on:** E8-T01, E8-T06 · **Size:** M

Draw the resolved texture on the existing sprite quad, honouring the E8-T01 sizing rule and reusing the billboard maths from E3-T06 rather than duplicating it.

**Done when**
- [ ] Textured and placeholder sprites coexist in one scene.
- [ ] Transparency sorts sensibly against the grid and other sprites.
- [ ] Selection highlight still matches the object's visible bounds.

## Models

### E8-T08 — Model loader

**Story:** E8-US3 · **Depends on:** E8-T05 · **Size:** L

Load glTF/GLB geometry into a plain mesh struct: positions, indices, normals, UVs, and a diffuse texture reference. Cap vertex and index counts so one pathological file cannot hang the editor, and reject accessor types or primitive modes the loader does not implement rather than guessing at them.

**Done when**
- [ ] A `.glb` and a `.gltf` with external buffers both render as shaded geometry.
- [ ] Malformed or oversized files fall back to the placeholder cube with a reason.
- [ ] No materials, animation, skinning, or morph targets are read — stated in the loader's own docs.

---

### E8-T09 — Model rendering

**Story:** E8-US3 · **Depends on:** E8-T08 · **Size:** M

Draw meshes with `BasicEffect`, a fixed light rig, and the object's world matrix. Share vertex and index buffers between objects referencing the same asset.

**Done when**
- [ ] Ten objects sharing one asset allocate one set of buffers.
- [ ] Picking bounds come from real geometry, not the placeholder cube.
- [ ] A model with no texture still renders shaded rather than black.

---

### E8-T10 — Surface the axis-convention mismatch

**Story:** E8-US3 · **Depends on:** E8-T09 · **Size:** S

Exporters disagree on up-axis, so a correct loader can still show a model lying on its side. Rather than guessing, make it visible and fixable: report the source format's stated axis where available and let the author correct rotation on the object.

**Done when**
- [ ] A Z-up model can be corrected without editing the file by hand.
- [ ] Behaviour documented in [../asset-preview.md](../asset-preview.md) so it is not mistaken for a bug.

## Robustness

### E8-T11 — Load off the update path

**Story:** E8-US4 · **Depends on:** E8-T06, E8-T08 · **Size:** M

Decode and upload asynchronously, keeping GPU resource creation on the thread MonoGame requires. Objects show placeholders until their asset is ready.

**Done when**
- [ ] Opening a world with many large assets does not stall the frame visibly.
- [ ] No graphics-device call happens on a background thread.
- [ ] Assets appearing mid-session do not flicker previously loaded objects.

---

### E8-T12 — Cache lifecycle

**Story:** E8-US4 · **Depends on:** E8-T11 · **Size:** M

Cache by resolved path, share across objects, dispose on world close, and cap total size with a documented eviction rule.

**Done when**
- [ ] Repeatedly opening and closing worlds does not grow memory without bound.
- [ ] Cap and eviction rule documented in `SmashingEditor/README.md`.
- [ ] Every failure reported once per asset, not per frame.

---

### E8-T13 — Prove preview cannot affect saves

**Story:** E8-US5 · **Depends on:** E8-T07, E8-T09 · **Size:** S

Save a world twice — once with assets resolvable, once with the asset root renamed away — and compare byte for byte.

**Done when**
- [ ] Both saves produce identical files.
- [ ] No preview type is reachable from the save path.
- [ ] Check runs as part of the E10 smoke test, not only by hand.

---

### E8-T14 — Built-content preview (pending E8-US6 decision)

**Story:** E8-US6 · **Depends on:** E8-T13 · **Size:** L

Only if the decision in E8-US6 is yes: point a `ContentManager` at `builtContentRoot` and load `Texture2D` and `Model`, registering readers at compile time per the generic-reader-name problem in [../aot-constraints.md](../aot-constraints.md). Expect `Model` to need several readers registered one failure at a time.

**Done when**
- [ ] Toggle switches between source and built preview, with source as default.
- [ ] Both types load in an AOT-published editor.
- [ ] Version or profile mismatch produces a message naming the cause.
- [ ] If the decision is no, this task is marked cancelled with the rationale linked.

## Assigning assets

Moved here from E6. Without these two, preview only shows art that a world already names, and naming would mean hand-editing the `.cs` file — so they belong with the epic that makes names meaningful.

### E8-T15 — Set the `asset` field on the selection

**Story:** E8-US7 · **Depends on:** E3-T12, E8-T04 · **Size:** S

Was E6-T01. An `asset <name>` command (and bare `asset` to clear) writes the string verbatim to the selected object and marks the scene dirty. Re-resolve and load immediately so the author sees the result rather than guessing, and report an unresolvable name with the path that was tried.

**Done when**
- [ ] Value set, cleared, persisted through save/reopen, and shown in the overlay.
- [ ] A resolvable name previews without reopening the world.
- [ ] An unresolvable name names the path it looked for.

---

### E8-T16 — Show which objects have an asset

**Story:** E8-US7 · **Depends on:** E8-T15 · **Size:** S

Was E6-T02. Badge or tint objects still rendering a placeholder, so an unassigned object is not mistaken for a broken one.

**Done when**
- [ ] Unassigned, assigned-but-missing, and loaded objects are visually distinct.
- [ ] Distinction readable at typical working zoom.
