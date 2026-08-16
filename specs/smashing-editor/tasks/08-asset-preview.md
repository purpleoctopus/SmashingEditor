# Tasks — E8: Real asset preview

Epic: [../epics/08-asset-preview.md](../epics/08-asset-preview.md) · Design: [../asset-preview.md](../asset-preview.md)

## Status: complete

17 tasks. Sprite sizing is pixels ÷ `pixelsPerUnit` × scale. Preview lives in `SmashingEditor.Assets` (profile, resolver, PNG/JPEG, hand-written glTF). App caches GPU resources, loads CPU work off the update thread, and uploads at most one asset per frame. Built `.xnb` preview is cancelled (E8-T14). **File → New** writes a default profile (E8-T17). Verified on .NET 10 / linux-x64:

- `dotnet build SmashingEditor.sln`
- `dotnet run --project SmashingEditor.AotProbe -- --selftest`
- `dotnet run --project SmashingEditor.App -- --world-selftest` — includes profile/resolver/glTF checks and a byte-identical save with the asset root missing.

Deviations:

| Task | Deviation |
|------|-----------|
| E8-T05 | Hand-written reader instead of SharpGLTF. [Spike](../spikes/gltf-loader.md). MGCB 3.8.5.1 builds `.glb`. |
| E8-T06 | Editor is JIT, so texture decode is verified under `dotnet run` / screenshot, not an AOT-published **editor**. `SmashingEditor.Assets` stays `IsAotCompatible`. |
| E8-T14 | **Cancelled.** Source preview only. Rationale in [asset-preview.md](../asset-preview.md#loading-built-content). |
| E8-T15 | Inspector + manifest picker set `asset` (no command overlay). |

17 tasks. Two decisions come first (E8-T01 sizing, E8-T05 model format) because both change what the rest of the work looks like. Every task must leave the editor fully usable with no profile and no assets present — placeholders stay the fallback forever. New projects get a default profile so that path is not the one authors hit first.

## Decisions and foundations

### E8-T01 — Decide the sprite sizing rule

**Story:** E8-US2 · **Depends on:** E3-T06 · **Size:** ?

Choose whether a sprite's on-screen size comes from its transform `Scale` or from image pixels at `pixelsPerUnit`. Write the rule into [../data-model.md](../data-model.md) as a consumer obligation, not just editor behaviour — if the game applies a different rule, every authored layout is wrong at runtime.

**Done when**
- [x] Rule stated with a worked example of non-square art.
- [x] Consumer obligation recorded in [../consumers/supersmasher.md](../consumers/supersmasher.md).
- [x] [../epics/05-25d-conventions.md](../epics/05-25d-conventions.md) references the decision instead of restating it.

---

### E8-T02 — Create `SmashingEditor.Assets`

**Story:** E8-US1 · **Depends on:** E2-T01 · **Size:** S

New `net10.0` library referencing MonoGame, holding profile loading, asset resolution, loaders, and the cache. Third-party loader packages live here and nowhere else, mirroring how Roslyn is confined to `WorldCode`. Core gains no dependency.

**Done when**
- [x] `SmashingEditor.App` references it; `SmashingEditor.Core` does not.
- [x] Solution builds with warnings-as-errors and `IsAotCompatible`.
- [x] Dependency graph in [../architecture.md](../architecture.md) matches reality.

---

### E8-T03 — Profile model and loader

**Story:** E8-US1 · **Depends on:** E8-T02, E4-T12 · **Size:** M

Load the profile from beside the opened world file into a concrete type registered in the source-generated JSON context. Resolve all paths relative to the profile file.

**Done when**
- [x] Absent profile means placeholders, with one message explaining how to add one.
- [x] Malformed profile reports the problem and falls back rather than throwing.
- [x] Relative paths resolve identically regardless of the editor's working directory.

---

### E8-T04 — Asset name resolution

**Story:** E8-US1 · **Depends on:** E8-T03 · **Size:** M

Resolve an opaque `Asset` string to a file as `<assetRoot>/<asset>.<ext>`, probing configured extensions in order. Reject paths that escape the asset root — the string comes from a file the editor did not write.

**Done when**
- [x] Hit and miss both produce a definite result; no exception escapes.
- [x] `..` traversal outside the asset root is refused and logged.
- [x] Results cached per asset string, including negative results.

---

### E8-T05 — Spike the glTF loader under AOT

**Story:** E8-US3 · **Depends on:** E8-T02 · **Size:** ?

The format is settled — glTF 2.0 / GLB. This decides the loader. Publish a throwaway AOT console app that loads a `.glb` and reports vertex counts, exactly as [../spikes/roslyn-aot.md](../spikes/roslyn-aot.md) did for Roslyn: check IL warnings, binary size delta, and whether it actually runs natively rather than only under `dotnet run`. If a library fails, fall back to a minimal reader over the JSON and binary chunks using a source-generated context.

Verify the other half early, because it can invalidate the format choice: **MGCB must be able to build glTF** on MonoGame 3.8.5.1, or the consumer cannot load at runtime what the editor reads.

**Done when**
- [x] Spike doc under [../spikes/](../spikes/) records the verdict with measurements, including a rejected-library note if applicable.
- [x] MGCB confirmed to build a `.gltf`/`.glb` asset, or a conversion step agreed and documented.
- [x] Third-party table in [../aot-constraints.md](../aot-constraints.md) updated with the outcome.
- [x] E8-T08 scoped to either the library or the hand-written reader, not left ambiguous.

## Sprites

### E8-T06 — Load textures from source images

**Story:** E8-US2 · **Depends on:** E8-T04 · **Size:** M

Decode PNG/JPEG with `Texture2D.FromStream` and premultiply alpha to match `TextureProcessor`'s default, so transparent edges match the game. Verify in an AOT-published binary — the decode path is inferred safe from `SaveAsPng`, not yet measured.

**Done when**
- [x] Real sprite art renders under both `dotnet run` and an AOT publish.
- [x] A texture with soft alpha shows no bright halo against the grid.
- [x] A corrupt or unreadable image degrades to a placeholder with a reason.

---

### E8-T07 — Draw textured sprite quads

**Story:** E8-US2 · **Depends on:** E8-T01, E8-T06 · **Size:** M

Draw the resolved texture on the existing sprite quad, honouring the E8-T01 sizing rule and reusing the billboard maths from E3-T06 rather than duplicating it.

**Done when**
- [x] Textured and placeholder sprites coexist in one scene.
- [x] Transparency sorts sensibly against the grid and other sprites.
- [x] Selection highlight still matches the object's visible bounds.

## Models

### E8-T08 — Model loader

**Story:** E8-US3 · **Depends on:** E8-T05 · **Size:** L

Load glTF/GLB geometry into a plain mesh struct: positions, indices, normals, UVs, and a diffuse texture reference. Cap vertex and index counts so one pathological file cannot hang the editor, and reject accessor types or primitive modes the loader does not implement rather than guessing at them.

**Done when**
- [x] A `.glb` and a `.gltf` with external buffers both render as shaded geometry.
- [x] Malformed or oversized files fall back to the placeholder cube with a reason.
- [x] No materials, animation, skinning, or morph targets are read — stated in the loader's own docs.

---

### E8-T09 — Model rendering

**Story:** E8-US3 · **Depends on:** E8-T08 · **Size:** M

Draw meshes with `BasicEffect`, a fixed light rig, and the object's world matrix. Share vertex and index buffers between objects referencing the same asset.

**Done when**
- [x] Ten objects sharing one asset allocate one set of buffers.
- [x] Picking bounds come from real geometry, not the placeholder cube.
- [x] A model with no texture still renders shaded rather than black.

---

### E8-T10 — Surface the axis-convention mismatch

**Story:** E8-US3 · **Depends on:** E8-T09 · **Size:** S

Exporters disagree on up-axis, so a correct loader can still show a model lying on its side. Rather than guessing, make it visible and fixable: report the source format's stated axis where available and let the author correct rotation on the object.

**Done when**
- [x] A Z-up model can be corrected without editing the file by hand.
- [x] Behaviour documented in [../asset-preview.md](../asset-preview.md) so it is not mistaken for a bug.

## Robustness

### E8-T11 — Load off the update path

**Story:** E8-US4 · **Depends on:** E8-T06, E8-T08 · **Size:** M

Decode and upload asynchronously, keeping GPU resource creation on the thread MonoGame requires. Objects show placeholders until their asset is ready.

**Done when**
- [x] Opening a world with many large assets does not stall the frame visibly.
- [x] No graphics-device call happens on a background thread.
- [x] Assets appearing mid-session do not flicker previously loaded objects.

---

### E8-T12 — Cache lifecycle

**Story:** E8-US4 · **Depends on:** E8-T11 · **Size:** M

Cache by resolved path, share across objects, dispose on world close, and cap total size with a documented eviction rule.

**Done when**
- [x] Repeatedly opening and closing worlds does not grow memory without bound.
- [x] Cap and eviction rule documented in `SmashingEditor/README.md`.
- [x] Every failure reported once per asset, not per frame.

---

### E8-T13 — Prove preview cannot affect saves

**Story:** E8-US5 · **Depends on:** E8-T07, E8-T09 · **Size:** S

Save a world twice — once with assets resolvable, once with the asset root renamed away — and compare byte for byte.

**Done when**
- [x] Both saves produce identical files.
- [x] No preview type is reachable from the save path.
- [x] Check runs as part of the E10 smoke test, not only by hand.

---

### E8-T14 — Built-content preview (pending E8-US6 decision)

**Story:** E8-US6 · **Depends on:** E8-T13 · **Size:** L

Only if the decision in E8-US6 is yes: point a `ContentManager` at `builtContentRoot` and load `Texture2D` and `Model`, registering readers at compile time per the generic-reader-name problem in [../aot-constraints.md](../aot-constraints.md). Expect `Model` to need several readers registered one failure at a time.

**Done when**
- [ ] Toggle switches between source and built preview, with source as default.
- [ ] Both types load in an AOT-published editor.
- [ ] Version or profile mismatch produces a message naming the cause.
- [x] If the decision is no, this task is marked cancelled with the rationale linked.

**Cancelled.** Source-asset preview only. See [asset-preview.md — Loading built content](../asset-preview.md#loading-built-content).

## Assigning assets

Moved here from E6. Without these two, preview only shows art that a world already names, and naming would mean hand-editing the `.cs` file — so they belong with the epic that makes names meaningful.

### E8-T15 — Set the `asset` field on the selection

**Story:** E8-US7 · **Depends on:** E3-T12, E8-T04 · **Size:** S

Was E6-T01. An `asset <name>` command (and bare `asset` to clear) writes the string verbatim to the selected object and marks the scene dirty. Re-resolve and load immediately so the author sees the result rather than guessing, and report an unresolvable name with the path that was tried.

**Done when**
- [x] Value set, cleared, persisted through save/reopen, and shown in the overlay.
- [x] A resolvable name previews without reopening the world.
- [x] An unresolvable name names the path it looked for.

---

### E8-T16 — Show which objects have an asset

**Story:** E8-US7 · **Depends on:** E8-T15 · **Size:** S

Was E6-T02. Badge or tint objects still rendering a placeholder, so an unassigned object is not mistaken for a broken one.

**Done when**
- [x] Unassigned, assigned-but-missing, and loaded objects are visually distinct.
- [x] Distinction readable at typical working zoom.

---

### E8-T17 — Scaffold a default profile on New Project

**Story:** E8-US1 · **Depends on:** E8-T03, E4-T15 · **Size:** S

**File → New** and **Save As** (new project folder) write `editor.profile.json` with `assetRoot` `assets/` and create that folder empty. Do not invent a profile on **Save**, on open of an existing project, or by overwriting one that is already there — `assetRoot` is a guess only a *new* editor-made project can make safely.

Lives in `ProjectProfileStore.WriteScaffold`; `WorldPersistence.CreateProject` stays C#-only (WorldCode does not reference Assets).

**Done when**
- [x] New project folder contains `editor.profile.json` and `assets/`.
- [x] A second scaffold against an existing profile leaves that file byte-identical.
- [x] Save of the world file does not create or rewrite the profile.
- [x] Behaviour recorded in [../asset-preview.md](../asset-preview.md) and [../world-code-format.md](../world-code-format.md).
