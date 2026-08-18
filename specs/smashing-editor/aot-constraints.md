# .NET 10 & Native AOT constraints

All SmashingEditor projects target **`net10.0`**. **Native AOT applies to Core (and to games that consume it), not to the editor executable.** This document is the single reference for what AOT forbids, where it still applies, and how the editor is allowed to differ.

## Split: editor JIT, Core/game AOT

| Project | Publish | Why |
|---------|---------|-----|
| `SmashingEditor.Core` | `IsAotCompatible` — consumers may `PublishAot` | Scene JSON must load in an AOT game |
| `SmashingEditor.WorldCode` | `IsAotCompatible` (syntax APIs only) | Kept clean so it could move; the editor hosts it under JIT |
| `SmashingEditor.AotProbe` | `PublishAot` | Smoke-tests Core serialization in a native binary |
| `SmashingEditor.App` | **JIT** (self-contained publish, no `PublishAot`) | ImGui.NET + native cimgui, content readers, and tool UX are not worth an AOT fight |
| `SuperSmasher.Client` (and other games) | `PublishAot` | Players get a native binary; authors already have an SDK |

The editor is a designer tool. It may require a .NET runtime (or a self-contained JIT publish that ships the runtime beside native SDL/cimgui). Games stay Native AOT. See [Epic E12](./epics/12-aot-publishing.md).

## Why Core AOT still matters

Native AOT implies full trimming and removes the JIT. Anything resolved by reflection at runtime can be trimmed away and fail *only in the published game* — never in `dotnet run`. Core is referenced (optionally) by those games, so its JSON surface stays source-generated and warning-free.

## Project settings

**Libraries that games may reference** (`SmashingEditor.Core`):

```xml
<PropertyGroup>
  <TargetFramework>net10.0</TargetFramework>
  <IsAotCompatible>true</IsAotCompatible>
  <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
</PropertyGroup>
```

`IsAotCompatible` turns on the trim, AOT, and single-file analyzers, so incompatible code fails at build time in the library that owns it.

**Editor** (`SmashingEditor.App`):

```xml
<PropertyGroup>
  <TargetFramework>net10.0</TargetFramework>
  <OutputType>WinExe</OutputType>
  <IsAotCompatible>false</IsAotCompatible>
  <PublishAot>false</PublishAot>
  <AllowUnsafeBlocks>true</AllowUnsafeBlocks>
  <InvariantGlobalization>true</InvariantGlobalization>
</PropertyGroup>
```

No `PublishAot`. Unsafe is required by the ImGui.NET vertex upload path.

**Game executables** (consumers such as `SuperSmasher.Client`):

```xml
<PropertyGroup>
  <TargetFramework>net10.0</TargetFramework>
  <OutputType>WinExe</OutputType>
  <PublishAot>true</PublishAot>
  <InvariantGlobalization>true</InvariantGlobalization>
  <StripSymbols>true</StripSymbols>
</PropertyGroup>
```

## Hard rules

| Forbidden | Use instead |
|-----------|-------------|
| Reflection-based `JsonSerializer` overloads | Source-generated `JsonSerializerContext` |
| `XmlSerializer` | `XDocument` / `XmlReader`, or a Content Pipeline reader |
| `System.Reflection.Emit`, dynamic code | Compile-time code, source generators |
| `Assembly.LoadFile`, plugin discovery | Statically referenced types |
| `Activator.CreateInstance(Type)` on scene types | Explicit `switch` over known kinds |
| MonoGame **WindowsDX** backend in **games** | **DesktopGL** (WindowsDX needs WinForms, which blocks trimming) |

## JSON serialization (affects Epic E1)

`SmashingEditor.Core` must expose serialization only through a source-generated context:

```csharp
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = true)]
[JsonSerializable(typeof(SceneData))]
internal sealed partial class SceneJsonContext : JsonSerializerContext;
```

Call sites pass the generated metadata explicitly:

```csharp
string json = JsonSerializer.Serialize(scene, SceneJsonContext.Default.SceneData);
SceneData? scene = JsonSerializer.Deserialize(json, SceneJsonContext.Default.SceneData);
```

Notes:

- Annotate enum members with `[JsonConverter(typeof(JsonStringEnumConverter<SceneObjectKind>))]` — the **generic** converter is AOT-safe; the non-generic one is not.
- Avoid `JsonSerializerOptions` instances built at runtime with reflection-based resolvers; configure everything through the attribute.
- `object`, `dynamic`, and open generic payloads are not allowed in the scene model.

## MonoGame content loading (affects games, and the editor's overlay font)

The editor is JIT, so missing content readers usually surface under `dotnet run`. Games still publish AOT, so the registration below remains mandatory for **consumers**. The editor keeps the same registration so a SpriteFont stamped by MGCB-on-.NET-8 loads on a .NET 10 runtime either way.

