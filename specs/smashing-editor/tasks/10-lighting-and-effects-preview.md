# Tasks — E10: Lighting & effects preview

Epic: [../epics/10-lighting-and-effects-preview.md](../epics/10-lighting-and-effects-preview.md) · Design: [../lighting-and-effects-preview.md](../lighting-and-effects-preview.md)

## Status: specced (after-MVP)

Not scheduled. Do not start until E9 import is in use and E8 fallback behaviour is still the default. **E10-T01 is the gate** — lights in the world file vs view-only changes the rest of the work.

### E10-T01 — Decide authored vs view-only lights

**Story:** E10-US2 · **Depends on:** E8-T07 · **Size:** ?

Record the decision in [../lighting-and-effects-preview.md](../lighting-and-effects-preview.md). Default assumption until then: view-only.

**Done when**
- [ ] Decision and rationale written, including consumer obligation if lights are authored.
- [ ] If authored, data-model and world-code-format list the new `WorldSettings` fields as optional.

---

### E10-T02 — Preview light types

**Story:** E10-US1 · **Depends on:** E10-T01 · **Size:** L

Replace the single fixed `BasicEffect` rig with directional, point, and spot. Keep the current look as the zero-config default.

**Done when**
- [ ] All three types visible in the sample world.
- [ ] A broken light does not blank the frame.

---

### E10-T03 — Light controls in the UI

**Story:** E10-US1 · **Depends on:** E10-T02, E7-T01 · **Size:** M

View or Settings (and inspector if lights are objects/settings). Session-only unless T01 chose authored.

**Done when**
- [ ] Colour, intensity, range, and spot cone are editable.
- [ ] Toggles persist for the session; authored lights persist through save if that was the T01 choice.

---

### E10-T04 — Load an effect by profile path

**Story:** E10-US3 · **Depends on:** E8-T03 · **Size:** L

Resolve and load a DesktopGL effect from a file under the profile. No game `ContentManager`, no assembly load.

**Done when**
- [ ] Hit draws with the effect; miss falls back to `BasicEffect` with one status line.
- [ ] Path cannot escape the configured root.

---

### E10-T05 — Extra maps as parameters

**Story:** E10-US4 · **Depends on:** E10-T04, E8-T06 · **Size:** M

Bind mask (and similar) textures from `assetRoot` using a documented parameter convention or sidecar.

**Done when**
- [ ] A mesh with albedo + mask previews both when the effect samples them.
- [ ] Missing mask does not hide the mesh.

---

### E10-T06 — Save isolation still holds

**Story:** E10-US5 · **Depends on:** E8-T13 · **Size:** S

`--world-selftest` (or equivalent) still produces a byte-identical world save with effects and extra lights missing.

**Done when**
- [ ] Same isolation check as E8-T13 with an effect path configured and the file absent.
