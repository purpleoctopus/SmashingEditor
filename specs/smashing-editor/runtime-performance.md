# Runtime performance

Design for [E15](./epics/15-runtime-performance.md). Covers `SmashingEditor.World.Runtime`: what a frame costs today, what to change, and what must stay the same.

**Status:** Planned. Nothing here is implemented yet.

## Baseline

`WorldPlayback.Sync`, median ms per frame, measured headless on 2027-01-01 (Ryzen 5 8400F, linux-x64, .NET 10, Release, JIT). Objects sit on a spread-out grid with no overlaps and nothing moving; in the collider columns every object has one.

| Objects | No colliders | Spheres | Boxes |
|---:|---:|---:|---:|
| 100 | 0.004 | 0.07 | 0.2 |
| 500 | 0.06 | 1.7 | 5.3 |
| 1000 | 0.2 | 7.0 | 21.6 |
| 2000 | 0.7 | 29.8 | 87.4 |

A whole frame at 60 FPS is 16.7 ms. With 1000 objects in one parented tree and the root moving, `Sync` takes 1.2 ms, so poses are not the first problem.

Drawing has **not** been measured. From the code:

- Every shadow-casting light redraws every visible object each frame; a point light does it six times. 200 single-part meshes with one sun and two point lights is 13 shadow passes plus the main pass, about 2800 draw calls.
- There is no camera culling. Off-screen objects are drawn.
- Arrays are allocated per mesh per pass (see [Allocations](#allocations)).

## Collisions

`WorldCollision.Step` tests every pair and looks up components inside the inner loop, which is why the table grows about fourfold when the object count doubles.

1. **Compact and reject.** Collect active colliders once per step into reused buffers, 3D and 2D separately, each with a world-space bounding sphere (circle for 2D). Compare squared distances before the exact test. This is still every pair, but a cheap one, and worlds without colliders skip the loop.
2. **Broad phase.** A uniform grid, or sort-and-sweep on one axis, so that distant colliders are never paired. Choose by measuring both on spread-out and clustered scenes. A large floor collider must not fill thousands of cells: keep oversized colliders in a separate list tested against everything.

**Must not change**

- Results: touching still counts as overlap (`<=`), and 3D and 2D never meet.
- Event order. Contacts are added in object order today (`i < j`). A broad phase finds pairs in another order, so sort them before `AddContact`.
- Dirty flags are cleared before events run (see `WorldPlayback.Sync`), so handlers can change the world.

**Not planned: skipping pairs that did not move.** Collider `Center`, `Size`, `Radius`, `Kind` and `Enabled` raise no dirty flag today, and neither does `Visible` on a collider, so a skipped pair could go stale. Revisit only if the broad phase is not enough.

## Culling

Each drawable needs a world-space bounding sphere: `ModelMesh.BoundingSphere` through its bone for models, the unit shape for primitives, the scaled quad for sprites. `WorldShadows.TrySceneBounds` already computes these every frame; compute them once and share them.

| Pass | Test against |
|------|--------------|
| Main | Camera view × projection |
| Spot, directional | That light's view × projection |
| Point | Each face's view × projection, including its 4° guard |

- **Camera culling must never remove a shadow caster.** An object behind the camera can still shadow something in view.
- Shadow maps keep being fitted to the whole scene, not to visible objects. Otherwise shadows shimmer when the camera turns.
- Billboards turn towards the camera. Bound them with a sphere that covers any rotation.
- A custom effect that moves vertices can leave its bounds. Provide a way to opt an object out.
- Keep the tests in pure functions, so `--world-selftest` can cover them without a GPU.

## Shadow caching

Redraw a tile only if its contents could have changed. A tile is stale when:

- the light's pose, range, cone, near plane, resolution or shadow type changed, or its atlas tile moved;
- a caster touching the light's volume moved, appeared, disappeared, or changed mesh, asset or renderer state. Use both its old and new bounds;
- a billboard is in the volume and the camera moved;
- the render target was recreated or its contents were lost.

Two things make this harder than it looks:

- **Directional and spot maps are fitted to the bounds of the whole scene.** One object extending those bounds changes the matrix and invalidates them. Point lights do not have this problem, and they cost the most, so cache them first.
- **All lights share one atlas, and `BeginAtlas` clears all of it.** Caching needs a clear limited to one tile, and the other tiles must survive unbinding. Prove this on DesktopGL first (E15-T08), since [ISS-E11-01](./issues/e11-shadow-map-preview.md) lists several things there that looked right and failed.

`MeshComponent` and `SpriteComponent` setters raise `WorldDirty.None`, and so do `Visible` (without a light or camera) and `RendererEnabled`. The cache must compare these values itself or get a new flag.

## Allocations

| Where | Allocated today | Instead |
|-------|-----------------|---------|
| `SelectShadowCasters` | Per mesh, although it depends only on the lights | Once per frame |
| `FillAdditional` | Two arrays per mesh using the additional-lights buffer | Reused scratch |
| `BindAdditional` | One array per call | Reused scratch |
| Model bones | Per model per pass | Cache per `Model` |
| `BindReceivers` | Parameter names built as strings | Static names |
| `WorldRenderer.Draw` | Sprite list each frame | Reused list |

Goal: no steady-state allocation in our own draw code. MonoGame's own allocations are outside our control, so measure and record them separately.

## Editor

`SmashingEditor.App` has its own renderer and shadow code. This epic changes the **game runtime** only. What the editor draws must still match the game, so none of these changes may alter the image.

## Measuring

- `--world-bench` prints the `Sync` table above. It is not a CI gate, because shared runners are too noisy.
- Draw counters on `WorldRenderer` report shadow passes, shadow draws and main draws for the last frame.
- Compare before and after on the same machine in Release, and record the results in the [task file](./tasks/15-runtime-performance.md).
