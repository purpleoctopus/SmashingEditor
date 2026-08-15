# Epic E7 — AOT publishing & verification

**Priority:** MVP (gate)  
**Depends on:** E1–E4  
**Outcome:** SmashingEditor ships as a Native AOT binary per platform, and AOT regressions fail the build instead of surfacing at runtime.  
**Tasks:** [../tasks/07-aot-publishing.md](../tasks/07-aot-publishing.md)

Reference: [aot-constraints.md](../aot-constraints.md)

## User stories

### E7-US1 — Publish a Native AOT editor binary

**As a** level designer  
**I want** a self-contained SmashingEditor executable  
**So that** I can run it without installing a .NET runtime.

**Acceptance criteria**

- [ ] `dotnet publish SmashingEditor.App -r linux-x64 -c Release` produces a runnable native binary.
- [ ] Same for `win-x64`, published on Windows (AOT cannot cross-compile).
- [ ] Native MonoGame/SDL dependencies land beside the executable and load correctly.
- [ ] Startup, viewport navigation, place/select/move, and save/load all work in the published binary.

---

### E7-US2 — Fail the build on trim/AOT warnings

**As a** developer  
**I want** IL trim and AOT warnings treated as errors  
**So that** reflection creeps in at review time, not at runtime.

**Acceptance criteria**

- [ ] `TreatWarningsAsErrors=true` across the solution.
- [ ] Publish log is free of IL2xxx / IL3xxx warnings.
- [ ] Any unavoidable suppression is annotated with a justification comment and listed in `aot-constraints.md`.

---

### E7-US3 — AOT smoke test procedure

**As a** developer  
**I want** a documented AOT smoke test  
**So that** each epic can be verified beyond `dotnet run`.

**Acceptance criteria**

- [ ] Documented steps: publish → launch → open `samples/world/` world file → move an object → save → reopen, confirming only the edited lines changed.
- [ ] Procedure recorded in `SmashingEditor/README.md`.
- [ ] Test run at least once per epic from E2 onward, not only at the end.

---

### E7-US4 — Vet dependencies for AOT compatibility

**As a** developer  
**I want** an explicit check before adding any package  
**So that** the editor never depends on something that cannot be AOT-published.

**Acceptance criteria**

- [ ] Dependency table in [aot-constraints.md](../aot-constraints.md) kept current.
- [ ] New packages verified by an AOT publish + runtime exercise of the feature that uses them.
- [ ] Packages that cannot be made warning-free are rejected, with the rationale noted.

---

### E7-US5 — CI publish matrix (optional for MVP)

**As a** developer  
**I want** CI to publish AOT builds on Linux and Windows  
**So that** platform-specific AOT breakage is caught automatically.

**Acceptance criteria**

- [ ] CI job publishes both RIDs on matching runners.
- [ ] Build fails on any trim/AOT warning.
- [ ] Artifacts downloadable from the CI run.

## Definition of done (epic)

A published Native AOT SmashingEditor binary performs the full MVP workflow on Linux and Windows, with a warning-free publish log and a documented smoke test.
