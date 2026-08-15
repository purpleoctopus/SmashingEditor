# Tasks — E7: AOT publishing & verification

Epic: [../epics/07-aot-publishing.md](../epics/07-aot-publishing.md) · Constraints: [../aot-constraints.md](../aot-constraints.md)

E7 is the release gate, but tasks E7-T05 and E7-T06 should be started during E2 — AOT failures found after E4 are far more expensive to diagnose.

## Publishing

### E7-T01 — Linux publish path

**Story:** E7-US1 · **Depends on:** E4-T11 · **Size:** M

Establish `dotnet publish SmashingEditor.App -r linux-x64 -c Release` as the canonical command and capture it in `SmashingEditor/README.md`. Record the resulting binary size and cold start time as a baseline for later regressions.

**Done when**
- [ ] Command produces a runnable native binary.
- [ ] Command documented; size and startup baseline recorded.

---

### E7-T02 — Windows publish path

**Story:** E7-US1 · **Depends on:** E7-T01 · **Size:** M

Repeat for `win-x64`, executed on Windows since Native AOT cannot cross-compile. Confirm the DesktopGL backend is used and that no WindowsDX path sneaks in via configuration.

**Done when**
- [ ] `win-x64` binary runs the full MVP workflow.
- [ ] Cross-compilation limitation stated in the README.

---

### E7-T03 — Verify native dependencies ship correctly

**Story:** E7-US1 · **Depends on:** E7-T02 · **Size:** M

Check that SDL and any other native libraries land beside the executable and resolve on a clean machine with no .NET runtime and no MonoGame install. Test outside the build tree to catch accidental reliance on local paths.

**Done when**
- [ ] Binary runs from a copied folder on a machine without .NET installed.
- [ ] Required native files enumerated in the README.

## Warning gate

### E7-T04 — Audit warnings and record suppressions

**Story:** E7-US2 · **Depends on:** E7-T01 · **Size:** M

Confirm `TreatWarningsAsErrors` is in force for every project and that publish logs are free of IL2xxx/IL3xxx. For anything genuinely unavoidable, add a narrowly scoped suppression with a justification comment and list it centrally — an unexplained suppression is indistinguishable from a bug.

**Done when**
- [ ] Publish logs clean for both RIDs.
- [ ] Every suppression has a code comment and an entry in `aot-constraints.md`.

## Smoke test

### E7-T05 — Write the smoke test procedure

**Story:** E7-US3 · **Depends on:** E4-T09 · **Size:** S

Document the sequence in `SmashingEditor/README.md`: publish, launch, open the `samples/world/` world file, move an object, save, reopen, confirm the change persisted and that `git diff` shows only the edited object's lines. Keep it short enough that running it is never skipped.

From E8 onward the sample must include a real texture and model, since image decoding and any model loader are exactly the kind of dependency that works under `dotnet run` and fails in a published binary.

**Done when**
- [ ] Procedure documented as numbered steps with expected results.
- [ ] Runnable by someone who has not read the specs.
- [ ] Covers loading a real sprite and model once E8 lands.

---

### E7-T06 — Run the smoke test per epic

**Story:** E7-US3 · **Depends on:** E7-T05 · **Size:** S

Add the smoke test to each epic's completion checklist from E2 onward and record the result (date, RID, outcome) so a regression can be traced to the epic that introduced it.

**Done when**
- [ ] Smoke test run and logged at least once per epic from E2.
- [ ] Failures triaged before the epic is closed.

## Dependencies and CI

### E7-T07 — Keep the dependency table current

**Story:** E7-US4 · **Depends on:** — · **Size:** S

Whenever a package is added, publish AOT and exercise the feature that uses it, then update the dependency table in [../aot-constraints.md](../aot-constraints.md) with the verdict. Reject anything that cannot be made warning-free, recording why.

**Done when**
- [ ] Table lists every package with a verified status.
- [ ] Rejected candidates documented with rationale.

---

### E7-T08 — CI publish matrix

**Story:** E7-US5 · **Depends on:** E7-T02 · **Size:** L

Add a CI workflow publishing `linux-x64` and `win-x64` on matching runners, with warnings failing the build. Cache NuGet but not the AOT output, so compilation problems are never masked by a stale cache.

**Done when**
- [ ] Both RIDs publish in CI on their native runners.
- [ ] Any trim/AOT warning fails the job.

---

### E7-T09 — Publish CI artifacts

**Story:** E7-US5 · **Depends on:** E7-T08 · **Size:** S

Upload both published binaries as downloadable artifacts so designers can grab a build without a local toolchain.

**Done when**
- [ ] Artifacts attached to each successful run.
- [ ] Download and launch verified once per platform.
