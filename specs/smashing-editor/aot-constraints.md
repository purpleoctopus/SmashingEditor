# .NET 10 & Native AOT constraints

All SmashingEditor projects target **`net10.0`** and must publish with **Native AOT** (`PublishAot`). This document is the single reference for what AOT forbids and how each spec works around it.

## Why it matters

Native AOT implies full trimming and removes the JIT. Anything resolved by reflection at runtime can be trimmed away and fail *only in the published binary* — never in `dotnet run`. So AOT is treated as a first-class acceptance criterion, not a release-day afterthought (see [Epic E7](./epics/07-aot-publishing.md)).

## Project settings

**Libraries** (`SmashingEditor.Core`):

```xml
<PropertyGroup>
  <TargetFramework>net10.0</TargetFramework>
  <IsAotCompatible>true</IsAotCompatible>
  <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
</PropertyGroup>
```

`IsAotCompatible` turns on the trim, AOT, and single-file analyzers, so incompatible code fails at build time in the library that owns it.

**Executables** (`SmashingEditor.App`, and consumers such as `SuperSmasher.Client`):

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
| MonoGame **WindowsDX** backend | **DesktopGL** (WindowsDX needs WinForms, which blocks trimming) |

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

## MonoGame content loading (affects Epics E2, E7 and consumers)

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

- `Texture2D.FromStream` needs no content pipeline. DesktopGL's image handling is already exercised under AOT by the editor's `--screenshot` path, so decoding is expected to work — confirm it in a published binary rather than assuming.
- Model loaders must be **managed-only**. A native importer such as Assimp means shipping per-RID native binaries, which conflicts with the single-file AOT story.
- Any loader that parses JSON (glTF) must use source-generated or manual readers, never reflection-based `JsonSerializer` overloads.
- If built-content preview is adopted (E8-US6), every content type needs its reader registered at the editor's compile time, and `Model` pulls in more readers than `SpriteFont` did. Expect the same generic-reader-name mismatch, and recover the same mechanical way: the exception names the string to register.
- `Process.Start` for the optional content build (E9-US5) has no AOT implications — the child process is unrelated to the editor's publish settings.

## Globalization

`InvariantGlobalization=true` keeps the published binary small and removes ICU. Consequences:

- Always parse and format numbers with `CultureInfo.InvariantCulture` (already required by the JSON contract).
- No culture-specific string comparison or localized UI in MVP.

## Publishing

Native AOT cannot cross-compile: each target OS must be published on that OS (or in CI on a matching runner).

```bash
dotnet publish SmashingEditor.App -r linux-x64 -c Release
dotnet publish SmashingEditor.App -r win-x64   -c Release
```

Development still uses the JIT (`dotnet run`) for fast iteration; AOT correctness is verified by the publish smoke test in Epic E7.

## Third-party dependency checklist

Before adding any package, confirm it is AOT-safe:

| Dependency | Status | Notes |
|------------|--------|-------|
| `MonoGame.Framework.DesktopGL` | Verified (3.8.5.1) | Resolves and AOT-publishes on `net10.0`; needs the reader registration and IL2104 exception above |
| `MonoGame.Content.Builder.Task` | Verified (3.8.5.1) | Build-time only; requires a `dotnet-mgcb` tool manifest |
| `Microsoft.CodeAnalysis.CSharp` | Verified (4.14.0), **syntax APIs only** | Publishes with zero IL warnings and runs natively; costs ~11.5 MB. Confined to `SmashingEditor.WorldCode` — see below |
| `System.Text.Json` | Supported | Source generation required |
| ImGui bindings (E6) | **Verify** | P/Invoke to native cimgui is usually fine; confirm no reflection-based marshalling before adopting |
| File dialog library (E4) | **Verify** | Prefer SDL-provided dialogs or a thin P/Invoke wrapper over reflection-heavy toolkits |
| glTF loader (E8) | **Verify — spike required (E8-T05)** | Format is settled as glTF 2.0/GLB; the library is not. Must be managed-only, and its JSON handling must not use reflection-based `System.Text.Json` overloads. Fallback is a minimal GLB reader over a source-generated context. Assimp-based loaders are rejected: native interop per RID, unmaintained bindings |

Packages that emit IL trim/AOT warnings are rejected unless the warnings can be resolved locally.

## Roslyn (affects Epic E4)

Measured in [spikes/roslyn-aot.md](./spikes/roslyn-aot.md): `Microsoft.CodeAnalysis.CSharp` 4.14.0 publishes under Native AOT with **zero** IL warnings and parses and rewrites C# in about a millisecond natively.

Two standing rules:

- **Syntax APIs only.** `CSharpSyntaxTree.ParseText`, syntax walking, `SyntaxFactory`, `ReplaceNode`, `ToFullString` are proven. `Compilation`, semantic models, MSBuild workspaces, and analyzer hosts are far more reflection-dependent, were **not** tested, and must not be adopted without their own spike.
- **Confined to `SmashingEditor.WorldCode`.** Core must stay dependency-free so consumers referencing it pay nothing, and the ~11.5 MB cost stays in the editor binary alone.

Compiling or loading a game's assembly to inspect its world remains forbidden: `Assembly.LoadFile` does not work under AOT, and it would make the editor execute arbitrary game code.
