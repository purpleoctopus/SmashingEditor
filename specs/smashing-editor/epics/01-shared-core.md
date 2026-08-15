# Epic E1 — Core library & standalone solution

**Priority:** MVP  
**Status:** Complete — see [../tasks/01-shared-core.md](../tasks/01-shared-core.md) for verification evidence.  
**Outcome:** `SmashingEditor.Core` and `SmashingEditor.sln` exist as a self-contained, game-agnostic foundation.  
**Tasks:** [../tasks/01-shared-core.md](../tasks/01-shared-core.md)

## User stories

### E1-US1 — Create SmashingEditor.Core

**As a** developer  
**I want** a `SmashingEditor.Core` class library  
**So that** scene data is shared between the editor and any future game consumer.

**Acceptance criteria**

- [ ] Project targets `net10.0`, BCL only (no MonoGame).
- [ ] `IsAotCompatible=true` and `TreatWarningsAsErrors=true` set (via `Directory.Build.props`).
- [ ] Namespace root: `SmashingEditor.Core`.
- [ ] No references to `SuperSmasher` or other game projects.
- [ ] Build produces zero trim/AOT analyzer warnings.

---

### E1-US2 — Define scene data types

**As a** developer  
**I want** strongly typed models for scenes and objects  
**So that** JSON maps to compile-time-safe C# types.

**Acceptance criteria**

- [ ] Types include `SceneData`, `SceneObject`, transform/value types per [data-model.md](../data-model.md).
- [ ] `SceneObject.Kind`: `mesh` | `sprite` (string-backed enum).
- [ ] Optional fields: `tags`, `settings.camera`, `render.billboard`.
- [ ] Concrete types only — no `object`, `dynamic`, or open generics (AOT requirement).

---

### E1-US3 — Serialize and deserialize scenes AOT-safely

**As a** level designer  
**I want** scenes saved as readable JSON  
**So that** I can version layouts in git and use them in any compatible game.

**Acceptance criteria**

- [ ] `SceneSerializer.ToJson` / `FromJson` in Core.
- [ ] Serialization uses a source-generated `SceneJsonContext : JsonSerializerContext`; no reflection-based `JsonSerializer` overloads anywhere in Core.
- [ ] Enum values use the generic `JsonStringEnumConverter<SceneObjectKind>`.
- [ ] Output is camelCase, indented, invariant-culture floats.
- [ ] Round-trip preserves all fields.
- [ ] Unsupported `version` → clear error.
- [ ] Duplicate object `id` rejected on load.

---

### E1-US4 — Validate scene invariants

**As a** developer  
**I want** validation helpers  
**So that** invalid scenes fail in the editor before they reach a game.

**Acceptance criteria**

- [ ] `SceneValidator` returns human-readable errors.
- [ ] Checks: unique ids, non-zero scale, supported kinds.
- [ ] Runnable without MonoGame (unit-test friendly).

---

### E1-US5 — Bootstrap SmashingEditor solution

**As a** developer  
**I want** a dedicated solution under `SmashingEditor/`  
**So that** the tool builds independently of any game repo layout.

**Acceptance criteria**

- [ ] `SmashingEditor/SmashingEditor.sln` contains Core + App (App may be stub until E2).
- [ ] `SmashingEditor/Directory.Build.props` pins `net10.0`, nullable, AOT analyzers, warnings-as-errors for all projects.
- [ ] `SmashingEditor/README.md` with build, run, and AOT publish instructions.
- [ ] `SmashingEditor/samples/empty.scene.json` checked in.
- [ ] Layout matches [architecture.md](../architecture.md).

---

### E1-US6 — Prove Core works under Native AOT

**As a** developer  
**I want** an early AOT publish check on Core  
**So that** serialization problems surface before the editor UI is built.

**Acceptance criteria**

- [ ] A minimal console or test harness referencing Core publishes with `PublishAot=true`.
- [ ] Published binary round-trips `samples/empty.scene.json` correctly at runtime.
- [ ] Publish log contains no IL2xxx / IL3xxx warnings.
- [ ] Procedure documented in `SmashingEditor/README.md` (full gate in [Epic E10](./10-aot-publishing.md)).

## Definition of done (epic)

From `SmashingEditor/`: `dotnet build` succeeds on .NET 10 with zero AOT warnings; Core round-trips sample JSON in both JIT and AOT-published form; no game projects in the solution.
