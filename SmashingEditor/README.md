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
| E11 — Lighting & effects preview | Done (authored lights, shadow maps, custom effect paths; animation deferred) |
| E12 — AOT publishing | Done (Core AOT + JIT editor publish) |
| E13 — Authoring speed | Done |

The editor opens a game's `GameName.World` class library, lets you place and transform objects (including multi-select, duplicate, and rotate/scale gizmos), and writes only the `Settings` and `Objects` members back into the current world file. File / Edit / Object / View / Settings live on the top menu bar. **File → New** writes `editor.profile.json` and `assets/` (copying `Library/`, including `effects/diffuse.fx`) so sprites, glTF, OBJ models, and the built-in diffuse shader can preview from **source files**. Opening an existing project without a profile still works (placeholders). Inspector, Assets, Worlds, and Objects are ImGui windows (dock or float); the editor itself is JIT. Authored lights (with shadow maps so occluders darken receivers) and custom `.mgfxo` effects preview in the viewport; animation stays deferred.

## Requirements

- .NET 10 SDK
- MGCB, restored as a local tool: `dotnet tool restore`
- `clang` only if you publish **AotProbe** with Native AOT (Core smoke test), not for running the editor

## Projects

| Project | Purpose |
|---------|---------|
| `SmashingEditor.Core` | Scene model, JSON serialization, validation. BCL only — no MonoGame. |
| `SmashingEditor.World` | Shared world types (`WorldObject`, `MeshComponent`, `LightComponent`, …). No MonoGame. Game world projects reference the compiled DLL. |
| `SmashingEditor.World.Runtime` | MonoGame playback (spawns, lights, shadows, renderer). The game client references this DLL. |
| `SmashingEditor.WorldCode` | C# world file read/write. The only project that references Roslyn. |
| `SmashingEditor.Assets` | Project profile, asset path resolution, PNG/JPEG, glTF, and OBJ loaders, Content.mgcb append. MonoGame lives here; Core does not. |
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
| Publish editor (self-contained JIT) | `dotnet publish SmashingEditor.App -r linux-x64 -c Release --self-contained` (or `-r win-x64`) |
| Publish Core AOT smoke | `dotnet publish SmashingEditor.AotProbe -r linux-x64 -c Release` |

The editor is **not** Native AOT (`PublishAot` is false on App). Self-contained publish ships the .NET runtime plus SDL, OpenAL, and cimgui beside the executable. Copy that folder to another machine — no extra native installs. Core serialization is proven with AotProbe under `PublishAot`. Native AOT cannot cross-compile, so AotProbe `win-x64` must be published on Windows; the editor JIT publish can target `win-x64` from Linux but that binary still has to be run on Windows. Content is built with `mgcb.dll` via `dotnet exec` because the SDK's `dotnet mgcb` local-tool command is broken on .NET 10; `dotnet tool restore` still has to run once so that package is in the cache.

CI publishes both RIDs on matching runners and uploads the folders as artifacts (`.github/workflows/smashing-editor.yml`).

## Editor controls

