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
| E6–E7 | Not started |

The editor opens a game's `GameName.World` class library, lets you place and move placeholders, and writes only the `Settings` and `Objects` members back into the current world file. File picking is the command line (`open <path>`) so it stays AOT-safe.

## Requirements

- .NET 10 SDK
- `clang` (required by Native AOT on Linux)
- MGCB, restored as a local tool: `dotnet tool restore`

## Projects

| Project | Purpose |
|---------|---------|
| `SmashingEditor.Core` | Scene model, JSON serialization, validation. BCL only — no MonoGame. |
| `SmashingEditor.WorldCode` | C# world file read/write. The only project that references Roslyn. |
| `SmashingEditor.App` | The editor itself: MonoGame DesktopGL window, viewport, camera, overlay. |
| `SmashingEditor.AotProbe` | Console harness proving Core works when published with Native AOT. |
| `SmashingEditor.SampleWorld` | Compiling sample world under `samples/world/`. |

Platform settings (`net10.0`, nullable, AOT analyzers, warnings-as-errors) are centralized in `Directory.Build.props`, so individual projects do not declare a target framework.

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
| Round-trip a scene | `dotnet run --project SmashingEditor.AotProbe -- samples/empty.scene.json` |
| Regenerate blank sample | `dotnet run --project SmashingEditor.AotProbe -- --write-empty samples/empty.scene.json` |
| Publish Native AOT | `dotnet publish SmashingEditor.App -r linux-x64 -c Release` |

Native AOT **cannot cross-compile**: publish `win-x64` on Windows and `linux-x64` on Linux. Content is built with `mgcb.dll` via `dotnet exec` because the SDK's `dotnet mgcb` local-tool command is broken on .NET 10; `dotnet tool restore` still has to run once so that package is in the cache.

## Editor controls

| Input | Action |
|-------|--------|
| `1` / `2` | Place a mesh cube / sprite quad on the ground under the cursor |
| Left click | Select the nearest object under the cursor, or clear selection if the click hits nothing |
| Left drag on RGB arrows | Move the selection along that world axis |
| `Tab` / `Shift+Tab` | Cycle selection forward / back |
| Arrow keys | Nudge selection on world X/Z; `Shift` for 0.1 steps |
| `Ctrl+Up` / `Ctrl+Down` | Nudge selection on Y |
| `Enter` or `/` | Open the command line |
| `open <path>` / `open! <path>` | Open a world file or a `.csproj` (`!` discards unsaved changes) |
| `save` / `saveall` / `saveas <folder or .cs>` | Write the current world, every dirty world, or scaffold a new class library |
| `new <folder or .csproj> [Namespace]` | Scaffold a class library: csproj, types file, first world |
| `newworld <Name>` | Add another world in memory; the `.cs` file and csproj entry are written on save |
| `world <index or name>` / `worlds` | Switch worlds (edits stay in memory), or list them |
| `export <path.scene.json>` | One-way JSON interchange export |
| `pos x y z` | Set the selection's position |
| `layer <n>` | Set the selection's render layer |
| `billboard` | Toggle Y-axis billboard on a sprite |
| `ground <y>` | Set the scene ground plane |
| `camerapreset` / `camerapreset!` | Capture the current view as `settings.camera` (`!` replaces) |
| `Ctrl+O` / `Ctrl+S` / `Ctrl+Shift+S` / `Ctrl+N` / `Ctrl+E` | open / save / saveall / new / export |
| `[` / `]` | Previous / next world in the open project |
| `V` | Toggle free orbit and the scene camera preset |
| `G` / `Shift+G` / `Ctrl+G` | Snap selection Y to ground / +0.01 / +0.1 |
| `Delete` | Remove the selected object |
| Right mouse drag | Orbit around the camera target |
| Middle mouse drag | Pan the target across the view plane |
| Mouse wheel | Zoom (clamped to 1.5–150 units) |
| `Esc` | Cancel the command line if it is open; otherwise quit |

Orbit and pan are proportional to mouse displacement, so a given drag produces the same movement at any frame rate. All scene mutations go through `EditorSceneState`.

## AOT smoke test

Serialization failures caused by trimming appear only in a published binary, never under `dotnet run`. After any change to Core or its dependencies:

```bash
dotnet publish SmashingEditor.AotProbe -r linux-x64 -c Release
./SmashingEditor.AotProbe/bin/Release/net10.0/linux-x64/publish/SmashingEditor.AotProbe --selftest
./SmashingEditor.AotProbe/bin/Release/net10.0/linux-x64/publish/SmashingEditor.AotProbe samples/empty.scene.json
```

Both commands must print `PASS` and exit zero, and the publish log must contain no `IL2xxx`/`IL3xxx` warnings.

The self-test covers a populated scene round-trip (all transform, render, tag, and camera fields), lower-case `kind` strings, camelCase property names, and every rejected-input path: malformed JSON, unsupported version, duplicate ids, and zero scale.

The editor needs the same treatment, because content loading is what breaks under AOT:

```bash
dotnet publish SmashingEditor.App -r linux-x64 -c Release
./SmashingEditor.App/bin/Release/net10.0/linux-x64/publish/SmashingEditor.App --screenshot /tmp/frame.png
```

The binary must exit zero and write a PNG showing the grid and overlay text. A published editor that fails to load `EditorFont` throws `NotSupportedException` naming a content reader — register it in `EditorGame.RegisterContentTypeReaders`, as documented in [`aot-constraints.md`](../specs/smashing-editor/aot-constraints.md).

`MonoGame.Framework` reports one expected `IL2104` warning per publish. That is the only accepted IL warning; see the same document for why.

### Verified baseline (linux-x64, .NET 10.0.110)

| Measure | `AotProbe` | `App` |
|---------|-----------|-------|
| Published binary size | 2.9 MB | 4.6 MB |
| Runtime | ~3 ms self-test | window opens, frame captured |
| Publish warnings | 0 | 1 expected (`IL2104`, MonoGame) |

## Samples

| Path | Contents |
|------|----------|
| `samples/empty.scene.json` | Blank scene, generated by the serializer so it cannot drift from its output |
| `samples/world/` | Compiling `SmashingEditor.SampleWorld` class library: `DemoWorld.cs` (one mesh, one sprite) and `EmptyWorld.cs` |

Open the sample project from this folder with `open samples/world/SmashingEditor.SampleWorld.csproj`. The sidebar lists both worlds; click or `[` / `]` to switch.

## Content

Editor assets are built by MGCB from `SmashingEditor.App/Content/Content.mgcb`. The only asset today is `EditorFont`, a 13px monospaced sprite font used by the status overlay.

`Content/NotoSansMono-Regular.ttf` is Noto Sans Mono, redistributed under the SIL Open Font License 1.1 (`Content/NotoSansMono-LICENSE.txt`). It is committed rather than resolved from system fonts so the editor builds identically on any machine.

## Scene format

See [`../specs/smashing-editor/data-model.md`](../specs/smashing-editor/data-model.md). Consumers load files via `SceneSerializer.FromJson`, which validates before returning and throws `SceneFormatException` with a human-readable message on failure.

The `asset` field is an opaque string. SmashingEditor never loads game content; each consumer maps asset strings to its own content system.

## Working on this code

Read [`../specs/smashing-editor/aot-constraints.md`](../specs/smashing-editor/aot-constraints.md) first. In short: all serialization goes through the source-generated `SceneJsonContext`, and reflection-based `JsonSerializer` overloads, `XmlSerializer`, `Reflection.Emit`, and dynamic type loading are not permitted.

Note that `TreatWarningsAsErrors` also promotes NuGet audit warnings, so restore requires network access on first build.
