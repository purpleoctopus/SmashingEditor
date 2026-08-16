# Tasks — Consumer: SuperSmasher.Client

Spec: [../consumers/supersmasher.md](../consumers/supersmasher.md)

Work in this file touches `SuperSmasher.Client/`, **not** `SmashingEditor/`. Nothing here may add game types to `SmashingEditor.Core`, and the client must not reference any SmashingEditor assembly — world data reaches the game as compiled C# it owns. Game-side specs beyond world consumption belong in `specs/supersmasher/`.

## Platform migration

### CS-T01 — Retarget the client to `net10.0`

**Story:** CS-US0 · **Depends on:** — · **Size:** S

Change `TargetFramework` in `SuperSmasher.Client/SuperSmasher.Client/SuperSmasher.Client.csproj` from `net9.0` to `net10.0` and rebuild. The .NET 10 SDK is already installed locally.

**Done when**
- [ ] `dotnet build SuperSmasher.Client.sln` succeeds on `net10.0`.
- [ ] Game still runs with the existing sphere demo.

---

### CS-T02 — Add AOT properties

**Story:** CS-US0 · **Depends on:** CS-T01 · **Size:** S

Add `PublishAot`, `InvariantGlobalization`, and `StripSymbols`, keeping the DesktopGL backend. Note that `TieredCompilation=false` in the current csproj becomes irrelevant under AOT and can be removed.

**Done when**
- [ ] Properties set and the project still builds under JIT.
- [ ] DesktopGL retained; WindowsDX not introduced.

---

### CS-T03 — Publish the client with AOT

**Story:** CS-US0 · **Depends on:** CS-T02 · **Size:** M

Publish for `linux-x64` and run it. Expect content-loading problems first: register any failing type via `ContentTypeReaderManager.AddTypeCreator(...)` in the `Game1` constructor.

**Done when**
- [ ] Published native binary renders the sphere demo.
- [ ] Publish log free of IL2xxx / IL3xxx warnings.

---

### CS-T04 — Update root `AGENTS.md`

**Story:** CS-US0 · **Depends on:** CS-T03 · **Size:** S

The repo instructions still say .NET 9. Update the framework, add the AOT publish command to the command table, and note the DesktopGL-only constraint plus the reflection rules that now apply to game code.

**Done when**
- [ ] Framework, commands, and AOT constraints accurate.
- [ ] Links to `specs/smashing-editor/aot-constraints.md`.

## Wiring the world project

> **CS-T05–CS-T08 were rewritten** when E4 moved from `.scene.json` to C# world files. They previously covered referencing `SmashingEditor.Core`, resolving a scene path, a `SceneLoader`, and invalid-file handling — all obsolete now that world data is compiled in and cannot be missing or malformed at runtime. IDs are kept per the no-renumbering rule.

### CS-T05 — Create the `SuperSmasher.World` project

**Story:** CS-US1 · **Depends on:** CS-T03 · **Size:** S

Class library at `SuperSmasher.Client/SuperSmasher.World/` on the same baseline, referenced by `SuperSmasher.Client`. It holds world data and its types, nothing else — no rendering, no content loading, and no `Content.mgcb`. Assets stay in the client's existing pipeline; see [../asset-preview.md](../asset-preview.md).

**Done when**
- [ ] Client compiles against the World project.
- [ ] World project builds without invoking MGCB and carries no asset files.
- [ ] No reference to `SmashingEditor.Core`, `SmashingEditor.WorldCode`, or Roslyn anywhere in the client's dependency graph.
- [ ] AOT publish stays warning-free apart from the documented MonoGame `IL2104`.

---

### CS-T06 — Own the world types

**Story:** CS-US1 · **Depends on:** CS-T05 · **Size:** S

Add the types file from [../world-code-format.md](../world-code-format.md): `WorldObject`, `WorldObjectKind`, `WorldSettings`, using MonoGame's `Vector3`. The editor scaffolds this once and never touches it again, so the game is free to extend it.

**Done when**
- [ ] Property names match what the editor reads and writes.
- [ ] Types compile with `Vector3` resolving to `Microsoft.Xna.Framework.Vector3`.

---

### CS-T07 — Add the first world file

**Story:** CS-US1 · **Depends on:** CS-T06, E4-T11 · **Size:** S

Create the world file through the editor rather than by hand, so the committed file is exactly what the writer produces.

**Done when**
- [ ] World file compiles as part of the World project.
- [ ] Editor reopens its own output and reports no refusal.

---

### CS-T08 — Consume the world at startup

**Story:** CS-US2 · **Depends on:** CS-T07 · **Size:** M

Iterate the world's `Objects` array directly in a `Runtime/WorldSpawner.cs` that returns spawn descriptors. There is no parsing, no file IO, and therefore no failure path — which is the main benefit of this format. Keep `Game1` free of spawn detail so the game loop stays readable.

