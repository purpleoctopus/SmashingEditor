# Reference consumer — SuperSmasher.Client

SuperSmasher 2.5D is the **first consumer** of SmashingEditor. Its world data lives in a `SuperSmasher.World` project as compiled C#, which the editor opens and rewrites by path. That project references **`SmashingEditor.World.dll`** from `SuperSmasher.World/lib/`. The client references **`SmashingEditor.World.Runtime.dll`** from the same folder. Neither references `SmashingEditor.Core`, `SmashingEditor.WorldCode`, Roslyn, or the editor source tree. SmashingEditor never references the client.

**Not part of SmashingEditor MVP.** The editor is complete at Epic E4; this track validates the format in a real game.

The client shares the platform baseline: **`net10.0` + Native AOT**, per [aot-constraints.md](../aot-constraints.md). World format: [world-code-format.md](../world-code-format.md).

**Tasks:** [../tasks/consumers-supersmasher.md](../tasks/consumers-supersmasher.md)

## User stories

### CS-US0 — Migrate the client to .NET 10 + AOT

**As a** SuperSmasher developer  
**I want** `SuperSmasher.Client` on `net10.0` with `PublishAot`  
**So that** the game and editor share one platform baseline.

**Acceptance criteria**

- [ ] `SuperSmasher.Client.csproj` retargeted from `net9.0` to `net10.0`.
- [ ] `PublishAot=true`, `InvariantGlobalization=true`; DesktopGL retained (not WindowsDX).
- [ ] MonoGame packages verified to build and run under `net10.0` (already proven for 3.8.5.1 by the editor).
- [ ] `dotnet publish -r <rid> -c Release` produces a runnable native binary, with no IL warnings beyond the documented MonoGame `IL2104`.
- [ ] Content loading works in the published build; register readers per the MGCB/.NET 10 note in [aot-constraints.md](../aot-constraints.md).
- [ ] Existing sphere demo still renders in the published build.
- [ ] Root `AGENTS.md` updated: .NET 10, AOT publish command, DesktopGL-only note.

---

### CS-US1 — Add the `SuperSmasher.World` project

**As a** SuperSmasher developer  
**I want** world data in its own project as compiled C#  
**So that** layout is compile-checked and the game depends on no editor code.

**Acceptance criteria**

- [ ] `SuperSmasher.World/` class library on the same baseline, referenced by `SuperSmasher.Client`.
- [ ] World types come from `SmashingEditor.World` (`WorldObject`, components). `Vector3` is `System.Numerics.Vector3`.
- [ ] No reference to `SmashingEditor.Core`, `SmashingEditor.WorldCode`, or Roslyn — verified in the client's publish output.
- [ ] Contains at least one world file the editor can reopen.

---

### CS-US2 — Consume compiled world data

**As a** developer  
**I want** the client to read world objects directly from the World project  
**So that** startup involves no parsing, no file IO, and no failure path.

**Acceptance criteria**

- [ ] Client iterates the world's `Objects` array at startup — no deserialization.
- [ ] Selecting which world to load is a compile-time choice or an explicit `switch`, not reflection.
- [ ] Removing a world file or renaming a property breaks the **build**, not the run.
- [ ] When `Parent` is set, the client composes that object's local transform with its ancestors the same way the editor does (`localTRS * parentWorld`), at any depth. Unparented objects keep today's world-space transform.

---

### CS-US3 — Map assets to MonoGame Content

**As a** developer  
**I want** SuperSmasher-specific asset resolution  
**So that** `Asset` strings load MGCB content in the game only.

**Acceptance criteria**

- [ ] `SuperSmasherWorldRuntime` (or similar) in Client maps `Asset` → `Content.Load`.
- [ ] Mapping is an explicit `switch`/dictionary of known assets — no `Type.GetType` or `Activator.CreateInstance` (AOT).
- [ ] Any content type failing under AOT registered via `ContentTypeReaderManager.AddTypeCreator(...)` in the `Game1` constructor.
- [ ] Empty `Asset` uses placeholder mesh/sprite matching editor visuals.
- [ ] Mapping lives in `SmashingEditor.World.Runtime` (or a game override in the client), not in authored World data files.
- [ ] `Asset` strings follow the content-relative naming convention in [../data-model.md](../data-model.md), so no translation table is needed.
- [ ] Sprite sizing applies the **same rule** as the editor: world size `(textureWidth / pixelsPerUnit) * scale.X` by `(textureHeight / pixelsPerUnit) * scale.Y` ([data-model.md](../data-model.md#sprite-sizing)). Default `pixelsPerUnit` is 100. A mismatch misscales every sprite.

---

### CS-US6 — Agree on the asset conventions the editor previews

**As a** developer  
**I want** the client's assets laid out the way the editor expects  
**So that** preview and import work against this game without editor changes.

**Acceptance criteria**

- [ ] Models authored as glTF 2.0 / GLB, and MGCB confirmed able to build that format on MonoGame 3.8.5.1 — otherwise the game cannot load what the editor previews ([../asset-preview.md](../asset-preview.md)).
- [ ] A project profile committed beside the world file, naming the asset root and `Content/Content.mgcb`, and excluded from compilation.
- [ ] `Content.mgcb` stays in `SuperSmasher.Client`, not in `SuperSmasher.World` — the World project holds no assets.
- [ ] Entries the editor appends (E9) are reviewed in `git diff` like any other change.

---

### CS-US4 — Render mesh and sprite objects

**As a** player  
**I want** objects at authored transforms  
**So that** the level matches the editor layout.

**Acceptance criteria**

- [ ] All visible objects drawn with their authored transform.
- [ ] `Layer` sort order matches the [2.5D authoring contract](../data-model.md#sprite-draw-order).
- [ ] Ground plane aligns with `Settings.GroundY`.
- [ ] Camera objects (`Kind = Camera`) and Main Camera: adopt as the gameplay camera or ignore; do not treat them as meshes.
- [ ] Light objects (`Kind = Light`): apply them or ignore; do not treat them as meshes. Legacy `Settings.Lights` may still appear in older files.
- [ ] `render.effect` / `render.maps` / `render.params` are optional; missing files must not crash the client.

---

### CS-US5 — Document round-trip test

**As a** developer  
**I want** a manual test procedure  
**So that** editor ↔ game parity is regression-checked.

**Acceptance criteria**

- [ ] Steps: open the client's world file in SmashingEditor → move an object → save → rebuild and run the client → position matches.
- [ ] Confirm `git diff` on the world file shows only the changed object's lines.
- [ ] Test performed against a running editor (JIT or self-contained) and an **AOT-published** client, not just `dotnet run` of the game.

## Definition of done

SuperSmasher, published as a `net10.0` Native AOT binary, renders a world authored in SmashingEditor at correct transforms, with no reference from the game to any SmashingEditor assembly and no changes to SmashingEditor source.
