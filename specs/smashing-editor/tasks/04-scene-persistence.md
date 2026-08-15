# Tasks — E4: World code persistence

Epic: [../epics/04-scene-persistence.md](../epics/04-scene-persistence.md) · Format: [../world-code-format.md](../world-code-format.md)

## Project setup

### E4-T01 — Create `SmashingEditor.WorldCode` project

**Story:** E4-US1 · **Depends on:** E1-T03 · **Size:** S

Class library at `SmashingEditor/SmashingEditor.WorldCode/` referencing `Microsoft.CodeAnalysis.CSharp` and `SmashingEditor.Core`. This project is the **only** place Roslyn may appear; Core must keep zero dependencies so consumers are unaffected.

**Done when**
- [ ] Added to `SmashingEditor.sln` and builds under the shared `Directory.Build.props` baseline.
- [ ] `SmashingEditor.Core` has no reference to Roslyn, directly or transitively.
- [ ] Publishing the app with AOT stays warning-free apart from the known MonoGame `IL2104`.

---

### E4-T02 — `WorldFileLayout` — describe the file being edited

**Story:** E4-US1 · **Depends on:** E4-T01 · **Size:** M

Add a type holding what was discovered about an opened file: the object type name, kind enum name, settings type name, vector type name, the syntax nodes for the `Settings` and `Objects` members, and the format marker version. Saving needs all of it to write the same shape back.

**Done when**
- [ ] Names are read from the file, with the documented defaults used only for new files.
- [ ] The layout carries enough state that a save never has to re-guess the file's shape.

## Reading

### E4-T03 — Locate the edited members

**Story:** E4-US1 · **Depends on:** E4-T02 · **Size:** M

Parse with `CSharpSyntaxTree.ParseText` and locate the `Settings` initializer and the `Objects` collection expression by member name. Report a precise error when either is missing or is not the expected form.

**Done when**
- [ ] Both members found in the sample world file.
- [ ] Missing or misshapen members produce a refusal naming the member.
- [ ] No use of semantic models, `Compilation`, or MSBuild workspaces — syntax APIs only, per the spike.

---

### E4-T04 — Literal readers

**Story:** E4-US1 · **Depends on:** E4-T03 · **Size:** M

Read strings, integers, booleans, enum member names, `new Vector3(x, y, z)`, and string collection expressions. Handle negation: `-3f` is unary minus applied to a literal, not a literal, which is the first thing that breaks a naive reader. Parse numbers with `CultureInfo.InvariantCulture`.

**Done when**
- [ ] Negative coordinates read correctly.
- [ ] `f`/`d` suffixes and exponent forms are accepted.
- [ ] Anything non-literal returns "not representable" rather than a wrong value.

---

### E4-T05 — Map world objects to `SceneData`

**Story:** E4-US1 · **Depends on:** E4-T04 · **Size:** M

Build `SceneData` from the parsed entries: `Id`, `Kind`, `Asset`, transform, `Layer`/`Visible`/`Billboard` into `RenderData`, `Tags`, plus `GroundY` from settings. Omitted properties take their documented defaults.

**Done when**
- [ ] Parsed scene passes `SceneValidator`.
- [ ] Defaults applied for omitted properties.
- [ ] Duplicate ids in the file are rejected with a readable message.

---

### E4-T06 — Refusal diagnostics

**Story:** E4-US4 · **Depends on:** E4-T04 · **Size:** M

Add `WorldCodeFormatException` carrying file path, line number, and a human-readable reason. Cover computed values, loops, unknown properties, unparseable C#, and a format marker newer than supported.

**Done when**
- [ ] Each rejected construct produces a distinct, specific message.
- [ ] Line numbers point at the offending construct.
- [ ] Nothing is loaded on refusal — no partial scene.

## Writing

### E4-T07 — Update an existing entry in place

**Story:** E4-US2 · **Depends on:** E4-T05 · **Size:** L

Rewrite only the properties whose values changed, replacing individual literal nodes rather than regenerating entries. Preserve trivia so untouched lines stay byte-identical.

**Done when**
- [ ] Changing one position changes exactly one line.
- [ ] Comments attached to entries survive.
- [ ] Properties absent from the file are added only when their value stops being the default.

---

### E4-T08 — Insert and remove entries

**Story:** E4-US2 · **Depends on:** E4-T07 · **Size:** L

Append new entries to the `Objects` collection expression and delete removed ones. Synthesized nodes carry no whitespace, so copy sibling leading trivia; `NormalizeWhitespace()` on the file is forbidden because it reformats code the editor does not own.

**Done when**
- [ ] Inserted entries match sibling indentation and land on their own lines.
- [ ] Deleting an entry leaves surrounding entries and their comments untouched.
- [ ] Result re-parses as valid C#.

---

### E4-T09 — Atomic file write

**Story:** E4-US2 · **Depends on:** E4-T08 · **Size:** S

Write to a temporary file in the target directory, then move it into place. The target is a source file the author may be editing, so a partial write is unacceptable. Preserve the file's existing line endings and trailing-newline convention.

**Done when**
- [ ] Interrupted save leaves the original file intact.
- [ ] Line endings unchanged (CRLF stays CRLF).

---

### E4-T10 — Write-then-verify

**Story:** E4-US5 · **Depends on:** E4-T09 · **Size:** M

After writing, re-parse the output and compare the resulting `SceneData` to what was in memory. Report a mismatch as a save failure and keep the original file.

**Done when**
- [ ] Verification runs on every save.
- [ ] A deliberately broken writer is caught by the check (prove it once during development).

---

### E4-T11 — Scaffold a new world

**Story:** E4-US3 · **Depends on:** E4-T08 · **Size:** M

Generate a world file with the format marker, namespace, and empty members, plus a types file when one is absent. The types file is written once and never modified afterwards.

**Done when**
- [ ] Generated files compile as-is.
- [ ] Re-scaffolding never overwrites an existing types file.

## Editor integration

### E4-T12 — Open, save, save-as, new commands

**Story:** E4-US1, E4-US2, E4-US3 · **Depends on:** E4-T10, E4-T11, E3-T01 · **Size:** M

Bind the commands, track the open file path in `EditorSceneState`, prompt before discarding unsaved changes, and surface success and failure in the overlay. Keep an AOT-safe file picker per E4-US1.

**Done when**
- [ ] Bindings listed in the overlay and documented in `SmashingEditor/README.md`.
- [ ] Overlay shows the open file path and dirty state.
- [ ] Refusals and save failures are shown, not thrown.

---

### E4-T13 — Sample world project

**Story:** E4-US6 · **Depends on:** E4-T11 · **Size:** S

Commit `SmashingEditor/samples/world/` with a world file (one mesh, one sprite) and its types file, generated by the editor so it cannot drift from what the writer produces. Include it in a build check so it must keep compiling.

**Done when**
- [ ] Sample compiles.
- [ ] Open → save → reopen leaves it byte-identical.

---

### E4-T14 — JSON export (Should)

**Story:** E4-US7 · **Depends on:** E4-T12 · **Size:** S

Add an explicit export command writing `.scene.json` through Core's existing serializer. One-way by design.

**Done when**
- [ ] Export produces a file the `AotProbe` round-trips.
- [ ] Documented as an interchange path, not a save format.
