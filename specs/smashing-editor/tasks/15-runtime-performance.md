# Tasks — E15: Runtime performance

Epic: [../epics/15-runtime-performance.md](../epics/15-runtime-performance.md) · Design: [../runtime-performance.md](../runtime-performance.md)

## Status: not started

**Order:** T01 first. T02–T03 (collisions), T04–T06 (culling) and T07 (allocations) are independent of each other. Shadow caching (T08–T09) comes last: culling may already make it unnecessary.

## Measuring

### E15-T01 — Benchmark and draw counters

**Story:** E15-US1 · **Depends on:** — · **Size:** M

Add `--world-bench` to `SmashingEditor.App`, beside `--world-selftest`, with the scenes from the baseline table plus a clustered one. Add last-frame counters to `WorldRenderer`: shadow passes, shadow draws, main draws.

**Done when**
- [ ] The command runs without a window in under a minute and prints median ms and allocated bytes per frame.
- [ ] Counters for 200 primitive meshes, one sun and two point lights are recorded here as the draw baseline.

---

## Collisions

### E15-T02 — Compact colliders and reject by distance

**Story:** E15-US2 · **Depends on:** E15-T01 · **Size:** M

In `WorldCollision.Step`, gather active 3D and 2D colliders once into reused buffers with a world bounding sphere or circle, then compare squared distances before the exact test.

**Done when**
- [ ] `--world-selftest` compares contacts and event order with a plain all-pairs check on seeded random scenes: boxes, spheres, rotation, non-uniform scale, 2D and exact touching.
- [ ] 500 spread-out boxes take at most 1 ms on the baseline machine (5.3 ms today).
- [ ] A world without colliders does no pair loop.

---

### E15-T03 — Broad phase

**Story:** E15-US2 · **Depends on:** E15-T02 · **Size:** L

Try a uniform grid and sort-and-sweep, and keep the faster one overall. Handle oversized colliders separately and sort pairs into object order before adding contacts.

**Done when**
- [ ] The choice and its numbers are written in [../runtime-performance.md](../runtime-performance.md).
- [ ] The T02 comparison test still passes, including a scene with a large floor collider.
- [ ] 1000 spread-out boxes take at most 1 ms, and 100 objects are no slower than after T02.

---

## Culling

### E15-T04 — Shared object bounds

**Story:** E15-US3 · **Depends on:** E15-T01 · **Size:** M

Compute one world bounding sphere per drawable per frame and use it in `TrySceneBounds` too. Cover models, primitives, sprites and billboards. Put the frustum tests in pure functions.

**Done when**
- [ ] `--world-selftest` checks that the sphere contains all corners under rotation, non-uniform scale and parenting.
- [ ] Shadow map fitting gives the same matrices as before.

---

### E15-T05 — Camera culling

**Story:** E15-US3 · **Depends on:** E15-T04 · **Size:** S

Skip meshes and sprites outside the view in the main pass only. Add an opt-out for effects that move vertices.

**Done when**
- [ ] Main draws fall as objects leave the view.
- [ ] An object behind the camera still casts a visible shadow.

---

### E15-T06 — Per-light and per-face culling

**Story:** E15-US3 · **Depends on:** E15-T04 · **Size:** M

Test casters against each spot and directional matrix and each point face, using the same matrix the face renders with.

**Done when**
- [ ] Shadow draws for the T01 scene are recorded here, before and after.
- [ ] A caster on the 45° join between two faces is drawn in both; covered by `--world-selftest`.
- [ ] Shadows look the same as before in a side-by-side check.

---

## Allocations

### E15-T07 — Reuse draw buffers

**Story:** E15-US5 · **Depends on:** E15-T01 · **Size:** M

Work through the [allocation table](../runtime-performance.md#allocations). Select shadow casters once per frame, and keep existing public method signatures working.

**Done when**
- [ ] Repeated `Draw` calls on a steady scene allocate nothing in our code; the remaining MonoGame bytes are recorded here.
- [ ] SuperSmasher compiles without source changes.

---

## Shadow caching

### E15-T08 — Spike: redraw one atlas tile

**Story:** E15-US4 · **Depends on:** E15-T06 · **Size:** ?

Check the T06 numbers first and decide whether caching is still worth it. If so, prove on DesktopGL that one tile can be cleared and redrawn while the rest keep their contents across frames and window resizes.

**Done when**
- [ ] The decision is written in [../runtime-performance.md](../runtime-performance.md), including how a tile is cleared.
- [ ] Any new DesktopGL trap is added to [ISS-E11-01](../issues/e11-shadow-map-preview.md).
- [ ] If rejected: the reason is recorded and E15-T09 is cancelled.

---

### E15-T09 — Cache point-light tiles

**Story:** E15-US4 · **Depends on:** E15-T08 · **Size:** L

Track when each point tile becomes stale, following the list in the design. Directional and spot maps keep redrawing unless the spike shows a safe rule for them.

**Done when**
- [ ] A still scene makes no point-light shadow draws after the first frame.
- [ ] `--world-selftest` covers every stale condition: light change, caster moved in or out, hidden, added, removed, mesh changed, billboard with a moving camera.
- [ ] Switching worlds or resizing the window leaves no stale shadows.

---

## Close-out

### E15-T10 — Record results and update guides

**Story:** E15-US1 · **Depends on:** E15-T03, E15-T05, E15-T06, E15-T07, E15-T09 (or its cancellation) · **Size:** S

**Done when**
- [ ] After-numbers stand next to the baseline in [../runtime-performance.md](../runtime-performance.md).
- [ ] `GAME_SCRIPTING.md` and `GAME_SCRIPTING.uk.md` have matching performance advice.
- [ ] AotProbe and SuperSmasher still publish with Native AOT, using freshly built runtime DLLs.
