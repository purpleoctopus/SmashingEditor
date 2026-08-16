# Tasks — E4: World code persistence

Epic: [../epics/04-scene-persistence.md](../epics/04-scene-persistence.md) · Format: [../world-code-format.md](../world-code-format.md)

## Status: complete (extended)

All 18 tasks implemented in `SmashingEditor/SmashingEditor.WorldCode/` and wired through `SmashingEditor.App`. Verified on .NET 10 / linux-x64:

- `dotnet build SmashingEditor.sln` — succeeds, 0 warnings, including `SmashingEditor.SampleWorld`.
- `dotnet run --project SmashingEditor.App -- --world-selftest` — PASS: no-op rewrite is byte-identical, a position change edits one line and keeps comments, computed positions are refused with a line number, scaffolding writes a class library with explicit Scene `Compile` items, nested projects are not listed, `newworld` stays in memory until save, switching preserves dirty worlds, `save` writes only the current world, `saveall` writes the rest.

Deviations from the task text, all deliberate:

| Task | Deviation |
|------|-----------|
| E4-T06 | Unknown extra properties on an initializer are **preserved**, not refused. Refusing them would make any game-added field uneditable; type ownership says games may add members. |
| E4-T12 | File picking is the [E7 File menu](./07-editor-ui.md) (native dialog, or an ImGui path prompt if no dialog tool). Unsaved Open/New offers Save / Discard / Cancel. |
| E4-T16 | Worlds are `Compile` items with `<Category>Scene</Category>` (`EnableDefaultCompileItems` is false). World files have no format-version comment. `newworld` is in-memory until save. |

## Project setup

### E4-T01 — Create `SmashingEditor.WorldCode` project

**Story:** E4-US1 · **Depends on:** E1-T03 · **Size:** S

Class library at `SmashingEditor/SmashingEditor.WorldCode/` referencing `Microsoft.CodeAnalysis.CSharp` and `SmashingEditor.Core`. This project is the **only** place Roslyn may appear; Core must keep zero dependencies so consumers are unaffected.

**Done when**
- [x] Added to `SmashingEditor.sln` and builds under the shared `Directory.Build.props` baseline.
- [x] `SmashingEditor.Core` has no reference to Roslyn, directly or transitively.
- [x] Publishing the app with AOT stays warning-free apart from the known MonoGame `IL2104`.

---

### E4-T02 — `WorldFileLayout` — describe the file being edited

**Story:** E4-US1 · **Depends on:** E4-T01 · **Size:** M

Add a type holding what was discovered about an opened file: the object type name, kind enum name, settings type name, vector type name, and the syntax nodes for the `Settings` and `Objects` members. Saving needs all of it to write the same shape back.

**Done when**
- [x] Names are read from the file, with the documented defaults used only for new files.
- [x] The layout carries enough state that a save never has to re-guess the file's shape.

## Reading

### E4-T03 — Locate the edited members

**Story:** E4-US1 · **Depends on:** E4-T02 · **Size:** M

Parse with `CSharpSyntaxTree.ParseText` and locate the `Settings` initializer and the `Objects` collection expression by member name. Report a precise error when either is missing or is not the expected form.

**Done when**
- [x] Both members found in the sample world file.
- [x] Missing or misshapen members produce a refusal naming the member.
- [x] No use of semantic models, `Compilation`, or MSBuild workspaces — syntax APIs only, per the spike.

---

### E4-T04 — Literal readers

**Story:** E4-US1 · **Depends on:** E4-T03 · **Size:** M

Read strings, integers, booleans, enum member names, `new Vector3(x, y, z)`, and string collection expressions. Handle negation: `-3f` is unary minus applied to a literal, not a literal, which is the first thing that breaks a naive reader. Parse numbers with `CultureInfo.InvariantCulture`.

**Done when**
- [x] Negative coordinates read correctly.
- [x] `f`/`d` suffixes and exponent forms are accepted.
- [x] Anything non-literal returns "not representable" rather than a wrong value.

---

### E4-T05 — Map world objects to `SceneData`

**Story:** E4-US1 · **Depends on:** E4-T04 · **Size:** M

Build `SceneData` from the parsed entries: `Id`, `Kind`, `Asset`, transform, `Layer`/`Visible`/`Billboard` into `RenderData`, `Tags`, plus `GroundY` from settings. Omitted properties take their documented defaults.

**Done when**
- [x] Parsed scene passes `SceneValidator`.
- [x] Defaults applied for omitted properties.
- [x] Duplicate ids in the file are rejected with a readable message.

---

### E4-T06 — Refusal diagnostics

**Story:** E4-US4 · **Depends on:** E4-T04 · **Size:** M

Add `WorldCodeFormatException` carrying file path, line number, and a human-readable reason. Cover computed values, loops, unknown properties, and unparseable C#.

**Done when**
- [x] Each rejected construct produces a distinct, specific message.
- [x] Line numbers point at the offending construct.
- [x] Nothing is loaded on refusal — no partial scene.

## Writing

### E4-T07 — Update an existing entry in place

**Story:** E4-US2 · **Depends on:** E4-T05 · **Size:** L

Rewrite only the properties whose values changed, replacing individual literal nodes rather than regenerating entries. Preserve trivia so untouched lines stay byte-identical.

**Done when**
- [x] Changing one position changes exactly one line.
- [x] Comments attached to entries survive.
- [x] Properties absent from the file are added only when their value stops being the default.

---

### E4-T08 — Insert and remove entries

**Story:** E4-US2 · **Depends on:** E4-T07 · **Size:** L

