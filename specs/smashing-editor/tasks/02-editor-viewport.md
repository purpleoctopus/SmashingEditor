# Tasks — E2: Editor shell & viewport

Epic: [../epics/02-editor-viewport.md](../epics/02-editor-viewport.md)

## Status: complete

All 12 tasks implemented in `SmashingEditor/SmashingEditor.App/`. Verified on .NET 10.0.110 / linux-x64 with MonoGame 3.8.5.1:

- `dotnet build SmashingEditor.sln` — succeeds, 0 warnings (warnings-as-errors in force).
- `dotnet run --project SmashingEditor.App` — window opens, grid and overlay render, `Esc` exits.
- `dotnet publish SmashingEditor.App -r linux-x64 -c Release` — 4.6 MB binary, one expected `IL2104` from MonoGame.
- The published native binary renders a frame pixel-identically to the JIT build, with `libSDL2` and `libopenal` beside it.
- Camera math checked numerically against expected values: orbit degrees per pixel, multiplicative zoom, and all three clamps (distance 1.5–150, pitch ±87.1°).

Deviations from the task text, all deliberate:

| Task | Deviation |
|------|-----------|
| E2-T01 | Recorded a *verified* result rather than a throwaway app: the real `SmashingEditor.App` served as the spike, since it exercises content loading, which a trivial window does not. |
| E2-T04 | Added `.config/dotnet-tools.json`; the content build invokes `dotnet mgcb`, which fails without a tool manifest. `NotoSansMono-Regular.ttf` (OFL 1.1) is committed rather than resolved from system fonts, so the build does not depend on the host's installed fonts. |
| E2-T07 | Orbit is **not** scaled by elapsed time. Mouse deltas are already displacement, so multiplying by frame time would make rotation *depend* on frame rate — the opposite of the stated intent. The criterion below is corrected accordingly. |
| E2-T11 | Root cause was a version-key mismatch, not trimming: MGCB runs on .NET 8 and stamps `Version=8.0.0.0` into the `.xnb`, so MonoGame's own pre-registered readers miss on a .NET 10 runtime. Written up in [../aot-constraints.md](../aot-constraints.md). |
| E2-T12 | Publish is not warning-free: `MonoGame.Framework` emits `IL2104` because `ContentTypeReaderManager` uses `Type.GetType`. Demoted from error via `WarningsNotAsErrors` (kept visible, not hidden); the criterion below is corrected to allow exactly this one warning. |
| — | Added a `--screenshot <path>` mode to the app (not in any task). Rendering was otherwise unverifiable by automation, which blocked E2-T12; it also gives E12's CI smoke test something to assert on. |
| — | Types under `Viewport/` use the flat `SmashingEditor.App` namespace, because a `SmashingEditor.App.Viewport` namespace would collide with MonoGame's `Viewport` type at every use site. |

## Project bootstrap

### E2-T01 — Spike: MonoGame packages under `net10.0` + AOT

**Story:** E2-US1 · **Depends on:** E1-T03 · **Size:** ?

Before writing editor code, confirm `MonoGame.Framework.DesktopGL` and `MonoGame.Content.Builder.Task` restore, build, and run against `net10.0`, and that a trivial DesktopGL app publishes with `PublishAot=true`. Record the working package versions.

**Done when**
- [ ] Working package versions recorded in [../aot-constraints.md](../aot-constraints.md) dependency table.
- [ ] A throwaway DesktopGL app opens a window from an AOT-published binary.
- [ ] If AOT fails, the blocker and workaround are written up before proceeding.

---

### E2-T02 — Create `SmashingEditor.App` project

**Story:** E2-US1 · **Depends on:** E2-T01 · **Size:** S

MonoGame **DesktopGL** `WinExe` at `SmashingEditor/SmashingEditor.App/`, referencing `SmashingEditor.Core` only. Set `PublishAot=true` here (not in `Directory.Build.props`, which covers libraries too). Do not use the WindowsDX backend — it blocks trimming.

**Done when**
- [ ] Project added to `SmashingEditor.sln` and builds.
- [ ] Only project reference is `SmashingEditor.Core`.
- [ ] No `SuperSmasher` reference of any kind.

---

### E2-T03 — `EditorGame` bootstrap

**Story:** E2-US1 · **Depends on:** E2-T02 · **Size:** S

Add `EditorGame.cs` (a `Game` subclass) and `Program.cs`. Set window title to include "SmashingEditor", enable resizing, make the mouse visible. Keep `Initialize`/`LoadContent`/`Update`/`Draw` responsibilities separate per the MonoGame lifecycle.

**Done when**
- [ ] `dotnet run --project SmashingEditor.App` opens a titled window.
- [ ] Escape (or a documented key) exits cleanly.
- [ ] Verified on Linux; Windows check noted for E12.

---

### E2-T04 — Content project and editor font

