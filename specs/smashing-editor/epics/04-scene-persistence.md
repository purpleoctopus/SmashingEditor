# Epic E4 — World code persistence

**Priority:** MVP  
**Depends on:** E1, E3  
**Outcome:** Scenes are opened from and saved back into a C# world file in the game's own `GameName.World` project; SmashingEditor MVP is complete.  
**Tasks:** [../tasks/04-scene-persistence.md](../tasks/04-scene-persistence.md)

Format, accepted subset, and preservation rules: [../world-code-format.md](../world-code-format.md). Feasibility evidence: [../spikes/roslyn-aot.md](../spikes/roslyn-aot.md).

Roslyn is confined to `SmashingEditor.WorldCode`. `SmashingEditor.Core` keeps zero dependencies so consumers stay unaffected.

## User stories

### E4-US1 — Open a world file

**As a** level designer  
**I want** to open a `.cs` world file from a game project  
**So that** I can see and edit the world that game actually compiles.

**Acceptance criteria**

- [ ] Open (e.g. `Ctrl+O`) accepts any path the user chooses.
- [ ] `Settings` and `Objects` are parsed into `SceneData`; objects appear at their stored transforms.
- [ ] Type names (object type, kind enum, settings type) are taken from the opened file, not hardcoded.
- [ ] Confirm before discarding unsaved changes.
- [ ] File picking works in an AOT build: SDL-provided dialog, thin P/Invoke wrapper, or typed-path fallback — no reflection-heavy UI toolkit (see [../aot-constraints.md](../aot-constraints.md)).

---

### E4-US2 — Save edits back into the file

**As a** level designer  
**I want** save to update the world file in place  
**So that** the game compiles my changes with no export step.

**Acceptance criteria**

- [ ] Save (e.g. `Ctrl+S`) rewrites only the `Settings` and `Objects` members.
- [ ] Everything else in the file is byte-identical afterwards, including usings, other members, and comments.
- [ ] Unchanged entries are not re-serialized; new entries match sibling indentation.
- [ ] Write is atomic (temp file, then move) — a crash mid-save cannot truncate the author's source file.
- [ ] Dirty flag clears only after a successful write.

---

### E4-US3 — Create a new world

**As a** level designer  
**I want** to create a world file from scratch  
**So that** I can start a new area without hand-writing boilerplate.

**Acceptance criteria**

- [ ] New world prompts for a target path and namespace.
- [ ] Editor writes a world file carrying the `// <smashing-editor world="1">` marker.
- [ ] A types file is scaffolded alongside it if one is not already present, and is never touched again.
- [ ] Prompt if unsaved changes exist.

---

### E4-US4 — Refuse files that cannot round-trip

**As a** level designer  
**I want** a clear refusal when a world file contains real code  
**So that** the editor never silently drops or corrupts my work.

**Acceptance criteria**

- [ ] A computed position, loop, constant, or method call in the edited members fails the open.
- [ ] The message names the file, the line, and the construct that was rejected.
- [ ] Nothing is loaded and nothing is written on refusal.
- [ ] A file whose format marker is newer than the editor supports is refused rather than guessed at.

---

### E4-US5 — Verify the write before trusting it

**As a** level designer  
**I want** the editor to prove its own output is correct  
**So that** a bug in code generation cannot quietly damage a source file.

**Acceptance criteria**

- [ ] `SceneValidator` runs before save; errors are listed and the write is blocked.
- [ ] After writing, the file is re-parsed and compared to the in-memory scene; a mismatch is reported as a save failure.
- [ ] The original file is left intact when a save fails for any reason.

---

### E4-US6 — Sample world in repo

**As a** developer  
**I want** a committed sample world  
**So that** the format is documented by something that compiles.

**Acceptance criteria**

- [ ] `SmashingEditor/samples/world/` holds a world file (1 mesh + 1 sprite) and its types file.
- [ ] The sample compiles as part of a check, so it cannot drift from the format the editor writes.
- [ ] Opening, saving, and reopening the sample leaves it byte-identical.

---

### E4-US7 — JSON export (Should, not MVP)

**As a** developer  
**I want** to export the current scene as `.scene.json`  
**So that** tooling, diffing, and games that prefer runtime data still have a path.

**Acceptance criteria**

- [ ] Export writes through Core's existing `SceneSerializer`.
- [ ] Export is explicitly a one-way convenience; the world file remains the source of truth.

## Definition of done (epic)

**SmashingEditor MVP:** open a game's world file → place, move, delete objects → save → the game builds and runs with the new layout, with no reference from the game to any SmashingEditor assembly. Byte-identical reopen, and the same round-trip passing in an AOT-published binary (gated in [Epic E7](./07-aot-publishing.md)).
