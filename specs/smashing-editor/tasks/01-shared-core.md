# Tasks — E1: Core library & standalone solution

Epic: [../epics/01-shared-core.md](../epics/01-shared-core.md)

## Status: complete

All 15 tasks implemented in `SmashingEditor/`. Verified on .NET 10.0.110 / linux-x64:

- `dotnet build SmashingEditor.sln` — succeeds, 0 warnings (warnings-as-errors in force).
- `--selftest` — 24 checks pass under JIT and in the Native AOT binary.
- `dotnet publish -r linux-x64 -c Release` — 0 warnings, no `IL2xxx`/`IL3xxx`; 2.9 MB binary, ~3 ms run.

Deviations from the task text, all deliberate:

| Task | Deviation |
|------|-----------|
| E1-T02 | Core has no *explicit* package references, but `IsAotCompatible=true` auto-references `Microsoft.NET.ILLink.Tasks`. |
| E1-T03 | `dotnet new sln` cannot write to the template cache in this environment, so `SmashingEditor.sln` was authored directly. |
| E1-T13 | Probe gained a `--selftest` mode beyond file round-tripping, because E1-T08 requires proving a *populated* scene preserves every field — an empty sample cannot show that. |
| — | Added `SmashingEditor/.gitignore` (not in any task) so `bin/`/`obj/` stay untracked; the repo has no root `.gitignore` and the client's `obj/` is currently committed. |

## Scaffolding

### E1-T01 — Create `SmashingEditor/` folder and `Directory.Build.props`

**Story:** E1-US1, E1-US5 · **Depends on:** — · **Size:** S

Create the tool root at repo level and add `Directory.Build.props` so no project can opt out of the platform baseline: `net10.0`, `Nullable`, `ImplicitUsings`, `IsAotCompatible`, `InvariantGlobalization`, `TreatWarningsAsErrors`. Exact snippet is in [../architecture.md](../architecture.md).

**Done when**
- [ ] `SmashingEditor/Directory.Build.props` exists with all baseline properties.
- [ ] No `TargetFramework` is declared in individual csproj files.

---

### E1-T02 — Create `SmashingEditor.Core` class library

**Story:** E1-US1 · **Depends on:** E1-T01 · **Size:** S

`dotnet new classlib -o SmashingEditor.Core`. Delete the template `Class1.cs`. Root namespace `SmashingEditor.Core`. No package references — BCL only, and specifically no MonoGame.

**Done when**
- [ ] Project builds and inherits properties from `Directory.Build.props`.
- [ ] `dotnet list package` shows no dependencies.

---

### E1-T03 — Create `SmashingEditor.sln` and wire projects

**Story:** E1-US5 · **Depends on:** E1-T02 · **Size:** S

Create the solution at `SmashingEditor/SmashingEditor.sln` and add Core. `SmashingEditor.App` is added in E2; leave it out for now rather than adding an empty stub.

**Done when**
- [ ] `dotnet build SmashingEditor.sln` succeeds from `SmashingEditor/`.
- [ ] Solution contains no game projects.

## Scene model

### E1-T04 — Define value types

**Story:** E1-US2 · **Depends on:** E1-T02 · **Size:** S

Add `Scenes/Vector3Data.cs` (or a shared `Values.cs`) with a serializable 3-component struct/record for position, rotation, and scale. Keep it independent of `Microsoft.Xna.Framework.Vector3` so Core stays MonoGame-free; consumers convert at the boundary.

**Done when**
- [ ] Type has `X`, `Y`, `Z` as `float`.
- [ ] No MonoGame or `System.Numerics` interop leaks into the public JSON contract.

---

### E1-T05 — Define `SceneObject`, kind enum, transform and render blocks

**Story:** E1-US2 · **Depends on:** E1-T04 · **Size:** M

Add `Scenes/SceneObject.cs` with `Id`, `Kind`, `Asset`, `Transform`, `Render`, `Tags`. Define `SceneObjectKind { Mesh, Sprite }` and annotate it with `[JsonConverter(typeof(JsonStringEnumConverter<SceneObjectKind>))]` — the generic converter, per [../aot-constraints.md](../aot-constraints.md). `TransformData` holds position/rotation/scale; `RenderData` holds `Layer`, `Visible`, `Billboard`.

**Done when**
- [ ] Field set matches [../data-model.md](../data-model.md).
- [ ] Scale defaults to `(1,1,1)` and `Visible` defaults to `true`.
- [ ] No `object`, `dynamic`, or open generic members.

---

### E1-T06 — Define `SceneData`, metadata, and settings

**Story:** E1-US2 · **Depends on:** E1-T05 · **Size:** M

Add `Scenes/SceneData.cs` with `Version`, `Name`, `Metadata` (author, createdUtc, modifiedUtc), `Settings` (`GroundY`, optional `Camera`), and `Objects`. Add a `const int CurrentVersion = 1` so the version guard has one source of truth.