| Input | Action |
|-------|--------|
| File | Open, Save, Save All, Save As, New, New World, Export JSON, Attach MGCB, Detach MGCB, Build Content, Quit. Save on an untitled session picks a project folder. Unsaved Open/New/Quit (and closing the window) offers Save / Discard / Cancel |
| Edit | Undo, Redo, Cut, Copy, Paste, Duplicate, Select All, Delete, Translate (`W`) / Rotate (`E`) / Scale (`R`) gizmos |
| Object | Add Primitive (Cube / Sphere), Add Sprite, Add Camera, Add Light (Directional / Point / Spot), Parent, Unparent, Import Mesh, Import Sprite. Drop a file onto the window to import |
| View | Free camera / Main Camera (`V`), extra cameras, capture view to the looked-through camera, ground Y, show/hide Inspector, Assets, Worlds, and Objects |
| Settings | Grid size, orbit speed, render lights, shadow resolution, shadow strength, load/clear asset manifest |
| Inspector | Identity (parent, tags, **Active**) then Unity-style foldouts: **Transform** on every object (not a component), plus each entry in the object's component list (**Mesh** *or* **Primitive Mesh** / **Sprite** / **Light** / **Camera** / **Collider** / **Collider 2D**). Objects have no type — a mesh and a light can share one object. Component checkboxes are **enabled** on the shared `Component` base, not object visibility. Right-click a component header → **Remove Component** (Transform cannot be removed; Main Camera cannot lose Camera). A mesh object shows **Primitive Mesh** (cube/sphere, layer, effect) when `asset` is empty, or **Mesh** (asset, layer, effect) when a model is assigned — never both. **Add Component** at the bottom is a searchable dropdown. Sprites have billboard and filter; lights have colour/intensity/range/cone and shadows; cameras have FOV and Main; colliders have type/center/size or radius, **Is Trigger**, and **Edit** (viewport gizmo moves that volume; rotate does nothing). Enabled colliders draw as green wires in the 3D view. Effect params are one control per uniform. Assigning a `.fx` compiles a sibling `.mgfxo` in the background (MGCB; Wine on Linux) and registers it in the attached content project. A full-screen **Compiling shaders...** overlay blocks the viewport until that finishes; the status line reports compile or GPU *failure* only. Floating by default; drag the title bar to dock. Close hides it; **View → Inspector** brings it back. Edits apply to every selected object |
| Assets | Folders and files under `assetRoot` (contents only). Docked to the bottom by default. Right-click to add / rename / delete; F2 or double-click to rename in place; Delete key removes the selected file or folder (with confirm). Drag onto a folder to move. Drag a mesh/sprite onto the 3D view to place it; drag a `.mgfxo` / `.fx` onto the view to set Effect on the selection. Move and rename rewrite scene `asset` strings on every world. Import lands in the asset-root directory |
| Worlds | World files in the open project. Docked to the left by default. **New World** drafts another world file. Right-click to rename (in place) or delete; F2 / Delete match Assets. Click a row to switch (`*` means unsaved). Close hides it; **View → Worlds** brings it back |
| Objects | Objects in the current world as a parent/child tree. Docked under Worlds on first run. Click / Shift / Ctrl select; drag onto a row to parent, onto **(scene)** to unparent; the eye toggles visibility; F2 or double-click renames the id. Close hides it; **View → Objects** brings it back |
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
| `V` | Toggle free orbit and the Main Camera |
| `G` / `Shift+G` / `Ctrl+G` | Snap selection Y to ground / +0.01 / +0.1 |
| `Delete` | Remove the selected objects, or the selected asset when the Assets panel is focused |
| Right mouse drag | Orbit around the camera target |
| Middle mouse drag | Pan the target across the view plane |
| Mouse wheel | Zoom (clamped to 1.5–150 units); ignored while the pointer is over ImGui |

Orbit and pan are proportional to mouse displacement, so a given drag produces the same movement at any frame rate. All scene mutations go through `EditorSceneState`.

## Publish smoke test

Run this after any Core change, and before closing an epic. Commands are from this folder. Expected result is in *italics*.

1. Publish AotProbe (Native AOT) and keep the log:
   ```bash
   dotnet publish SmashingEditor.AotProbe -r linux-x64 -c Release 2>&1 | tee /tmp/aotprobe.log
   bash scripts/assert-no-il-warnings.sh /tmp/aotprobe.log
   ```
   *Publish succeeds. The script exits 0 (no `warning IL2xxx` / `IL3xxx`).*
2. Round-trip Core in the native binary:
   ```bash
   ./SmashingEditor.AotProbe/bin/Release/net10.0/linux-x64/publish/SmashingEditor.AotProbe --selftest
   ./SmashingEditor.AotProbe/bin/Release/net10.0/linux-x64/publish/SmashingEditor.AotProbe samples/empty.scene.json
   ```
   *Both print `PASS` and exit 0.* `--selftest` covers a populated scene (transforms, render, tags, camera, lights, effect/maps), lower-case `kind`, camelCase names, manifests, and every refusal (malformed JSON, version, duplicate ids, zero scale).
3. Publish the editor (self-contained JIT) and copy the folder off the build tree:
   ```bash
   dotnet publish SmashingEditor.App -r linux-x64 -c Release --self-contained
   cp -a SmashingEditor.App/bin/Release/net10.0/linux-x64/publish /tmp/smashing-editor
   /tmp/smashing-editor/SmashingEditor.App --world-selftest
   ```
   *`--world-selftest` prints `PASS`. It moves an object in `samples/world/DemoWorld.cs`, asserts exactly one line changed, and loads the crate glTF plus poster PNG.*
4. Confirm native libraries sit beside the executable (`libSDL2-2.0.so.0`, `libcimgui.so`, `libopenal.so` on Linux; `SDL2.dll`, `cimgui.dll`, `openal.dll` on Windows) and that `Content/EditorFont.xnb` is present.
5. Launch `/tmp/smashing-editor/SmashingEditor.App`, **File → Open…** `samples/world/SmashingEditor.SampleWorld.csproj`, confirm the crate and poster preview, move one object, **Save**, quit, reopen. `git diff` on the world file shows only that object's lines.
6. Optional frame capture (grid, no ImGui; proves content loading):
   ```bash
   /tmp/smashing-editor/SmashingEditor.App --demo --screenshot /tmp/frame.png
   ```

On Windows, use `-r win-x64` and `SmashingEditor.App.exe` / `SmashingEditor.AotProbe.exe`. AotProbe must be published on Windows.

### Verified baseline (.NET 10.0.110, 2026-08-16)

