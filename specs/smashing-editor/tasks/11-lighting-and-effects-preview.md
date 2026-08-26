# Tasks — E11: Lighting & effects preview

Epic: [../epics/11-lighting-and-effects-preview.md](../epics/11-lighting-and-effects-preview.md) · Design: [../lighting-and-effects-preview.md](../lighting-and-effects-preview.md)

## Status: complete

Implemented in `SmashingEditor.Core`, `SmashingEditor.WorldCode`, and `SmashingEditor.App/`. Verified on .NET 10 / linux-x64:

- `dotnet build SmashingEditor.sln` — succeeds, 0 warnings.
- `dotnet run --project SmashingEditor.App -- --world-selftest` — sample has 3 light objects; legacy `Settings.Lights` promotes; effect/map round-trip; save isolation with a missing effect path; shadow-camera math (occluder depth, directional position ignored).
- `dotnet run --project SmashingEditor.AotProbe -- --selftest` — JSON light objects + `render.effect` / `maps` round-trip; `settings.lights` promotes; omit stays null.
- `dotnet publish SmashingEditor.AotProbe -r linux-x64 -c Release` then native `--selftest` — PASS, no IL2xxx/IL3xxx.

**T01 decision:** authored lights as scene objects (`Kind = Light`), same gizmos as meshes. Omit/empty = default `BasicEffect` rig. Legacy `WorldSettings.Lights` is still read and promoted.

Preview packs at most three lights into `BasicEffect` directional slots when `Lighting.xnb` is missing (point/spot approximated from the object origin). With the compiled lighting effect, meshes are shaded per-pixel and sample a 2D shadow map per light so occluders darken receivers. Custom effects load compiled `.mgfxo`; `.fx` is not compiled on this host at runtime (MGCB EffectProcessor needs Wine). Animation stays [backlog](../backlog.md).

### E11-T01 — Decide authored vs view-only lights

**Story:** E11-US2 · **Depends on:** E8-T07 · **Size:** ?

Record the decision in [../lighting-and-effects-preview.md](../lighting-and-effects-preview.md). Default assumption until then: view-only.

**Done when**
- [x] Decision and rationale written, including consumer obligation if lights are authored.
- [x] If authored, data-model and world-code-format list the light object fields as optional.

---

### E11-T02 — Preview light types

**Story:** E11-US1 · **Depends on:** E11-T01 · **Size:** L

Replace the single fixed `BasicEffect` rig with directional, point, and spot. Keep the current look as the zero-config default.

**Done when**
- [x] All three types visible in the sample world.
- [x] A broken light does not blank the frame.

---

### E11-T03 — Light controls in the UI

**Story:** E11-US1 · **Depends on:** E11-T02, E7-T01 · **Size:** M

View or Settings (and inspector if lights are objects/settings). Session-only unless T01 chose authored.

**Done when**
- [x] Colour, intensity, range, and spot cone are editable.
- [x] Toggles persist for the session; authored lights persist through save if that was the T01 choice.

---

### E11-T04 — Load an effect by profile path

**Story:** E11-US3 · **Depends on:** E8-T03 · **Size:** L

Resolve and load a DesktopGL effect from a file under the profile. No game `ContentManager`, no assembly load.

**Done when**
- [x] Hit draws with the effect; miss falls back to `BasicEffect` with one status line.
- [x] Path cannot escape the configured root.

---

### E11-T05 — Extra maps as parameters

**Story:** E11-US4 · **Depends on:** E11-T04, E8-T06 · **Size:** M

Bind mask (and similar) textures from `assetRoot` using a documented parameter convention or sidecar.

**Done when**
- [x] A mesh with albedo + mask previews both when the effect samples them.
- [x] Missing mask does not hide the mesh.

---

### E11-T06 — Save isolation still holds

**Story:** E11-US5 · **Depends on:** E8-T13 · **Size:** S

`--world-selftest` (or equivalent) still produces a byte-identical world save with effects and extra lights missing.

**Done when**
- [x] Same isolation check as E8-T13 with an effect path configured and the file absent.

---

### E11-T07 — Shadow maps

**Story:** E11-US6 · **Depends on:** E11-T02 · **Size:** L

Depth pass from each preview light into a 2D map; mesh pass samples it (`Lighting.fx` / `Lighting.xnb`, compiled with Wine). Directional maps fit the scene along the sun direction. Spot uses the light origin and cone. Point aims at closed casters in range (FOV capped; not a cubemap — [E14](../epics/14-point-light-cubemap-shadows.md)). No planar ground blob. Fallback is `BasicEffect` if the effect or maps fail. Remaining artifacts: [ISS-E11-01](../issues/e11-shadow-map-preview.md).

**Done when**
- [x] A cube behind another cube along a light is darker than the occluder.
- [x] Hidden lights do not cast. Failure does not blank the frame or dirty the world. The grid is still a grid.
