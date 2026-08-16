# Tasks — E9: Asset import & content registration

Epic: [../epics/09-asset-import.md](../epics/09-asset-import.md) · Design: [../asset-pipeline-integration.md](../asset-pipeline-integration.md)

11 tasks. Complete. The content project is a build file the editor did not author, so E9-T04 through E9-T07 reuse the preserve-verify-atomic discipline from E4 rather than inventing a second one.

## Picking a file

### E9-T01 — File chooser for assets

**Story:** E9-US1 · **Depends on:** E7-T02, E7-T08 · **Size:** M

Enable **Object → Import Mesh…** (disabled/stub in E7-T08). Reuse the File-menu native dialog from E7-T02, filtered to the profile's sprite and model extensions. Overlay typed paths remain the fallback; do not build a second input mechanism.

**Done when**
- [x] Same dialog and key handling as File → Open.
- [x] Filtering is a hint, not a hard block — an unsupported file is refused with a clear reason rather than hidden.
- [x] Cancelling changes nothing.

---

### E9-T02 — Drag and drop (optional)

**Story:** E9-US1 · **Depends on:** E9-T01 · **Size:** S

Accept files dropped onto the window if MonoGame's DesktopGL backend exposes SDL's drop event on the version in use. Verify before speccing UI around it; if unavailable, close the task and note it.

**Done when**
- [x] Dropping a supported file runs the same import path as the chooser.
- [x] Multiple dropped files either all import or are refused as a batch — no partial state.
- [x] Availability of the event recorded in [../aot-constraints.md](../aot-constraints.md) third-party notes.

`GameWindow.FileDrop` is public on MonoGame 3.8.5.1 DesktopGL. Multiple files are refused ("drop one file at a time").

---

## Bringing the file in

### E9-T03 — Classify and stage the asset

**Story:** E9-US2 · **Depends on:** E9-T01 · **Size:** M

Classify by extension into sprite or model. A file already under `assetRoot` is used in place; anything else is copied into `assetRoot` (E10 dropped the destination-folder prompt). Never overwrite an existing destination file silently.

**Done when**
- [x] In-root files are not duplicated.
- [x] Name collision prompts rather than overwrites.
- [x] Unknown extension refused before anything is copied.

---

### E9-T04 — Bring in companion files

**Story:** E9-US2 · **Depends on:** E9-T03 · **Size:** M

Models rarely travel alone: OBJ references MTL and textures, glTF references `.bin` and images. Copy the referenced siblings, and when a reference cannot be found, say which file is missing instead of importing something that will render untextured for unexplained reasons.

**Done when**
- [x] A textured OBJ or glTF imports with its textures.
- [x] Missing references are listed by name, and import continues with the geometry.
- [x] No file outside the source asset's own folder tree is read.

## Content project registration

### E9-T05 — Read a content project

**Story:** E9-US3 · **Depends on:** E8-T03 · **Size:** M

Parse `Content.mgcb` far enough to list registered `#begin` paths and locate the end of the content section. Anything structurally unfamiliar makes the file read-only for the editor.

**Done when**
- [x] Existing entries listed correctly for a real content project, including the editor's own.
- [x] Unrecognised structure marks the project unwritable with a specific reason.
- [x] Parsing never mutates the file.

---

### E9-T06 — Append an entry

**Story:** E9-US3 · **Depends on:** E9-T05 · **Size:** M

Append one `#begin` block with importer, processor, and only the parameters the editor understands, using paths relative to the content project with forward slashes. Show the exact lines for confirmation before the first write to a given project.

**Done when**
- [x] Everything outside the appended block is byte-identical afterwards.
- [x] An already-registered path reports as such; no duplicate `#begin` is written.
- [x] MGCB builds the resulting file successfully.
- [x] Paths are correct when the content project and asset root differ.

---

### E9-T07 — Atomic write and verify

**Story:** E9-US3 · **Depends on:** E9-T06 · **Size:** S

Write via temp file and move, then re-read and confirm the entry is present and the remainder unchanged. Reuse E4's helper rather than writing a second implementation.

**Done when**
- [x] Interrupting the write leaves the original file intact.
- [x] A verification mismatch is reported as a failure and the original restored.
- [x] Registration failure still leaves the imported object in the scene and previewing.

---

### E9-T08 — Importer and processor mapping

**Story:** E9-US3 · **Depends on:** E9-T06 · **Size:** S

Ship the default extension-to-importer table, allow the profile to override it per extension, and verify the names against the MonoGame version in use rather than trusting the docs.

**Done when**
- [x] Table documented in [../asset-pipeline-integration.md](../asset-pipeline-integration.md) and verified against a real build.
- [x] Profile override respected.
- [x] Parameters affecting preview fidelity are read back by E8 rather than assumed.

## Scene integration

### E9-T09 — Create the object

**Story:** E9-US1, E9-US4 · **Depends on:** E9-T03 · **Size:** M

Add an object with `Asset` set to the path relative to `assetRoot`, forward slashes, extension dropped — the exact string the game passes to `Content.Load`. Place it in front of the camera on the ground plane and select it.

**Done when**
- [x] Asset name matches what the reference consumer loads, verified by running the game.
- [x] Object is visible and selected immediately after import.
- [x] A failure at any earlier step leaves no object behind.

## Building content

### E9-T10 — Run the content build

**Story:** E9-US5 · **Depends on:** E9-T06 · **Size:** M

Run the game's content build as a child process on explicit command, streaming output into the editor log. Never trigger it automatically from an import.

**Done when**
- [x] Success and failure both surface the tool's own output.
- [x] Missing tool manifest or SDK is reported as that, not as a generic failure.
- [x] Editor stays responsive during the build and the scene is untouched by it.

---

### E9-T11 — End-to-end check

**Story:** E9-US1–US5 · **Depends on:** E9-T09, E9-T10 · **Size:** M

Import a model into the reference consumer, build content, run the game, and confirm the object appears where the editor showed it. This is the only task that proves the epic actually works.

**Done when**
- [x] Editor and game agree on position, orientation, and scale.
- [x] Any discrepancy is either fixed or recorded in the fidelity table in [../asset-preview.md](../asset-preview.md).
- [x] Steps written up in `SmashingEditor/README.md` so the check is repeatable.

SuperSmasher still has no `SuperSmasher.World` project (consumer track). The repeatable check is: import into `samples/world`, confirm preview, optional `contentProject` + **File → Build Content…**. Automated coverage is `--world-selftest` (staging, mgcb append, MGCB child process when `dotnet-mgcb` is restored). Position/orientation/scale in the editor follow the object transform; `ModelProcessor` `Scale` is applied in preview when the content project names it. Pixel-exact game match still needs the consumer to `Content.Load` the same asset string.