**Done when**
- [ ] Spawner returns a typed list of objects to spawn.
- [ ] Startup performs no file reads for world data.
- [ ] Renaming a world property breaks the build rather than the run.

## Asset mapping and rendering

### CS-T09 — Explicit asset registry

**Story:** CS-US3 · **Depends on:** CS-T07 · **Size:** M

Map `Asset` strings to content with an explicit `switch` or dictionary of known keys. Do not use `Type.GetType` or `Activator.CreateInstance` — both break under AOT. Unknown keys fall back to a placeholder and log once.

**Done when**
- [ ] Mapping is fully static and AOT-safe.
- [ ] Unknown asset keys warn without throwing.
- [ ] Mapping code lives in the client, not in Core.

---

### CS-T10 — Register content type creators

**Story:** CS-US3 · **Depends on:** CS-T09 · **Size:** M

For every content type the game loads, verify it survives trimming in a published build and register the ones that do not via `ContentTypeReaderManager.AddTypeCreator(...)` in the `Game1` constructor, before any load.

**Done when**
- [ ] All content used by the scene loads in an AOT build.
- [ ] Each registration has a comment explaining why it is required.

---

### CS-T11 — Render mesh objects

**Story:** CS-US4 · **Depends on:** CS-T09 · **Size:** M

Draw each `WorldObjectKind.Mesh` object at its authored transform, using a placeholder cube matching the editor's visual language when `Asset` is empty.

**Done when**
- [ ] Positions, rotations, and scales match the editor.
- [ ] Placeholder used for empty `Asset`.

---

### CS-T12 — Render sprite objects with layer sorting

**Story:** CS-US4 · **Depends on:** CS-T11, E5-T05 · **Size:** M

Draw `WorldObjectKind.Sprite` objects, honouring `Billboard`, `Filter`, and the layer sort rule documented in [../data-model.md](../data-model.md). Matching the editor's documented rule exactly is what keeps authoring trustworthy.

**Done when**
- [ ] Sprites drawn at saved transforms.
- [ ] Sort order matches the documented rule.
- [ ] Billboard flag respected.
- [ ] Texture filter respected (point by default, linear when authored).

---

### CS-T13 — Align the ground plane

**Story:** CS-US4 · **Depends on:** CS-T11 · **Size:** S

Use `Settings.GroundY` from the world rather than assuming zero, so objects authored on a raised ground plane land correctly.

**Done when**
- [ ] Ground-relative objects render at the authored height.

---

### CS-T14 — Move the sphere demo behind a debug flag

**Story:** CS-US4 · **Depends on:** CS-T11 · **Size:** S

The hard-coded rotating sphere in `Game1.cs` predates authored worlds. Put it behind a debug toggle or remove it so world content is the only thing rendered by default.

**Done when**
- [ ] Default run renders only world-driven objects.
- [ ] Demo still reachable via an explicit flag, or deleted deliberately.

## Asset conventions for preview and import

### CS-T16 — Commit a project profile

**Story:** CS-US6 · **Depends on:** CS-T07, E8-T03 · **Size:** S

Add the profile beside the client's world file naming the asset root and `Content/Content.mgcb`, included as `None` so it never compiles into the game. This is what lets the editor preview this game's art without referencing it.

**Done when**
- [ ] Editor previews the client's assets from a fresh clone, with no per-machine setup.
- [ ] Profile excluded from compilation and committed to the repo.
- [ ] `SuperSmasher.World` still contains no assets and no `Content.mgcb`.

---

### CS-T17 — Adopt glTF as the authored model format

**Story:** CS-US6 · **Depends on:** E8-T05 · **Size:** M

Standardise the client's models on glTF 2.0 / GLB and register them in `Content.mgcb` with the importer and processor from the documented table. Confirm MGCB builds the format before converting any real assets — if it cannot, agree a conversion step rather than changing the editor's format.

**Done when**
- [ ] At least one real model loads in the game and previews in the editor.
- [ ] Any pipeline scale or axis correction is documented so editor and game agree.
- [ ] Consequence for preview recorded in [../asset-preview.md](../asset-preview.md).

## Verification

### CS-T15 — Document the round-trip test

**Story:** CS-US5 · **Depends on:** CS-T12, E12-T05 · **Size:** M

Write the editor-to-game procedure: open the client's world file in SmashingEditor, move an object, save, rebuild and run the client, confirm the position matches. Perform it against an **AOT-published client** and a **self-contained JIT editor**, and treat any coordinate mismatch as a bug in whichever side deviates from the documented conventions.

**Done when**
- [ ] Procedure documented in the consumer spec, including a `git diff` check that only the edited object's lines changed.
- [ ] Test passes with the client AOT-published and the editor self-contained JIT.
- [ ] Any mismatch filed and resolved before closing the track.