| Measure | `AotProbe` (AOT) | `App` (self-contained JIT) |
|---------|-----------|-------|
| Role | Core JSON smoke | Editor + ImGui |
| `linux-x64` folder | 9.2 MB (2.9 MB native binary) | 104 MB |
| `win-x64` folder | CI (cannot cross-compile AOT) | 101 MB (publish from Linux; run on Windows) |
| IL2xxx / IL3xxx | none | none (not trimmed) |
| Startup | `--selftest` < 0.1 s | `--demo --screenshot` ≈ 1.0 s (1280×720) |
| Natives beside exe | — | SDL, OpenAL, cimgui + .NET runtime |

## Samples

| Path | Contents |
|------|----------|
| `Library/` | Stock files copied into `assets/` on **File → New** (`effects/diffuse.fx`) |
| `samples/empty.scene.json` | Blank scene, generated by the serializer so it cannot drift from its output |
| `samples/world/` | Compiling `SmashingEditor.SampleWorld` class library: `DemoWorld.cs` (Main Camera, one mesh, one sprite, three lights) and `EmptyWorld.cs` (Main Camera only) |
| `samples/world/editor.profile.json` | Points `assetRoot` at `assets/` (not compiled) |
| `samples/world/assets/` | `props/crate` glTF cube, `decals/poster.png` (200×100, soft alpha edges), `effects/diffuse.fx` (copy of the Library shader), and `effects/tint.fx` (unlit tint sample; compile `.fx` to `.mgfxo` to preview) |

Open the sample project from this folder with **File → Open…** (`samples/world/SmashingEditor.SampleWorld.csproj`). The sidebar lists both worlds; click or `[` / `]` to switch. The crate and poster should preview; objects without a resolvable file stay as colored placeholders (magenta if an asset name is set but missing, white cube/sphere or cyan quad if unassigned).

Regenerate the sample art with `dotnet run --project SmashingEditor.App -- --write-samples`.

### Importing an asset

Save the world project first (`editor.profile.json` must exist). Then:

1. **Object → Import Mesh…** (`.gltf`, `.glb`, `.obj`) or **Import Sprite…** (or drop one file onto the window). MagicaVoxel: export **obj** (keep the `.mtl` and palette `.png` beside it).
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

glTF and OBJ are Y-up, matching MonoGame. If a Z-up MagicaVoxel or DCC export lies on its side, set the object's rotation (typically X = −90). The HUD shows `axis glTF Y-up` on a selected loaded mesh.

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

Preferences (grid size, orbit speed, last opened folder, Inspector/Assets/Worlds/Objects visibility, shadow resolution and strength) live in `editor.settings.json` under the user application-data directory (`~/.config/SmashingEditor/` on Linux). Dock layout is `imgui.ini` beside that file. Missing or corrupt settings fall back to defaults. Screenshot mode does not read or write those files.

### Lighting and custom effects

Authored lights are scene objects with a light component and the same gizmos as meshes (see [`../specs/smashing-editor/lighting-and-effects-preview.md`](../specs/smashing-editor/lighting-and-effects-preview.md)). **Object → Add Light** places directional / point / spot. Meshes sample a **shared shadow atlas** (`Content/Lighting.xnb`) so a cube behind another cube is dark; a 4th packed lamp still occludes from that same map. Point lights store six 90° faces in a 4×2 block. **Settings → Render lights** turns that preview off (unlit meshes). The ground stays a grid. Rebuild the effect with `scripts/compile-editor-effects.sh` (Wine + MGCB). Missing `Lighting.xnb` falls back to packing three lights into `BasicEffect` with no shadows. New projects copy `Library/` into `assets/` (today `effects/diffuse.fx`, lit, tintable, and sampling the same atlas); assign `effects/diffuse` on a mesh to use it. **Settings → Shadow resolution** (1024–8192) is the GPU atlas; **Shadow strength** scales every lamp. Each light has Unity-style **Shadow Type** (None / Hard / Soft), color, strength, tile resolution, bias, and near plane. Cubemap faces are `tile / 4`. A game Runtime draws that atlas when `effects/shadow_depth` is in Content; without it, `ShadowStrength` stays 0 so unbound samplers do not darken the mesh. Drag a `.mgfxo` (or `.fx`) onto the viewport to set `Effect` on the selection. World `.fx` compiles to a sibling `.mgfxo` off the draw thread when MGCB/Wine is available (headless Wine env, 25s timeout). A **Compiling shaders...** overlay blocks the viewport until that finishes; a failed compile or load is one status line. Extra maps bind by parameter name (`MaskTexture` is the convention).

## Working on this code

Read [`../specs/smashing-editor/aot-constraints.md`](../specs/smashing-editor/aot-constraints.md) first. Core serialization goes through the source-generated `SceneJsonContext`. The editor may use native libraries (cimgui); games and Core may not.

Note that `TreatWarningsAsErrors` also promotes NuGet audit warnings, so restore requires network access on first build.