Append new entries to the `Objects` collection expression and delete removed ones. Synthesized nodes carry no whitespace, so copy sibling leading trivia; `NormalizeWhitespace()` on the file is forbidden because it reformats code the editor does not own.

**Done when**
- [x] Inserted entries match sibling indentation and land on their own lines.
- [x] Deleting an entry leaves surrounding entries and their comments untouched.
- [x] Result re-parses as valid C#.

---

### E4-T09 — Atomic file write

**Story:** E4-US2 · **Depends on:** E4-T08 · **Size:** S

Write to a temporary file in the target directory, then move it into place. The target is a source file the author may be editing, so a partial write is unacceptable. Preserve the file's existing line endings and trailing-newline convention.

**Done when**
- [x] Interrupted save leaves the original file intact.
- [x] Line endings unchanged (CRLF stays CRLF).

---

### E4-T10 — Write-then-verify

**Story:** E4-US5 · **Depends on:** E4-T09 · **Size:** M

After writing, re-parse the output and compare the resulting `SceneData` to what was in memory. Report a mismatch as a save failure and keep the original file.

**Done when**
- [x] Verification runs on every save.
- [x] A deliberately broken writer is caught by the check (prove it once during development).

---

### E4-T11 — Scaffold a new world

**Story:** E4-US3 · **Depends on:** E4-T08 · **Size:** M

Generate a world file with the namespace and empty members, plus a types file when one is absent. The types file is written once and never modified afterwards.

**Done when**
- [x] Generated files compile as-is.
- [x] Re-scaffolding never overwrites an existing types file.

## Editor integration

### E4-T12 — Open, save, save-as, new commands

**Story:** E4-US1, E4-US2, E4-US3 · **Depends on:** E4-T10, E4-T11, E3-T01 · **Size:** M

Bind the commands, track the open file path in `EditorSceneState`, prompt before discarding unsaved changes, and surface success and failure in the overlay. Keep an AOT-safe file picker per E4-US1.

**Done when**
- [x] Bindings listed in the overlay and documented in `SmashingEditor/README.md`.
- [x] Overlay shows the open file path and dirty state.
- [x] Refusals and save failures are shown, not thrown.

---

### E4-T13 — Sample world project

**Story:** E4-US6 · **Depends on:** E4-T11 · **Size:** S

Commit `SmashingEditor/samples/world/` with a world file (one mesh, one sprite) and its types file, generated by the editor so it cannot drift from what the writer produces. Include it in a build check so it must keep compiling.

**Done when**
- [x] Sample compiles.
- [x] Open → save → reopen leaves it byte-identical.

---

### E4-T14 — JSON export (Should)

**Story:** E4-US7 · **Depends on:** E4-T12 · **Size:** S

Add an explicit export command writing `.scene.json` through Core's existing serializer. One-way by design.

**Done when**
- [x] Export produces a file the `AotProbe` round-trips.
- [x] Documented as an interchange path, not a save format.

## World projects

### E4-T15 — Scaffold a class library

**Story:** E4-US3 · **Depends on:** E4-T11 · **Size:** M

`new` / `saveas` against a folder or `.csproj` writes an SDK-style class library by hand: `{Name}.csproj`, `WorldTypes.cs` if missing, and a first world file. Do not call `dotnet new`, MSBuild, or `dotnet sln add`. The csproj is self-contained (`net10.0`) so dropping the folder into a game repo is enough. Default `editor.profile.json` + empty `assets/` are written by the App (E8-T17), not by WorldCode.

**Done when**
- [x] Generated folder compiles with `dotnet build` on the csproj alone.
- [x] Re-running scaffold refuses to overwrite an existing csproj.
- [x] Types file still never overwritten.

---

### E4-T16 — Enumerate world files in a project

**Story:** E4-US8 · **Depends on:** E4-T15 · **Size:** M

Opening a `.csproj` (or a `.cs` beside one) lists `Compile` items with `<Category>Scene</Category>`. Scaffolded projects set `EnableDefaultCompileItems` to false and include `WorldTypes.cs` plus each world file explicitly. `newworld` adds an in-memory world; save registers the Scene `Compile`. No compilation, no `Assembly.LoadFile`, no MSBuild workspace.

**Done when**
- [x] Sample project lists both world files and excludes `WorldTypes.cs`.
- [x] A project with no Scene compiles is refused with a message naming the csproj.
- [x] A nested folder with its own `.csproj` is not listed unless this project compiles those files as Scene.

---

### E4-T17 — Switch worlds in the open project

**Story:** E4-US8 · **Depends on:** E4-T16, E4-T12 · **Size:** M

Keep a project session (csproj path + world file list) on `EditorSceneState`. A sidebar lists the files; click, `[` / `]`, or `world <index|name>` switches without discarding other worlds' edits. `newworld <Name>` adds an in-memory world; `save` / `saveall` write files and Scene `Compile` entries.

**Done when**
- [x] Overlay shows the list and highlights the current file.
- [x] Switching reparses only the chosen path.
- [x] Bindings listed in `SmashingEditor/README.md`.

---

### E4-T18 — Sample project has two worlds

**Story:** E4-US6, E4-US8 · **Depends on:** E4-T16 · **Size:** S

Keep `DemoWorld.cs` populated. Add a second empty world file so opening `SmashingEditor.SampleWorld.csproj` exercises the sidebar. Self-test covers project scaffold and enumeration.

**Done when**
- [x] Sample still compiles.
- [x] Self-test asserts two Scene files and that types are not listed.
