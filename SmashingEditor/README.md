# SmashingEditor

A standalone scene editor for MonoGame-style projects. Authors place 2D and 3D objects and save the layout back into a game's own C# world file. JSON remains an interchange export.

This folder is self-contained and can be moved to its own repository. Nothing here references a game project.

Product specs live in [`../specs/smashing-editor/`](../specs/smashing-editor/README.md).

## Status

| Epic | State |
|------|-------|
| E1 — Core library & standalone solution | Done |
| E2 — Editor shell & viewport | Done |
| E3 — Scene editing | Done |
| E4 — World code persistence | Done |
| E5 — 2.5D authoring conventions | Done |
| E6 — Asset strings & polish | Done (ImGui inspector; editor is JIT) |
| E7 — Editor chrome (menus) | Done |
| E8 — Real asset preview | Done |
| E9 — Asset import | Done |
| E10 — Asset browser | Done |
| E11 — Lighting & effects preview | Specced (after-MVP; animation deferred) |
| E12 — AOT publishing | Specced (Core AOT + JIT editor publish) |
| E13 — Authoring speed | Done |

The editor opens a game's `GameName.World` class library, lets you place and transform objects (including multi-select, duplicate, and rotate/scale gizmos), and writes only the `Settings` and `Objects` members back into the current world file. File / Edit / Object / View / Settings live on the top menu bar. **File → New** writes `editor.profile.json` and an empty `assets/` folder so sprites and glTF models can preview from **source files**. Opening an existing project without a profile still works (placeholders). Inspector, Assets, Worlds, and Objects are ImGui windows (dock or float); the editor itself is JIT. Preview is still a still — extra lights, custom shaders, and animation stay after-MVP.

## Requirements

- .NET 10 SDK
- MGCB, restored as a local tool: `dotnet tool restore`
- `clang` only if you publish **AotProbe** with Native AOT (Core smoke test), not for running the editor

## Projects

| Project | Purpose |
|---------|---------|
| `SmashingEditor.Core` | Scene model, JSON serialization, validation. BCL only — no MonoGame. |
| `SmashingEditor.WorldCode` | C# world file read/write. The only project that references Roslyn. |
| `SmashingEditor.Assets` | Project profile, asset path resolution, PNG/JPEG and glTF loaders, Content.mgcb append. MonoGame lives here; Core does not. |
| `SmashingEditor.App` | The editor itself: MonoGame DesktopGL window, viewport, camera, overlay. |
| `SmashingEditor.AotProbe` | Console harness proving Core works when published with Native AOT. |
| `SmashingEditor.SampleWorld` | Compiling sample world under `samples/world/`. |

Platform settings (`net10.0`, nullable, warnings-as-errors) are centralized in `Directory.Build.props`. Libraries keep AOT analyzers on; `SmashingEditor.App` opts out (`IsAotCompatible=false`) so it can host ImGui.NET.

## Commands

Run from this folder.

| Task | Command |
|------|---------|
| Restore content tooling (once) | `dotnet tool restore` |
| Build | `dotnet build SmashingEditor.sln` |
| Run the editor | `dotnet run --project SmashingEditor.App` |
| Capture one frame and exit | `dotnet run --project SmashingEditor.App -- --screenshot frame.png` |
| Capture a demo scene (mesh + sprite) | `dotnet run --project SmashingEditor.App -- --demo --screenshot frame.png` |
| World-file self-test | `dotnet run --project SmashingEditor.App -- --world-selftest` |
| Regenerate sample PNG/glTF | `dotnet run --project SmashingEditor.App -- --write-samples` |
| Round-trip a scene | `dotnet run --project SmashingEditor.AotProbe -- samples/empty.scene.json` |
| Regenerate blank sample | `dotnet run --project SmashingEditor.AotProbe -- --write-empty samples/empty.scene.json` |
| Publish editor (self-contained JIT) | `dotnet publish SmashingEditor.App -r linux-x64 -c Release --self-contained` |
| Publish Core AOT smoke | `dotnet publish SmashingEditor.AotProbe -r linux-x64 -c Release` |

The editor is **not** Native AOT. Self-contained publish ships the .NET runtime plus SDL and cimgui. Core serialization is still proven with AotProbe under `PublishAot`. Content is built with `mgcb.dll` via `dotnet exec` because the SDK's `dotnet mgcb` local-tool command is broken on .NET 10; `dotnet tool restore` still has to run once so that package is in the cache.

## Editor controls

