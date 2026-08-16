# Epic E9 — Asset import & content registration

**Priority:** Should  
**Depends on:** E8 (preview), E7 (File / Object menus and native dialogs), E4 (atomic write discipline)  
**Outcome:** **Object → Import Mesh…** (and a matching sprite import) brings an asset into the world, into the game's asset folder, and into its `Content.mgcb`, so the placed object renders both in the editor and in the running game. Overlay commands remain as fallback.  
**Tasks:** [../tasks/09-asset-import.md](../tasks/09-asset-import.md)

Design, file format details, and the safety rules for editing a content project: [../asset-pipeline-integration.md](../asset-pipeline-integration.md).

Registration is **opt-in per project**: a game that does not use MGCB skips it and every other part of import still works.

## User stories

### E9-US1 — Import an asset into the scene

**As a** level designer  
**I want** to pick a model or image file and have it appear in the world  
**So that** adding new content does not mean hand-editing files.

**Acceptance criteria**

- [x] **Object → Import Mesh…** (stub in E7) opens the same native file dialog as File → Open, or accepts a dropped file. Overlay command remains as fallback.
- [x] Extension classified as sprite or model from the profile's lists; unknown extensions refused with a message.
- [x] A new object is created with the derived asset name, placed in view, and selected.
- [x] The object previews from the source file immediately (E8).
- [x] Import is a single undoable-in-spirit step: a failure part-way leaves no scene object and no partial file.

---

### E9-US2 — Copy the asset into the game's asset folder

**As a** level designer  
**I want** files from outside the repo brought in  
**So that** the content build can actually find them.

**Acceptance criteria**

- [x] A file already under `assetRoot` is registered in place, never duplicated.
- [x] A file from elsewhere is copied into `assetRoot` (E10: no destination prompt).
- [x] An existing file at the destination is never overwritten silently.
- [x] Sibling files a model needs (`.bin`, textures referenced by an OBJ/MTL or glTF) are copied alongside it, or the author is told what is missing.

---

### E9-US3 — Register the asset in `Content.mgcb`

**As a** level designer  
**I want** the editor to add the pipeline entry  
**So that** the game builds the asset without me editing the content project.

**Acceptance criteria**

- [x] Entry appended with importer and processor from the documented default table, overridable per extension in the profile.
- [x] Everything else in the file is byte-identical afterwards, including global properties and comments.
- [x] Already-registered paths report as such; no duplicate `#begin` is ever written (MGCB fails the build on duplicates).
- [x] Write is atomic, then re-read and verified.
- [x] Unrecognised file structure is refused — import still adds and previews the object, only registration is skipped.
- [x] The lines to be added are shown for confirmation before the first write to a given content project.

---

### E9-US4 — Asset name matches what the game loads

**As a** level designer  
**I want** the `asset` string to be exactly what `Content.Load` expects  
**So that** the game finds the asset with no translation layer.

**Acceptance criteria**

- [x] Name is the path relative to `assetRoot`, forward slashes, extension dropped.
- [x] Convention documented in [../data-model.md](../data-model.md) and honoured by the reference consumer.
- [x] The world file stores that string unchanged; `asset` stays opaque to the format.

---

### E9-US5 — Build content on demand

**As a** level designer  
**I want** to run the content build from the editor  
**So that** the game is immediately runnable after an import.

**Acceptance criteria**

- [x] Explicit command only; never triggered automatically by an import.
- [x] Runs the game's content build as a child process and streams its output into the editor log.
- [x] Missing tool manifest or SDK is reported as such, not as an opaque failure.
- [x] Editor stays responsive while it runs, and a failed build changes nothing in the scene.

## Definition of done (epic)

Importing a model into a game with a configured profile produces: the file in the asset folder, one new `Content.mgcb` entry, a placed object previewing its real geometry, and a game that renders the same object after a content build — with the content project otherwise untouched.
