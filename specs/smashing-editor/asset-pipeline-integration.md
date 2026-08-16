# Asset import & content pipeline integration

How a **Load model** (or **Load sprite**) command brings a new asset into a world *and* into the game's content build, so the object the author places actually renders when the game runs.

Scheduled as [Epic E9](./epics/09-asset-import.md) (**implemented**). Rendering the result is [E8](./epics/08-asset-preview.md) — see [asset-preview.md](./asset-preview.md).

## Why this is feasible

`Content.mgcb` is a line-based text file, not a binary or XML project format. Registering an asset means appending a block:

```
#begin models/crate.gltf
/importer:OpenAssetImporter
/processor:ModelProcessor
/processorParam:DefaultEffect=BasicEffect
/processorParam:Scale=1
/build:models/crate.gltf
```

So the editor needs no MGCB API, no MSBuild, and no code generation — just careful text editing, which is the same discipline already established for writing C# world files. **Running** the content build is a separate, optional convenience (`dotnet mgcb` as a child process); the editor never needs it for its own preview, because preview reads source assets directly.

## Import flow

1. **Choose a file.** Shares the File-menu native dialog from [E7](./epics/07-editor-ui.md) (**Object → Import Mesh…** / **Import Sprite…**). An ImGui path prompt is the fallback if no OS dialog is available. Drag-and-drop onto the window uses MonoGame 3.8.5.1 `GameWindow.FileDrop`.
2. **Classify it** by extension into sprite or model, using the profile's extension lists. An unknown extension is refused with a message, never guessed at.
3. **Place it in the asset root.** A file already inside the configured `assetRoot` is registered where it lies. A file from outside is copied into `assetRoot` itself (E10). There is no destination-folder prompt. Copying is the default because a content project cannot build a file that lives outside the repo.
4. **Derive the asset name**: path relative to `assetRoot`, forward slashes, extension dropped — exactly what the game later passes to `Content.Load`. Documented in [data-model.md](./data-model.md).
5. **Register in the content project**, if the profile names one and the asset is not already registered.
6. **Add the object to the scene** with `Asset` set to that name, positioned in front of the camera and selected, so the author can immediately place it.
7. **Preview it** from the source file just imported (E8).

Steps 3, 5, and 6 are independently useful: a project that does not use MGCB skips 5 entirely and everything else still works.

## Writing into `Content.mgcb`

This is a build file the editor did not author, so it gets the same treatment as a game's source file:

- **Never reorder or reformat.** Existing entries, global properties, comments, and blank lines are preserved byte for byte; new blocks are appended to the content section.
- **Idempotent.** If a `#begin` for that path already exists, the editor reports it as already registered rather than appending a duplicate — duplicate entries make MGCB fail the build.
- **Atomic.** Write to a temp file and move, so an interrupted save cannot truncate the content project.
- **Verified.** Re-read the file after writing and confirm the entry parses and the rest is unchanged.
- **Refused when unfamiliar.** A file whose structure the editor does not recognise is left alone, with a message. Preview and scene editing continue to work; only registration is skipped.
- **Reviewable.** Show the exact lines to be added and let the author confirm before the first write to a given content project.

Paths inside the file are relative to the content project directory and use forward slashes, independent of host OS.

### Importer and processor defaults

The editor ships a default mapping and the profile may override it per extension. These names must be verified against the MonoGame version in use rather than trusted from this document, since pipeline tooling renames importers between versions:

| Extension | Importer | Processor |
|---|---|---|
| `.png`, `.jpg`, `.jpeg` | `TextureImporter` | `TextureProcessor` |
| `.gltf`, `.glb`, `.obj`, `.fbx` | `OpenAssetImporter` | `ModelProcessor` |
| anything else | — | Refused |

Verified against MonoGame 3.8.5.1 (`dotnet-mgcb`). Models also write `/processorParam:DefaultEffect=BasicEffect` and `/processorParam:Scale=1`. The profile may override importer/processor per extension via `pipeline`. Preview reads `Scale` back from the content project when `contentProject` is set ([asset-preview.md](./asset-preview.md)).

## Optionally building content

A **Build content** command (**File → Build Content…**) runs the game's content build as a child process and streams the result into the editor's log. Useful for authors who want the game to be immediately runnable after an import.

- Explicit user action only. Never triggered automatically by an import: it is slow, and silently invoking a build is a surprising thing for an editor to do.
- Requires the game repo to have `dotnet-mgcb` in a tool manifest and an SDK installed. Absent either, the command reports what is missing instead of failing obscurely.
- The SDK local-tool command `dotnet mgcb` is broken on .NET 10; the editor runs `dotnet exec …/dotnet-mgcb/3.8.5.1/tools/net8.0/any/mgcb.dll` (same workaround as `Directory.Build.targets`). Output and intermediate directories named in the mgcb file are created if missing (`obj/.mgcontent` is not created by MGCB itself).
- `Process.Start` has no AOT implications; the child process is unrelated to the editor's own publish settings.
- Failure is reported with the tool's own output. The editor does not interpret MGCB errors.

## What this does not change

The editor still references no game assembly, compiles no game code, and works with no profile at all. Content-pipeline integration is **opt-in per project, configured by path**, which is what keeps it compatible with the independence principles in the [README](./README.md): the coupling is to a file format, not to one game.