MonoGame mostly works under AOT, with one recurring failure: generic content readers get trimmed or cannot be resolved, and `Content.Load<T>` throws `NotSupportedException` at runtime.

**Confirmed in E2 on MonoGame 3.8.5.1 + .NET 10.** MonoGame pre-registers common generic readers keyed by the *runtime's* assembly-qualified type name, but MGCB itself runs on .NET 8 and stamps `System.Private.CoreLib, Version=8.0.0.0` into the `.xnb`. On a .NET 10 runtime the keys no longer match, so lookup falls through to `Type.GetType`, which AOT cannot satisfy. Loading a plain `SpriteFont` is enough to hit this.

The fix is to register the exact name from the content file before `Content.Load`:

```csharp
ContentTypeReaderManager.AddTypeCreator(
    "Microsoft.Xna.Framework.Content.ListReader`1[[System.Char, System.Private.CoreLib, Version=8.0.0.0, Culture=neutral, PublicKeyToken=7cec85d7bea7798e]]",
    () => new ListReader<char>());
```

The version in that string tracks the runtime MGCB executes on, not the app's target framework. When MonoGame's content tooling moves to a newer runtime the string changes; the thrown `NotSupportedException` prints the required value verbatim, so recovery is mechanical.

Mitigations:

- Register readers in the game/editor constructor via `ContentTypeReaderManager.AddTypeCreator(...)` for every type that fails, one at a time — the exception reports one missing reader per run.
- Prefer built-in content types (`Texture2D`, `SpriteFont`, `Model`) over custom serialized types.
- Never ship scene data through the Content Pipeline — scenes are plain JSON loaded with the source-generated context, which sidesteps the problem entirely.
- MGCB runs at build time as a separate tool, so it is unaffected by the app's AOT settings. The SDK local-tool command `dotnet mgcb` is broken on .NET 10 (restore succeeds, invoke fails); `Directory.Build.targets` runs `mgcb.dll` via `dotnet exec` instead. `dotnet tool restore` is still required so the package is in the NuGet cache.

### Accepted warning: IL2104 from MonoGame.Framework

`MonoGame.Framework` always reports trim warnings because `ContentTypeReaderManager` calls `Type.GetType` (IL2057) — the framework suppresses it internally, and it cannot be fixed from our side. Executables referencing MonoGame therefore demote only the aggregate warning:

```xml
<WarningsNotAsErrors>$(WarningsNotAsErrors);IL2104</WarningsNotAsErrors>
```

`WarningsNotAsErrors` is used rather than `NoWarn` so the warning stays visible in publish logs. This is the **only** accepted IL warning; our own assemblies must publish clean, and the AOT analyzers enabled by `IsAotCompatible` still fail the build on any IL warning we introduce.

## Asset loading (affects Epics E8, E9)

Preview deliberately loads **source** assets rather than built `.xnb`, and that choice is partly an AOT decision: the content-reader lookup described above is the most fragile part of MonoGame under AOT, and reading a PNG or a glTF file skips it entirely. See [asset-preview.md](./asset-preview.md).

- `Texture2D.FromStream` needs no content pipeline. Confirm decoding in the **game's** AOT binary; the editor may use native loaders that the game cannot.
- Model loaders in **games** must be **managed-only**. Assimp-style native importers are still rejected for AOT consumers. The **editor** may use native libraries (cimgui today; a native importer is allowed in App only).
- Any loader that parses JSON (glTF) must use source-generated or manual readers, never reflection-based `JsonSerializer` overloads.
- If built-content preview is adopted (E8-US6), every content type needs its reader registered at the editor's compile time, and `Model` pulls in more readers than `SpriteFont` did. Expect the same generic-reader-name mismatch, and recover the same mechanical way: the exception names the string to register.
- `Process.Start` for the optional content build (E9-US5) has no AOT implications — the child process is unrelated to the editor's publish settings.

## Globalization

`InvariantGlobalization=true` keeps the published binary small and removes ICU. Consequences:

- Always parse and format numbers with `CultureInfo.InvariantCulture` (already required by the JSON contract).
- No culture-specific string comparison or localized UI in MVP.

## Publishing

**Editor (JIT, self-contained runtime + native libs):**

```bash
dotnet publish SmashingEditor.App -r linux-x64 -c Release --self-contained
dotnet publish SmashingEditor.App -r win-x64   -c Release --self-contained
```

Output is a folder, not a single native binary. Copy it elsewhere and run `SmashingEditor.App` / `SmashingEditor.App.exe`. A .NET SDK is still the normal authoring setup (`dotnet run`).

Native files that must sit beside the executable:

| RID | Files |
|-----|--------|
| `linux-x64` | `libSDL2-2.0.so.0`, `libcimgui.so`, `libopenal.so`, `libcoreclr.so` (and the rest of the runtime) |
| `win-x64` | `SDL2.dll`, `cimgui.dll`, `openal.dll`, `coreclr.dll` |

Plus `Content/EditorFont.xnb`. Measured 2026-08-16 on .NET 10.0.110: linux-x64 folder **104 MB**, win-x64 folder **101 MB**, `--demo --screenshot` **≈ 1.0 s**.

**Core AOT smoke (E12):**

```bash
dotnet publish SmashingEditor.AotProbe -r linux-x64 -c Release
```

AotProbe linux-x64 folder is **9.2 MB** (2.9 MB stripped native binary + `.dbg`). Publish log must contain no `IL2xxx` / `IL3xxx`. There are **no** Core suppressions.

Native AOT cannot cross-compile: each AotProbe/game RID must be published on that OS. The editor's JIT publish can target another RID from Linux (native packages come from NuGet) but the result still has to be executed on that OS.

CI: `.github/workflows/smashing-editor.yml` publishes AotProbe (`PublishAot`) and the editor (self-contained JIT) on `ubuntu-latest` (`linux-x64`) and `windows-latest` (`win-x64`), fails the job on AotProbe trim/AOT warnings, runs `--selftest` / `--world-selftest`, and uploads both folders as artifacts. NuGet is cached; publish output is not.

## Third-party dependency checklist

Packages that **games or Core** consume must still be AOT-safe. Packages confined to `SmashingEditor.App` may use native binaries and are not required to be `IsAotCompatible`.

| Dependency | Status | Notes |
|------------|--------|-------|
| `MonoGame.Framework.DesktopGL` | Verified (3.8.5.1) | Games AOT-publish on `net10.0`; needs the reader registration and IL2104 exception above |
| `MonoGame.Content.Builder.Task` | Verified (3.8.5.1) | Build-time only; requires a `dotnet-mgcb` tool manifest |
| `Microsoft.CodeAnalysis.CSharp` | Verified (4.14.0), **syntax APIs only** | AOT-clean; confined to `SmashingEditor.WorldCode`. The editor hosts it under JIT |
| `System.Text.Json` | Supported | Source generation required in Core (and still used in App prefs) |
| `ImGui.NET` (E6) | **Adopted in App only** | Native cimgui per RID is acceptable because the editor is JIT. Renderer is the ImGui.NET XNA/MonoGame sample (`ImGuiRenderer` + `DrawVertDeclaration`). Not referenced from Core |
| File dialogs (E7) | **Verified in App** | Child-process zenity / kdialog / Windows Forms. ImGui path prompt if no dialog tool is present |
| Window.FileDrop (E9) | **Verified in App (3.8.5.1)** | `GameWindow.FileDrop` / `FileDropEventArgs` are public on DesktopGL. Drops run the same import path as Object → Import. Multiple files are refused as a batch |
| glTF loader (E8) | **Adopted: hand-written reader in Assets** | Positions, indices, normals, UVs, one base-color image. SharpGLTF rejected (AOT extras). MGCB 3.8.5.1 builds `.glb`. See [spikes/gltf-loader.md](./spikes/gltf-loader.md) |

Packages that emit IL trim/AOT warnings are rejected from **Core and games** unless the warnings can be resolved locally. App is exempt.

### ImGui (E6-T05) — adopted (editor JIT)

The earlier reject assumed a Native AOT editor. That requirement was dropped: authors run a JIT tool, players run an AOT game.

- **Binding:** `ImGui.NET` 1.91.x + a MonoGame renderer copied from the ImGui.NET XNA sample (unsafe vertex/index upload, font atlas as `Texture2D`).
- **Native cimgui** ships in the NuGet `runtimes/<rid>/native/` folder and copies to output. That is expected for App; it is still forbidden in Core/games.
- **Input:** `WantCaptureKeyboard` / `WantCaptureMouse` suppress editor shortcuts, picking, gizmo, and orbit while ImGui wants them.
- Overlay HUD shows file/scene/selection status. File / Edit / Object / View / Settings are the [E7](./epics/07-editor-ui.md) menu bar.

## Roslyn (affects Epic E4)

Measured in [spikes/roslyn-aot.md](./spikes/roslyn-aot.md): `Microsoft.CodeAnalysis.CSharp` 4.14.0 publishes under Native AOT with **zero** IL warnings and parses and rewrites C# in about a millisecond natively.

Two standing rules:

- **Syntax APIs only.** `CSharpSyntaxTree.ParseText`, syntax walking, `SyntaxFactory`, `ReplaceNode`, `ToFullString` are proven. `Compilation`, semantic models, MSBuild workspaces, and analyzer hosts are far more reflection-dependent, were **not** tested, and must not be adopted without their own spike.
- **Confined to `SmashingEditor.WorldCode`.** Core must stay dependency-free so consumers referencing it pay nothing, and the ~11.5 MB cost stays in the editor binary alone.

Compiling or loading a game's assembly to inspect its world remains forbidden: it would make the editor execute arbitrary game code, and `Assembly.LoadFile` still cannot be used by AOT **games**. The editor being JIT does not change that product rule.
