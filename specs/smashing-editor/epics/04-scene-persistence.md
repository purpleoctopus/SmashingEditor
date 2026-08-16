# Epic E4 — World code persistence

**Priority:** MVP  
**Status:** Complete — extended with world *projects* (class library scaffold + multi-file open). See [../tasks/04-scene-persistence.md](../tasks/04-scene-persistence.md).  
**Depends on:** E1, E3  
**Outcome:** Scenes are opened from and saved back into C# world files in the game's own `GameName.World` class library; SmashingEditor MVP is complete.  
**Tasks:** [../tasks/04-scene-persistence.md](../tasks/04-scene-persistence.md)

Format, accepted subset, and preservation rules: [../world-code-format.md](../world-code-format.md). Feasibility evidence: [../spikes/roslyn-aot.md](../spikes/roslyn-aot.md).

Roslyn is confined to `SmashingEditor.WorldCode`. `SmashingEditor.Core` keeps zero dependencies so consumers stay unaffected.

## User stories

### E4-US1 — Open a world file

**As a** level designer  
**I want** to open a `.cs` world file from a game project  
**So that** I can see and edit the world that game actually compiles.

**Acceptance criteria**

- [x] Open (e.g. `Ctrl+O`) accepts any path the user chooses (`.cs` or `.csproj`).
- [x] `Settings` and `Objects` are parsed into `SceneData`; objects appear at their stored transforms.
- [x] Type names (object type, kind enum, settings type) are taken from the opened file, not hardcoded.
- [x] Confirm before discarding unsaved changes.
- [x] File picking works in an AOT build: SDL-provided dialog, thin P/Invoke wrapper, or typed-path fallback — no reflection-heavy UI toolkit (see [../aot-constraints.md](../aot-constraints.md)).

---

### E4-US2 — Save edits back into the file

**As a** level designer  
**I want** save to update the world file in place  
**So that** the game compiles my changes with no export step.

**Acceptance criteria**

- [x] Save (e.g. `Ctrl+S`) rewrites only the `Settings` and `Objects` members. An untitled session with no file yet uses the Save As folder picker and creates a project.
- [x] Everything else in the file is byte-identical afterwards, including usings, other members, and comments.
- [x] Unchanged entries are not re-serialized; new entries match sibling indentation.
- [x] Write is atomic (temp file, then move) — a crash mid-save cannot truncate the author's source file.
- [x] Dirty flag clears only after a successful write.

---

### E4-US3 — Create a new world project

**As a** level designer  
**I want** to create a C# class library for worlds from scratch  
**So that** I can drop a `GameName.World` folder into a game repo without hand-writing a csproj.

**Acceptance criteria**

- [x] New world prompts for a target folder (or `.csproj` path) and namespace.
- [x] Editor writes a self-contained SDK-style `.csproj`, `WorldTypes.cs` if absent, a first world file, a default `editor.profile.json`, and an empty `assets/` folder (profile details in [E8-US1](./08-asset-preview.md)).
- [x] The types file is never overwritten if it already exists.
- [x] A second world can be added to an already-open project (`newworld`); the `.cs` file and csproj Scene entry are written on save, not when the world is created.
- [x] Scaffolding does not invoke `dotnet new`, MSBuild, or `dotnet sln add`.
- [x] Prompt if unsaved changes exist.

---

### E4-US4 — Refuse files that cannot round-trip

**As a** level designer  
**I want** a clear refusal when a world file contains real code  
**So that** the editor never silently drops or corrupts my work.

**Acceptance criteria**

- [x] A computed position, loop, constant, or method call in the edited members fails the open.
- [x] The message names the file, the line, and the construct that was rejected.
- [x] Nothing is loaded and nothing is written on refusal.
- [x] A file the reader cannot parse as the declarative subset is refused rather than guessed at.

---

### E4-US5 — Verify the write before trusting it

**As a** level designer  
**I want** the editor to prove its own output is correct  
**So that** a bug in code generation cannot quietly damage a source file.

**Acceptance criteria**

- [x] `SceneValidator` runs before save; errors are listed and the write is blocked.
- [x] After writing, the file is re-parsed and compared to the in-memory scene; a mismatch is reported as a save failure.
- [x] The original file is left intact when a save fails for any reason.

---

### E4-US6 — Sample world in repo

**As a** developer  
**I want** a committed sample world  
**So that** the format is documented by something that compiles.

**Acceptance criteria**

- [x] `SmashingEditor/samples/world/` holds a compiling class library with at least two world files (one populated, one empty) and its types file.
- [x] The sample compiles as part of a check, so it cannot drift from the format the editor writes.
- [x] Opening, saving, and reopening a world file leaves it byte-identical.

---

### E4-US7 — JSON export (Should, not MVP)

**As a** developer  
**I want** to export the current scene as `.scene.json`  
**So that** tooling, diffing, and games that prefer runtime data still have a path.

**Acceptance criteria**

- [x] Export writes through Core's existing `SceneSerializer`.
- [x] Export is explicitly a one-way convenience; the world file remains the source of truth.

---

### E4-US8 — Open a world project with several files

**As a** level designer  
**I want** to open the world's `.csproj` and switch between its world files  
**So that** one game library can hold several areas without closing the editor.

**Acceptance criteria**

- [x] Opening a `.csproj` (or a `.cs` that sits next to one) lists `Compile` items marked `<Category>Scene</Category>`. `WorldTypes.cs` is compiled without that category. Nested projects are not listed because they are not in this csproj.
- [x] Enumeration reads `Compile` items from the csproj (`XDocument`). The editor does not compile the project, load a DLL, or use an MSBuild workspace.
- [x] A sidebar lists the project's world files, including drafts that have not been saved yet. Clicking one, or `world <index|name>`, switches to it. Edits in other worlds stay in memory; switching does not prompt to save.
- [x] The first visit to a world parses it from disk; later visits reuse the in-memory copy. Unrelated files on disk are left untouched.
- [x] `save` writes only the current world. `saveall` writes every dirty world (and registers new Scene compiles).
- [x] Opening a project with no marked world files is refused with a clear message.

## Definition of done (epic)

**SmashingEditor MVP:** open a game's world project → place, move, delete objects → save → the game builds and runs with the new layout, with no reference from the game to any SmashingEditor assembly. Byte-identical reopen, and the same Core round-trip passing in an AOT-published AotProbe (gated in [Epic E10](./10-aot-publishing.md)).
