# Epic E8 — Real asset preview

**Priority:** Should  
**Depends on:** E3 (renderer), E4 (open a world by path)  
**Outcome:** Opening a world shows the game's actual sprites and models at their authored transforms, so layout can be judged in the editor instead of by launching the game.  
**Tasks:** [../tasks/08-asset-preview.md](../tasks/08-asset-preview.md)

Design, fidelity limits, and format trade-offs: [../asset-preview.md](../asset-preview.md). Importing new assets is [E9](./09-asset-import.md). Lighting and custom-effect preview is after-MVP [E11](./11-lighting-and-effects-preview.md). The asset folder UI is [E10](./10-asset-browser.md).

Assets are loaded from **source files** (PNG, glTF, OBJ), not from built `.xnb`, so preview works on a fresh clone with no content build. Third-party loaders are confined to `SmashingEditor.Assets`; Core stays dependency-free.

## User stories

### E8-US1 — Point the editor at a project's assets

**As a** level designer  
**I want** the editor to find my game's assets on its own  
**So that** preview works without reconfiguring it on every launch.

**Acceptance criteria**

- [x] Optional profile file beside the world file, committed with the game and not compiled into it.
- [x] **File → New** and **Save As** (new project folder) write a default `editor.profile.json` (`assetRoot`: `assets/`) and create an empty `assets/` folder. They never overwrite an existing profile.
- [x] **File → Save** never creates or rewrites the profile — only `Settings` and `Objects` in the world file.
- [x] Every field optional; a missing profile on an existing project falls back to placeholders and says so.
- [x] Paths resolve relative to the profile, so it works on any machine and in CI.
- [x] Read through the source-generated JSON context; no reflection-based deserialization.
- [x] Asset resolution cannot read outside the configured asset root.

---

### E8-US2 — See real sprites

**As a** level designer  
**I want** sprite objects to show their real art  
**So that** I can judge a 2.5D composition instead of inferring it from quads.

**Acceptance criteria**

- [x] PNG and JPEG load via `Texture2D.FromStream` — no MGCB dependency, no built game.
- [x] Verified in an **AOT-published** binary, not only under `dotnet run`.
- [x] Alpha is premultiplied to match the pipeline default, so transparent edges look the same in editor and game.
- [x] Sizing follows the single documented rule from E8-T01, applied identically by consumers.
- [x] An unresolvable asset falls back to a placeholder quad and is reported once.

---

### E8-US3 — See real models

**As a** level designer  
**I want** mesh objects to show their real geometry  
**So that** blocking out 3D props is accurate rather than approximate.

**Acceptance criteria**

- [x] Models are glTF 2.0 / GLB; the loader choice is settled by the E8-T05 spike before implementation.
- [x] MGCB verified to build the same format, so the game can load what the editor previews.
- [x] Geometry renders with `BasicEffect`: positions, indices, normals, and diffuse texture.
- [x] Meshes shared between objects with the same asset use one set of buffers.
- [x] Malformed, oversized, or unsupported files fall back to the placeholder cube with a reason.
- [x] Materials, animation, and skinning are explicitly out of scope.

---

### E8-US4 — Preview stays responsive and bounded

**As a** level designer  
**I want** a heavy world to stay editable while it loads  
**So that** large projects do not make the editor unusable.

**Acceptance criteria**

- [x] Loading happens off the update path; objects show placeholders until ready.
- [x] Assets cached by resolved path and shared across objects.
- [x] Cache disposed on world close, with a documented size cap and eviction rule.
- [x] Opening and closing worlds repeatedly does not grow memory without bound.

---

### E8-US5 — Preview can never damage a world

**As a** level designer  
**I want** asset problems to stay cosmetic  
**So that** a missing texture cannot affect my source file.

**Acceptance criteria**

- [x] Saving with all assets missing produces a byte-identical file to saving with them present.
- [x] No preview type is reachable from the save path.
- [x] Every failure is reported once per asset, not per frame.

---

### E8-US7 — Assign an asset to an object

**As a** level designer  
**I want** to set an object's `asset` string in the editor  
**So that** attaching art does not mean hand-editing the world file.

**Moved from E6-US1.** Preview is close to useless without it: E8 renders whatever a world already names, but nothing in E3, E4, or E8 otherwise lets an author name anything, so assigning art would mean editing the `.cs` in a text editor and reopening.

**Acceptance criteria**

- [x] Command sets and clears `asset` on the selection; the value is stored verbatim.
- [x] Setting a resolvable name previews it immediately; an unresolvable one shows the placeholder and says why.
- [x] Objects with an assigned asset are visually distinguishable from unassigned ones at working zoom.
- [x] Value persists through save and reopen.

---

### E8-US6 — Built-content preview (Could, **cancelled**)

**As a** level designer  
**I want** to optionally preview the `.xnb` my game actually loads  
**So that** I can confirm final appearance, and preview FBX at all.

**Acceptance criteria**

- [x] Decide whether this mode earns its constraints; record the outcome — including a decision not to build it — in [../asset-preview.md](../asset-preview.md).
- [ ] Readers for `Texture2D`, `SpriteFont`, and `Model` registered at editor compile time.
- [ ] Content built by a mismatched MonoGame version is refused with a specific message.
- [ ] Source-asset preview remains the default; this is a toggle, not a replacement.

**Cancelled** with E8-T14. Source preview is the only path.

## Definition of done (epic)

Opening a game's world file shows its real sprites and models, with placeholders only where an asset is genuinely missing or unsupported. The editor still references no game assembly, compiles nothing, and works with no profile present (existing games). A **new** world project gets a default profile so dropping a PNG into `assets/` is enough to preview. `SmashingEditor.Assets` stays AOT-compatible; the editor executable is JIT.