**Story:** E2-US5, E2-US6 · **Depends on:** E2-T03 · **Size:** M

Add `Content/Content.mgcb` with a single `SpriteFont` for the overlay. Use built-in content types only — custom serialized types are the main source of AOT content failures.

**Done when**
- [ ] MGCB builds the font during `dotnet build`.
- [ ] Font loads and draws a test string.
- [ ] No `XmlSerializer` usage anywhere in the app.

## Viewport rendering

### E2-T05 — Ground grid renderer

**Story:** E2-US2 · **Depends on:** E2-T03 · **Size:** M

Add `Viewport/GridRenderer.cs` drawing a line-list grid on the `Y = groundY` plane, origin at world zero, configurable cell size (default 1 unit) and extent. Use a `BasicEffect` with a vertex buffer built once, not per-frame allocations.

**Done when**
- [ ] Grid renders centered on origin with 1-unit cells.
- [ ] Axis lines through origin are visually distinct from ordinary cells.
- [ ] Depth state lets objects sit correctly in front of and behind grid lines.

---

### E2-T06 — Orbit camera type

**Story:** E2-US3 · **Depends on:** E2-T05 · **Size:** M

Add `Viewport/EditorCamera.cs` holding orbit target, yaw, pitch, and distance, and exposing `View`/`Projection` matrices plus a `ScreenPointToRay` helper that E3 picking will need. Clamp pitch just short of vertical to avoid a degenerate up-vector.

**Done when**
- [ ] View and projection matrices derive from orbit state each frame.
- [ ] Pitch clamped; no flipping at the poles.
- [ ] `ScreenPointToRay` returns a ray in world space.

---

### E2-T07 — Orbit input binding

**Story:** E2-US3 · **Depends on:** E2-T06 · **Size:** S

Right-mouse drag adjusts yaw and pitch proportionally to mouse displacement in pixels. Do **not** scale by elapsed time: a mouse delta is already a displacement, so multiplying by frame time would make the same physical drag rotate less at high frame rates. Track previous mouse state explicitly rather than relying on deltas MonoGame does not provide.

**Done when**
- [ ] The same drag distance produces the same rotation at both high and low frame rates.
- [ ] Releasing the button stops rotation with no drift.

---

### E2-T08 — Pan input

**Story:** E2-US4 · **Depends on:** E2-T07 · **Size:** S

Middle-mouse drag moves the orbit target along the camera's right and up vectors, scaled by orbit distance so panning feels consistent when zoomed in or out.

**Done when**
- [ ] Middle-drag pans the view in screen-aligned directions.
- [ ] Pan speed scales with zoom distance.

---

### E2-T09 — Zoom with clamps

**Story:** E2-US4 · **Depends on:** E2-T08 · **Size:** S

Mouse wheel changes orbit distance multiplicatively (not linearly) so zoom feels even across scales. Clamp to a min/max range that prevents clipping through the grid or losing the scene off in the distance.

**Done when**
- [ ] Wheel zooms toward the orbit target.
- [ ] Min and max distance enforced.

## Overlay and AOT

### E2-T10 — Status overlay renderer

**Story:** E2-US5 · **Depends on:** E2-T04, E2-T06 · **Size:** M

Add `Viewport/StatusOverlay.cs` drawing the current scene path (or "Unsaved"), camera distance, and key bindings via `SpriteBatch`. Draw a translucent backing panel or text outline so it stays readable over the 3D view. Leave a slot for selection info that E3 fills in.

**Done when**
- [ ] Overlay readable against both light and dark backgrounds.
- [ ] Shows "Unsaved" before any file is opened.
- [ ] Key bindings listed and accurate.

---

### E2-T11 — Register content type creators for AOT

**Story:** E2-US6 · **Depends on:** E2-T04 · **Size:** M

Publish the app with AOT and load content. If `Content.Load<T>` throws about a missing `ContentTypeReader`, call `ContentTypeReaderManager.AddTypeCreator(...)` for that type in the `EditorGame` constructor — before any content loads. Add a brief comment recording why each registration is needed, since the reason is invisible in JIT builds.

**Done when**
- [ ] AOT-published binary loads the font without exceptions.
- [ ] Any registration added is documented in [../aot-constraints.md](../aot-constraints.md).

---

### E2-T12 — First app AOT publish smoke run

**Story:** E2-US6 · **Depends on:** E2-T10, E2-T11 · **Size:** M

Publish for `linux-x64` and confirm the native binary opens the window, draws the grid, renders overlay text, and orbits/pans/zooms identically to `dotnet run`. This establishes the smoke-test habit that E12 formalizes. (App later dropped Native AOT; this task's historical publish was the then-AOT editor.)

**Done when**
- [ ] Published binary is visually identical to the JIT build.
- [ ] Publish log has no IL2xxx / IL3xxx warnings except the documented `IL2104` from `MonoGame.Framework`.
- [ ] Native SDL libraries are present next to the executable.
