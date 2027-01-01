# Tasks — SmashingEditor

Implementation-level breakdown of every epic and user story in [../epics/](../epics/). Epics describe *what* and *why*; these files describe *what to actually do*.

## Index

| Epic | Tasks | Count | State |
|------|-------|-------|-------|
| E1 — Core library & standalone solution | [01-shared-core.md](./01-shared-core.md) | 15 | Complete |
| E2 — Editor shell & viewport | [02-editor-viewport.md](./02-editor-viewport.md) | 12 | Complete |
| E3 — Scene editing | [03-scene-editing.md](./03-scene-editing.md) | 19 | Complete + translate gizmo |
| E4 — World code persistence | [04-scene-persistence.md](./04-scene-persistence.md) | 18 | Complete |
| E5 — 2.5D authoring conventions | [05-25d-conventions.md](./05-25d-conventions.md) | 9 | Complete |
| E6 — Asset strings & polish | [06-assets-and-polish.md](./06-assets-and-polish.md) | 10 | Complete (ImGui inspector; T01–T02 moved to E8) |
| E7 — Editor chrome (menus) | [07-editor-ui.md](./07-editor-ui.md) | 11 | Complete |
| E8 — Real asset preview | [08-asset-preview.md](./08-asset-preview.md) | 17 | Complete |
| E9 — Asset import & content registration | [09-asset-import.md](./09-asset-import.md) | 11 | Complete |
| E10 — Asset browser | [10-asset-browser.md](./10-asset-browser.md) | 10 | Complete |
| E11 — Lighting & effects preview | [11-lighting-and-effects-preview.md](./11-lighting-and-effects-preview.md) | 7 | Complete (animation deferred) |
| E12 — AOT publishing & verification | [12-aot-publishing.md](./12-aot-publishing.md) | 9 | Complete |
| E13 — Authoring speed | [13-authoring-speed.md](./13-authoring-speed.md) | 6 | Complete |
| E14 — Point-light cubemap shadows | [14-point-light-cubemap-shadows.md](./14-point-light-cubemap-shadows.md) | 6 | Complete |
| E15 — Runtime performance | [15-runtime-performance.md](./15-runtime-performance.md) | 10 | Planned |
| Consumer — SuperSmasher.Client | [consumers-supersmasher.md](./consumers-supersmasher.md) | 17 | Reworked: world project, no editor reference |

## Task ID scheme

`<epic>-T<nn>` — for example `E1-T07`, `E4-T03`, `CS-T12`. IDs are stable: never renumber a task, append new ones at the end of the file.

Each task states the user story it serves, so traceability runs both ways:

```
Epic E1 → E1-US3 (serialize AOT-safely) → E1-T07, E1-T08, E1-T09
```

## Task format

```
### E1-T07 — Add source-generated JSON context

**Story:** E1-US3 · **Depends on:** E1-T06 · **Size:** M

One or two sentences of concrete guidance, including file paths and API shape.

**Done when**
- [ ] Verifiable outcome
- [ ] Verifiable outcome
```

## Size legend

| Size | Meaning |
|------|---------|
| **S** | Under an hour; single file, mechanical |
| **M** | Half a day; a few files or non-trivial logic |
| **L** | A day or more; new subsystem, or spike with unknown outcome |
| **?** | Spike — timebox it, outcome is a decision plus notes |

## Working rules

1. **Read [../aot-constraints.md](../aot-constraints.md) first.** Native AOT bans reflection-based patterns; several tasks exist only because of it.
2. **Build after every task.** `dotnet build SmashingEditor.sln` must stay green with warnings-as-errors.
3. **Publish Core AOT periodically.** From E1 onward, run AotProbe `--selftest` under `PublishAot` at least once per epic that touches Core ([E12-T06](./12-aot-publishing.md)). The editor is JIT — `dotnet run` is the App check.
4. **No game references.** Nothing under `SmashingEditor/` may reference `SuperSmasher.Client`.
5. **Spikes produce written decisions.** `?`-sized tasks are done when the decision and rationale are recorded in the relevant spec doc, not when code exists.

## Suggested first slice

`E1-T01` → `E1-T15` gives a compiling, AOT-verified Core with sample JSON and no UI. That is the smallest useful milestone and de-risks the JSON-under-AOT question before any rendering work starts.
