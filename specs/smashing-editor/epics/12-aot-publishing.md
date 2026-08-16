# Epic E12 — AOT publishing & verification

**Priority:** MVP (gate)  
**Depends on:** E1–E4  
**Outcome:** `SmashingEditor.Core` stays Native AOT warning-free (verified by AotProbe). The **editor app is a JIT / self-contained publish**, not Native AOT. Games that consume Core still AOT-publish.  
**Tasks:** [../tasks/12-aot-publishing.md](../tasks/12-aot-publishing.md)

Reference: [aot-constraints.md](../aot-constraints.md)

This epic **was E7, then E10, then E11**. Story/task IDs are now `E12-US*` / `E12-T*`. E7 is [Editor chrome](./07-editor-ui.md). Lighting & effects preview is [E11](./11-lighting-and-effects-preview.md).

## User stories

### E12-US1 — Publish the editor (self-contained JIT)

**As a** level designer  
**I want** a self-contained SmashingEditor executable  
**So that** I can run it without installing extra native deps by hand.

**Acceptance criteria**

- [ ] `dotnet publish SmashingEditor.App -r linux-x64 -c Release --self-contained` produces a runnable folder (runtime + SDL + cimgui).
- [ ] Same for `win-x64` on Windows.
- [ ] Native MonoGame/SDL/cimgui dependencies land beside the executable and load correctly.
- [ ] Startup, viewport navigation, place/select/move, inspector edits, menus, and save/load all work in the published binary.
- [ ] The editor is **not** published with `PublishAot`.

---

### E12-US2 — Fail the Core build on trim/AOT warnings

**As a** developer  
**I want** IL trim and AOT warnings treated as errors **in Core and AotProbe**  
**So that** reflection creeps in at review time, not in a published game.

**Acceptance criteria**

- [ ] `TreatWarningsAsErrors=true` across the solution.
- [ ] `SmashingEditor.AotProbe` publish log is free of IL2xxx / IL3xxx warnings.
- [ ] App is exempt from AOT analyzers (`IsAotCompatible=false`).
- [ ] Any unavoidable Core suppression is annotated and listed in `aot-constraints.md`.

---

### E12-US3 — AOT smoke test procedure

**As a** developer  
**I want** a documented AOT smoke test  
**So that** each epic can be verified beyond `dotnet run`.

**Acceptance criteria**

- [ ] Documented steps: publish AotProbe → `--selftest`; launch the editor (JIT or self-contained) → open `samples/world/` → move an object → save → reopen, confirming only the edited lines changed.
- [ ] Procedure recorded in `SmashingEditor/README.md`.
- [ ] Test run at least once per epic from E2 onward, not only at the end.

---

### E12-US4 — Vet dependencies for AOT compatibility

**As a** developer  
**I want** an explicit check before adding any package  
**So that** Core and games never depend on something that cannot be AOT-published, and App-only native packages are listed as such.

**Acceptance criteria**

- [ ] Dependency table in [aot-constraints.md](../aot-constraints.md) kept current.
- [ ] New **Core/game** packages verified by an AOT publish + runtime exercise.
- [ ] App-only packages (ImGui.NET, …) documented as editor-JIT, not run through AotProbe.
- [ ] Packages that cannot be made warning-free are rejected **from Core/games**, with the rationale noted.

---

### E12-US5 — CI publish matrix (optional for MVP)

**As a** developer  
**I want** CI to publish AotProbe AOT and the editor self-contained JIT on Linux and Windows  
**So that** platform-specific AOT breakage is caught automatically.

**Acceptance criteria**

- [ ] CI job publishes both RIDs on matching runners.
- [ ] AotProbe fails the job on any trim/AOT warning.
- [ ] Artifacts downloadable from the CI run.

## Definition of done (epic)

AotProbe publishes Native AOT warning-free. The editor publishes as self-contained JIT with SDL and cimgui. Games that consume Core can still AOT-publish.
