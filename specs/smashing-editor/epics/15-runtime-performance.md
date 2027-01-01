# Epic E15 — Runtime performance

**Priority:** Should (after-MVP)  
**Status:** Planned  
**Depends on:** E14 (point-light shadow faces, shared atlas)  
**Outcome:** A game can have about a thousand colliders and several shadow-casting lamps without collisions or shadow passes using up the frame.  
**Tasks:** [../tasks/15-runtime-performance.md](../tasks/15-runtime-performance.md)

Baseline numbers, design and constraints: [../runtime-performance.md](../runtime-performance.md).

## User stories

### E15-US1 — Measure before changing

**As a** developer  
**I want** repeatable numbers for `Sync` and draw counts  
**So that** each change is shown to help.

**Acceptance criteria**

- [ ] One command prints `Sync` times for 100, 500, 1000 and 2000 objects in under a minute.
- [ ] The renderer reports shadow passes, shadow draws and main draws for the last frame.

---

### E15-US2 — Many colliders

**As a** game developer  
**I want** collision cost to follow nearby objects, not every pair  
**So that** I can put colliders on a whole level.

**Acceptance criteria**

- [ ] 1000 spread-out box colliders take at most 1 ms in `Sync` on the baseline machine (21.6 ms today).
- [ ] Overlap results and event order are the same as before.

---

### E15-US3 — Draw only what matters

**As a** game developer  
**I want** objects outside the camera, and casters outside a light, to be skipped  
**So that** large levels do not pay for what nobody sees.

**Acceptance criteria**

- [ ] Main draws drop when objects leave the view.
- [ ] A point-light face draws only casters that touch it.
- [ ] An off-screen object still casts its shadow into view.
- [ ] The image does not change.

---

### E15-US4 — Still lamps cost little

**As a** level designer  
**I want** shadow maps redrawn only when something in them changes  
**So that** static lamps are affordable.

**Acceptance criteria**

- [ ] With nothing moving, point lights make no shadow draws after the first frame.
- [ ] Moving one object redraws only the point lights it affects.
- [ ] No stale shadow remains after moving, hiding, adding or removing an object, or changing its mesh.

---

### E15-US5 — No garbage while drawing

**As a** player  
**I want** drawing not to create garbage each frame  
**So that** the game does not stutter.

**Acceptance criteria**

- [ ] The runtime's own draw code allocates nothing in a steady scene. What MonoGame allocates is recorded separately.

## Out of scope

- A physics solver, continuous collision detection, or skipping pairs that did not move.
- Merging the editor and runtime renderers. Worth doing, but it is a separate piece of work.
- Instancing, static batching, level of detail, occlusion culling, cascaded shadows, multithreading.
- Faster parent lookup by id. It is not a bottleneck at the sizes measured.
- World-file format changes.

## Definition of done (epic)

The targets above are met and recorded next to the baseline, `--world-selftest` covers collision equality and culling, and a side-by-side check shows the same image as before. Existing games keep compiling against the public runtime API, and both scripting guides match the new behaviour.
