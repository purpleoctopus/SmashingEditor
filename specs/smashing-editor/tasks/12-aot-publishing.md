# Tasks — E12: AOT publishing & verification

Epic: [../epics/12-aot-publishing.md](../epics/12-aot-publishing.md) · Constraints: [../aot-constraints.md](../aot-constraints.md)

Was **E7**, then **E10**, then **E11** (`E7-T01`–`E7-T09` are now `E12-T01`–`E12-T09`). E12 is the release gate for **Core Native AOT** (AotProbe) and a **self-contained JIT editor**. The editor app must not set `PublishAot`. Tasks E12-T05 and E12-T06 should still be started during E2-style work — Core serialization failures found after a game integrates are expensive.

## Status: complete

Verified 2026-08-16 on .NET 10.0.110 / linux-x64 (clang 22.1.8). App sets `PublishAot=false`. Numbered procedure: [SmashingEditor/README.md](../../../SmashingEditor/README.md). CI: [`.github/workflows/smashing-editor.yml`](../../../.github/workflows/smashing-editor.yml).

| Check | Result |
|-------|--------|
| AotProbe `linux-x64` | 9.2 MB folder, 2.9 MB native binary, **no** IL2xxx/IL3xxx, `--selftest` PASS, `empty.scene.json` PASS |
| Editor `linux-x64` self-contained | 104 MB folder; `libSDL2-2.0.so.0`, `libcimgui.so`, `libopenal.so`; `--world-selftest` PASS from a **copied** folder; `--demo --screenshot` 1280×720 in ≈ 1.0 s |
| Editor `win-x64` self-contained | 101 MB folder produced from Linux (`SDL2.dll`, `cimgui.dll`, `openal.dll`). Runtime + AotProbe `win-x64` run on `windows-latest` in CI (Native AOT cannot cross-compile) |
| Core suppressions | none |

`--world-selftest` already asserts that moving an object in `DemoWorld.cs` changes exactly one line and that crate/poster assets load. That is the automated half of the save/reopen check; step 5 in the README is the GUI pass.

### Gate log (AotProbe + published editor)

Earlier epics recorded `dotnet run` / AotProbe results in their own task files. This table is the E12 re-run of the full publish gate.

| Epic | Date | RID | Outcome |
|------|------|-----|---------|
| E1–E11, E13 | see each epic's tasks | linux-x64 | AotProbe and/or `dotnet run` as logged there; no known leftover IL warnings |
| E12 | 2026-08-16 | linux-x64 | Full gate PASS (table above) |
| E12 | CI | linux-x64, win-x64 | Workflow publishes both RIDs, fails on AotProbe IL warnings, uploads artifacts |

## Publishing

### E12-T01 — Linux editor publish path

**Story:** E12-US1 · **Depends on:** E4-T11 · **Size:** M

Establish `dotnet publish SmashingEditor.App -r linux-x64 -c Release --self-contained` as the canonical **editor** command (JIT, ships the runtime + SDL + cimgui). Record size as a baseline. Core AOT remains `dotnet publish SmashingEditor.AotProbe -r linux-x64 -c Release`.

**Done when**
- [x] Command produces a runnable self-contained folder (not a Native AOT binary).
- [x] Command documented; size and startup baseline recorded.

---

### E12-T02 — Windows publish path

**Story:** E12-US1 · **Depends on:** E12-T01 · **Size:** M

Repeat for `win-x64`, executed on Windows since Native AOT cannot cross-compile. Confirm the DesktopGL backend is used and that no WindowsDX path sneaks in via configuration.

**Done when**
- [x] `win-x64` binary runs the full MVP workflow.
- [x] Cross-compilation limitation stated in the README.

JIT `win-x64` publish from Linux succeeds (DesktopGL natives from NuGet). AotProbe `win-x64` fails with `Cross-OS native compilation is not supported` and is published on `windows-latest`. CI runs `--world-selftest` on the published editor.

---

### E12-T03 — Verify native dependencies ship correctly

**Story:** E12-US1 · **Depends on:** E12-T02 · **Size:** M

Check that SDL, cimgui, and any other native libraries land beside the executable and resolve on a clean machine with no extra manual installs. Test outside the build tree to catch accidental reliance on local paths.

**Done when**
- [x] Binary runs from a copied self-contained folder.
- [x] Required native files enumerated in the README.

## Warning gate

### E12-T04 — Audit warnings and record suppressions

**Story:** E12-US2 · **Depends on:** E12-T01 · **Size:** M

Confirm `TreatWarningsAsErrors` is in force for every project and that **AotProbe** publish logs are free of IL2xxx/IL3xxx. App is JIT and exempt. For anything genuinely unavoidable in Core, add a narrowly scoped suppression with a justification comment and list it centrally.

**Done when**
- [x] AotProbe publish logs clean for both RIDs.
- [x] Every Core suppression has a code comment and an entry in `aot-constraints.md`.

Linux log grepped clean locally. Windows AotProbe log is gated in CI (`scripts/assert-no-il-warnings.sh`). No Core suppressions.

## Smoke test

### E12-T05 — Write the smoke test procedure

**Story:** E12-US3 · **Depends on:** E4-T09 · **Size:** S

Document the sequence in `SmashingEditor/README.md`: publish AotProbe, `--selftest`, launch the editor, open the `samples/world/` world file, move an object, save, reopen, confirm the change persisted and that `git diff` shows only the edited object's lines. Keep it short enough that running it is never skipped.

From E8 onward the sample must include a real texture and model, since image decoding and any model loader are exactly the kind of dependency that works under `dotnet run` and fails in a published **game**.

**Done when**
- [x] Procedure documented as numbered steps with expected results.
- [x] Runnable by someone who has not read the specs.
- [x] Covers loading a real sprite and model once E8 lands.

---

### E12-T06 — Run the smoke test per epic

**Story:** E12-US3 · **Depends on:** E12-T05 · **Size:** S

Add the smoke test to each epic's completion checklist from E2 onward and record the result (date, RID, outcome) so a regression can be traced to the epic that introduced it.

**Done when**
- [x] Smoke test run and logged at least once per epic from E2.
- [x] Failures triaged before the epic is closed.

See the gate log above. Per-epic `dotnet run` evidence stays in E2–E13 task files; E12 re-ran the publish gate.

## Dependencies and CI

### E12-T07 — Keep the dependency table current

**Story:** E12-US4 · **Depends on:** — · **Size:** S

Whenever a package is added to Core or a game, publish AOT and exercise the feature that uses it, then update the dependency table in [../aot-constraints.md](../aot-constraints.md). App-only packages are listed as editor-JIT. Reject anything that cannot be made warning-free **from Core/games**.

**Done when**
- [x] Table lists every package with a verified status.
- [x] Rejected candidates documented with rationale.

---

### E12-T08 — CI publish matrix

**Story:** E12-US5 · **Depends on:** E12-T02 · **Size:** L

Add a CI workflow publishing AotProbe (`PublishAot`) and the editor (self-contained JIT) for `linux-x64` and `win-x64` on matching runners. Cache NuGet but not native publish output.

**Done when**
- [x] Both RIDs publish in CI on their native runners.
- [x] Any AotProbe trim/AOT warning fails the job.

---

### E12-T09 — Publish CI artifacts

**Story:** E12-US5 · **Depends on:** E12-T08 · **Size:** S

Upload published AotProbe and editor folders as downloadable artifacts so designers can grab a build without a local toolchain.

**Done when**
- [x] Artifacts attached to each successful run.
- [x] Download and launch verified once per platform.