**Done when**
- [ ] Top-level shape matches [../data-model.md](../data-model.md).
- [ ] `Objects` is a concrete `List<SceneObject>`, never an interface type.
- [ ] `SceneData.CreateEmpty(name)` factory exists for the "new scene" path.

## Serialization

### E1-T07 — Add source-generated `SceneJsonContext`

**Story:** E1-US3 · **Depends on:** E1-T06 · **Size:** M

Add `Scenes/SceneJsonContext.cs`: a `partial class` deriving `JsonSerializerContext`, annotated `[JsonSerializable(typeof(SceneData))]` and `[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true)]`. This is the only serialization entry point permitted in Core.

**Done when**
- [ ] Generated `SceneJsonContext.Default.SceneData` is available at compile time.
- [ ] Build emits no source-generator or AOT analyzer warnings.

---

### E1-T08 — Implement `SceneSerializer`

**Story:** E1-US3 · **Depends on:** E1-T07 · **Size:** M

Add `Scenes/SceneSerializer.cs` exposing `ToJson(SceneData)` and `FromJson(string)`, both delegating to `SceneJsonContext.Default.SceneData`. Do not expose `JsonSerializerOptions` on the public API — that invites reflection-based usage from consumers.

**Done when**
- [ ] Round-trip of a populated scene preserves every field.
- [ ] Output is camelCase, indented, invariant-culture floats.
- [ ] No reflection-based `JsonSerializer` overload appears anywhere in Core.

---

### E1-T09 — Version guard and descriptive load errors

**Story:** E1-US3 · **Depends on:** E1-T08 · **Size:** S

On deserialize, reject documents whose `version` is unsupported with a message naming both the file version and the supported version. Malformed JSON should surface as a Core-level exception type (e.g. `SceneFormatException`) rather than a raw `JsonException`.

**Done when**
- [ ] Unsupported version throws with both versions in the message.
- [ ] Malformed JSON produces a Core exception type, not a leaked `JsonException`.

## Validation

### E1-T10 — Implement `SceneValidator`

**Story:** E1-US4 · **Depends on:** E1-T06 · **Size:** M

Add `Scenes/SceneValidator.cs` returning a list of human-readable errors (not throwing) so the editor can show all problems at once. Checks: unique `Id`, non-empty `Id`, non-zero scale components, known `Kind`, supported `Version`.

**Done when**
- [ ] Returns `IReadOnlyList<string>` (or a small `ValidationError` record), empty when valid.
- [ ] Each message names the offending object id.
- [ ] Runs with no MonoGame dependency.

---

### E1-T11 — Reject duplicate ids on load

**Story:** E1-US3, E1-US4 · **Depends on:** E1-T09, E1-T10 · **Size:** S

Wire the validator into the deserialize path so a file with duplicate object ids fails to load rather than silently producing an ambiguous scene.

**Done when**
- [ ] A hand-written duplicate-id file fails `FromJson` with a clear message.
- [ ] Valid files are unaffected.

## Samples and AOT proof

### E1-T12 — Add `samples/empty.scene.json`

**Story:** E1-US5 · **Depends on:** E1-T08 · **Size:** S

Generate the file by serializing `SceneData.CreateEmpty("empty")` rather than hand-writing it, so the sample cannot drift from the serializer's output.

**Done when**
- [ ] `SmashingEditor/samples/empty.scene.json` committed.
- [ ] File loads and validates cleanly.

---

### E1-T13 — Add AOT probe harness

**Story:** E1-US6 · **Depends on:** E1-T12 · **Size:** M

Add a small console project (e.g. `SmashingEditor.AotProbe`) referencing Core with `PublishAot=true`. It loads `samples/empty.scene.json`, re-serializes it, and compares the result, exiting non-zero on mismatch. This is the cheapest possible early warning for trimmed serialization metadata.

**Done when**
- [ ] Probe runs correctly under `dotnet run`.
- [ ] Probe is part of `SmashingEditor.sln`.

---

### E1-T14 — Verify warning-free AOT publish of Core

**Story:** E1-US6 · **Depends on:** E1-T13 · **Size:** M

Publish the probe with `dotnet publish SmashingEditor.AotProbe -r linux-x64 -c Release` and run the native binary. Investigate any IL2xxx/IL3xxx warning immediately — at this stage the cause is almost always a reflection-based JSON call that slipped in.

**Done when**
- [ ] Native binary round-trips the sample and exits zero.
- [ ] Publish log contains no IL2xxx / IL3xxx warnings.

---

### E1-T15 — Write `SmashingEditor/README.md`

**Story:** E1-US5, E1-US6 · **Depends on:** E1-T14 · **Size:** S

Document build, run, and AOT publish commands, the samples folder, and a pointer to `specs/smashing-editor/`. Note explicitly that AOT cannot cross-compile.

**Done when**
- [ ] Build, run, and publish commands are copy-pasteable and verified.
- [ ] Links to the spec folder and `aot-constraints.md`.