| Input | Action |
|-------|--------|
| File | Open, Save, Save All, Save As, New, New World, Export JSON, Attach MGCB, Detach MGCB, Build Content, Quit. Save on an untitled session picks a project folder. Unsaved Open/New offers Save / Discard / Cancel |
| Edit | Undo, Redo, Cut, Copy, Paste, Duplicate, Select All, Delete |
| Object | Add Primitive (Cube / Sphere), Add Sprite, Import Mesh, Import Sprite. Drop a file onto the window to import |
| View | Free camera / scene preset, capture or replace camera preset, ground Y, show/hide Inspector, Assets, Worlds, and Objects |
| Settings | Grid size, orbit speed, load/clear asset manifest |
| Inspector | Kind, asset, position, rotation, scale, layer, visible, billboard, filter, tags. Floating by default; drag the title bar to dock. Close hides it; **View → Inspector** brings it back. Edits apply to every selected object |
| Assets | Folders and files under `assetRoot` (contents only). Docked to the bottom by default. Right-click to add / rename / delete; F2 or double-click to rename in place; Delete key removes the selected file or folder (with confirm). Drag onto a folder to move. Drag a file onto the 3D view to place it. Move and rename rewrite scene `asset` strings on every world. Import lands in the asset-root directory |
| Worlds | World files in the open project. Docked to the left by default. **New World** drafts another world file. Right-click to rename (in place) or delete; F2 / Delete match Assets. Click a row to switch (`*` means unsaved). Close hides it; **View → Worlds** brings it back |
| Objects | Objects in the current world, in list order. Docked under Worlds on first run. Click / Shift / Ctrl select; the eye toggles visibility; F2 or double-click renames the id. Close hides it; **View → Objects** brings it back |
| Left click | Select the nearest object (Shift adds, Ctrl toggles), or start a box select on empty ground |
| Left drag on empty ground | Box-select objects whose origin is inside the rectangle (Shift adds) |
| Left drag on RGB handles | Translate (W), rotate (E), or scale (R) the selection |
| `W` / `E` / `R` | Gizmo mode: translate / rotate / scale |
| `Tab` / `Shift+Tab` | Cycle selection forward / back (replaces the set) |
| Arrow keys | Nudge selection on world X/Z; `Shift` for 0.1 steps |
| `Ctrl+Up` / `Ctrl+Down` | Nudge selection on Y |
| `Ctrl+O` / `Ctrl+S` / `Ctrl+Shift+S` / `Ctrl+N` / `Ctrl+E` | open / save (Save As if untitled) / saveall / new / export |
| `Ctrl+Z` / `Ctrl+Y` / `Ctrl+Shift+Z` | undo / redo |
| `Ctrl+A` / `Ctrl+D` / `Ctrl+C` / `Ctrl+X` / `Ctrl+V` | select all / duplicate / copy / cut / paste |
| `[` / `]` | Previous / next world in the open project |
| `V` | Toggle free orbit and the scene camera preset |
| `G` / `Shift+G` / `Ctrl+G` | Snap selection Y to ground / +0.01 / +0.1 |
| `Delete` | Remove the selected objects, or the selected asset when the Assets panel is focused |
| Right mouse drag | Orbit around the camera target |
| Middle mouse drag | Pan the target across the view plane |
| Mouse wheel | Zoom (clamped to 1.5–150 units); ignored while the pointer is over ImGui |
| `Esc` | Quit unless ImGui wants the keyboard |

Orbit and pan are proportional to mouse displacement, so a given drag produces the same movement at any frame rate. All scene mutations go through `EditorSceneState`.

## AOT smoke test (Core only)

Serialization failures caused by trimming appear only in a published **game/AotProbe** binary, never under `dotnet run`. After any change to Core:

```bash
dotnet publish SmashingEditor.AotProbe -r linux-x64 -c Release
./SmashingEditor.AotProbe/bin/Release/net10.0/linux-x64/publish/SmashingEditor.AotProbe --selftest
./SmashingEditor.AotProbe/bin/Release/net10.0/linux-x64/publish/SmashingEditor.AotProbe samples/empty.scene.json
```

Both commands must print `PASS` and exit zero, and the publish log must contain no `IL2xxx`/`IL3xxx` warnings.

The self-test covers a populated scene round-trip (all transform, render, tag, and camera fields), lower-case `kind` strings, camelCase property names, optional asset manifests (object array and string array), and every rejected-input path: malformed JSON, unsupported version, duplicate ids, and zero scale.

The editor is JIT. A one-frame capture still proves content loading:

```bash
dotnet run --project SmashingEditor.App -- --screenshot /tmp/frame.png
```

That PNG is the grid without ImGui (screenshot mode skips the inspector so frames stay deterministic).

### Verified baseline (linux-x64, .NET 10)

| Measure | `AotProbe` (AOT) | `App` (JIT) |
|---------|-----------|-------|
| Role | Core JSON smoke | Editor + ImGui |
| Runtime | native binary | `dotnet run` / self-contained |

## Samples

| Path | Contents |
|------|----------|
| `samples/empty.scene.json` | Blank scene, generated by the serializer so it cannot drift from its output |
| `samples/world/` | Compiling `SmashingEditor.SampleWorld` class library: `DemoWorld.cs` (one mesh, one sprite) and `EmptyWorld.cs` |
| `samples/world/editor.profile.json` | Points `assetRoot` at `assets/` (not compiled) |
| `samples/world/assets/` | `props/crate` glTF cube and `decals/poster.png` (200×100, soft alpha edges) |

Open the sample project from this folder with **File → Open…** (`samples/world/SmashingEditor.SampleWorld.csproj`). The sidebar lists both worlds; click or `[` / `]` to switch. The crate and poster should preview; objects without a resolvable file stay as colored placeholders (magenta if an asset name is set but missing, original orange/cyan if unassigned).

Regenerate the sample art with `dotnet run --project SmashingEditor.App -- --write-samples`.

### Importing an asset

Save the world project first (`editor.profile.json` must exist). Then:

1. **Object → Import Mesh…** or **Import Sprite…** (or drop one file onto the window).
2. If the file is already under `assetRoot`, it is used in place. Otherwise it is copied into `assetRoot` itself (usually `assets/`). Companion files (glTF `.bin` and images, OBJ `.mtl` and maps) are copied with it. Existing files are never overwritten.
3. A new object is placed in view with `asset` set to the path relative to `assetRoot`, no extension (`props/crate`). Undo removes the object, not the files.
4. If a content project is attached (**File → Attach MGCB…**), the first write to that `Content.mgcb` asks for confirmation, then appends one `#begin` block. Unrecognised mgcb files skip registration and still place the object.
5. **File → Build Content…** runs MGCB on demand (`dotnet exec` of `mgcb.dll`, never `dotnet mgcb`). Import never starts a build.

The sample world has art but no content project until you attach one. **File → Attach MGCB…** writes `contentProject` into `editor.profile.json` (path relative to the profile). **Detach MGCB** clears it. The editor's own `SmashingEditor.App/Content/Content.mgcb` is not used.

`--world-selftest` covers classify/copy/companions, mgcb parse/append/idempotent, place+undo, and an MGCB child-process build when the tool is restored. A full SuperSmasher play-check waits on the consumer world project.

## Content

Editor assets are built by MGCB from `SmashingEditor.App/Content/Content.mgcb`. The only asset today is `EditorFont`, a 13px monospaced sprite font; the latest-action line draws it smaller in the bottom-left.

`Content/NotoSansMono-Regular.ttf` is Noto Sans Mono, redistributed under the SIL Open Font License 1.1 (`Content/NotoSansMono-LICENSE.txt`). It is committed rather than resolved from system fonts so the editor builds identically on any machine.

## Scene format

See [`../specs/smashing-editor/data-model.md`](../specs/smashing-editor/data-model.md). Consumers load files via `SceneSerializer.FromJson`, which validates before returning and throws `SceneFormatException` with a human-readable message on failure.

The `asset` field is an opaque string. Preview resolves it as `<assetRoot>/<asset>.<ext>` using `editor.profile.json` beside the world file. **File → New** writes that profile (`assetRoot`: `assets/`). Saving a world never depends on whether those files exist.

Sprite world size is `(textureWidth / pixelsPerUnit) * scale.X` by `(textureHeight / pixelsPerUnit) * scale.Y`. Default `pixelsPerUnit` is 100. See [`../specs/smashing-editor/data-model.md`](../specs/smashing-editor/data-model.md#sprite-sizing).

### Asset preview cache

Loaded textures and meshes are shared by resolved path, uploaded on the graphics thread (at most one per frame), and disposed when you open a different project. The cache is capped at **256 MB**; unused entries evict LRU. In-use assets are not evicted. Failures are reported once per asset in the status line.

glTF is Y-up, matching MonoGame. If a Z-up export lies on its side, set the object's rotation (typically X = −90). The HUD shows `axis glTF Y-up` on a selected loaded mesh.

### Asset manifest (optional)

The editor can list asset ids from a JSON file the *game* ships. Load it with **Settings → Load Manifest…**. Nothing under `SmashingEditor/` is a game manifest.

Either shape is accepted; `label` is display-only and defaults to `id` when omitted:

```json
[
  { "id": "props/crate", "label": "Crate" },
  { "id": "decals/poster" }
]
```

```json
[ "props/crate", "decals/poster" ]
```

Click a row in the right-hand list to set `asset` on the current selection. A missing or malformed file prints a warning and leaves editing usable; a failed reload keeps the previous list.

Preferences (grid size, orbit speed, last opened folder, Inspector/Assets/Worlds visibility) live in `editor.settings.json` under the user application-data directory (`~/.config/SmashingEditor/` on Linux). Dock layout is `imgui.ini` beside that file. Missing or corrupt settings fall back to defaults. Screenshot mode does not read or write those files.

## Working on this code

Read [`../specs/smashing-editor/aot-constraints.md`](../specs/smashing-editor/aot-constraints.md) first. Core serialization goes through the source-generated `SceneJsonContext`. The editor may use native libraries (cimgui); games and Core may not.

Note that `TreatWarningsAsErrors` also promotes NuGet audit warnings, so restore requires network access on first build.
