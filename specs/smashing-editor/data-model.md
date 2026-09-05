# Data model — Scene JSON

Generic schema owned by **`SmashingEditor.Core`**. Any MonoGame (or other) project can deserialize the same files.

`SceneData` described here is also the editor's **in-memory model**, regardless of storage format. The editor's primary save target is a C# world file ([world-code-format.md](./world-code-format.md)), which maps onto exactly these fields; JSON remains for interchange, fixtures, and consumers that prefer loading data at runtime.

Because every project publishes with Native AOT, the model must stay **source-generator friendly**: concrete types only, no `object`/`dynamic`, no polymorphic `$type` discriminators, no open generics. Serialization goes through `SceneJsonContext` — see [aot-constraints.md](./aot-constraints.md).

## Top-level document

```json
{
  "version": 1,
  "name": "level_01",
  "metadata": {
    "author": "",
    "createdUtc": "2026-08-15T00:00:00Z",
    "modifiedUtc": "2026-08-15T00:00:00Z"
  },
  "settings": {
    "groundY": 0,
    "camera": {
      "position": { "x": 0, "y": 5, "z": 10 },
      "target": { "x": 0, "y": 0, "z": 0 },
      "fovDegrees": 45
    }
  },
  "objects": []
}
```

`settings.camera` is optional authoring metadata. SmashingEditor uses it as a “game view” preset (E5). Consumers may ignore it or adopt it as a default gameplay camera.

Legacy `settings.lights` is still read and promoted into objects with a light component. New files omit it. Do **not** bump `version`.

## 2.5D authoring contract

These rules are how SmashingEditor previews a scene. A consumer that wants editor/game parity must apply the same ones. They are generic — nothing here is SuperSmasher-specific.

### `settings.camera`

When present, this is the intended gameplay framing: world-space `position`, look-at `target`, and vertical `fovDegrees`. The editor can look through it (`V` toggles free orbit). A game may copy it into its runtime camera or ignore it. Absence means there is no agreed view, not “use a hidden default”.

### Sprite draw order

Visible sprites are drawn **after** all visible meshes, sorted by:

1. `render.layer` ascending (higher layer on top)
2. Euclidean distance from the sprite's **world** origin (parent chain applied) to the camera, descending (nearer sprite on top when layers match)

Hidden objects (`render.visible == false`) are skipped. The comparer is `SpriteDrawOrder.Compare` in `SmashingEditor.Core`.

### Billboard default

Sprites default to `render.billboard: true`. That is a Y-axis (cylindrical) billboard: the quad stays vertical and yaws so its front faces the camera. Authored `transform.rotation` is still applied in the sprite's local frame (Z spins the art, X tilts, Y offsets from the camera yaw). `false` uses `transform.rotation` as world Euler degrees (X/Y/Z = pitch/yaw/roll) with no camera facing. Meshes ignore the flag.

### Light objects (E11)

Lights are the same objects as meshes, sprites, and cameras: they live in `objects`, use `transform` (gizmos and inspector), and use `render.visible` as **object** active (hierarchy eye). The light **component** has its own `light.enabled` (default true; omit when true). A mesh can carry a light; objects have no type tag. **Add Component** in the inspector stacks Light / Camera on a mesh; Primitive Mesh / Mesh / Sprite stay exclusive. Right-click a component header → **Remove Component**. Transform cannot be removed; the Main Camera cannot lose Camera. Object → Add Light still places a light-only object. Identity rotation aims down `(0, -1, 0)`. Colour, intensity, range, spot cones, and **per-light shadows** (type, color, strength, resolution, bias, normal bias, near plane) are on `light`. JSON `light.shadowType` is `none` / `hard` / `soft`. World files write `HasLight = true` whenever a light component is present, `LightEnabled = false` when the component is off, plus `ShadowType`, `ShadowColor`, `ShadowStrength`, `ShadowResolution`, `ShadowBias`, `ShadowNormalBias`, and `ShadowNearPlane` when they differ from Soft / black / 1 / 4096 / 0.001 / 0.04 / 0.2. Do **not** bump `version`.

JSON `light.kind` is `directional` / `point` / `spot` via `JsonStringEnumConverter<SceneLightKind>`. World files write `HasLight = true` plus `LightKind`, `Color`, `Intensity`, `Range`, and cone fields when they differ from the defaults. Lights do not use `asset`.

Legacy `settings.lights` (and `WorldSettings.Lights`) is still read and promoted into objects on load; a save writes objects and drops the settings list.

The editor preview collects up to 256 visible lights; each mesh samples up to 9. With `Lighting.xnb`, meshes are shaded per-pixel and sample a **shared shadow atlas** so occluders darken receivers (three shader slots plus packed extras). Without it, lights pack into `BasicEffect` directional slots (point/spot approximated from the object's origin). Sprites stay unlit billboards but still cast. See [lighting-and-effects-preview.md](./lighting-and-effects-preview.md). Known shadow-map limits: [ISS-E11-01](./issues/e11-shadow-map-preview.md). Point cubemaps: [E14](./epics/14-point-light-cubemap-shadows.md).

### Texture filter

Sprites default to `render.filter: point` (nearest-neighbour). `linear` is bilinear magnification for softer art. Omit the field to keep point. JSON uses `JsonStringEnumConverter<SpriteFilter>`. World files write `Filter = WorldTextureFilter.Linear` only when not point. Meshes ignore the field. Do **not** bump `version`.

### Custom effect and extra maps

Optional `render.effect` is an asset-root id (`effects/diffuse` → `.mgfxo` / `.fx`), same resolution rules as art. Missing or incompatible files fall back to `BasicEffect`. New projects copy `Library/` into `assets/` (today `effects/diffuse.fx`). Optional `render.maps` binds extra textures by effect parameter name (conventional mask: `MaskTexture`). Optional `render.params` stores scalar/vector overrides (`TintColor` → `[1, 0.4, 0.2]`). Omit all three so existing files stay on the default rig. World files write `Effect` / `Maps` / `Params` only when set. The inspector lists each authorable uniform from the compiled effect (or `.fx` source). See [lighting-and-effects-preview.md](./lighting-and-effects-preview.md).

### Ground height

`settings.groundY` is the placement plane. Objects sitting on the floor use `position.y == groundY`. To avoid z-fighting with the ground or overlapping quads, floating decals commonly sit at `groundY + 0.01` or `groundY + 0.1`.

Sprite world size is texture pixels divided by `pixelsPerUnit`, then multiplied by `transform.scale` — see [Sprite sizing](#sprite-sizing). The editor and every consumer must use that one rule.

## Scene object

```json
{
  "id": "crate_01",
  "asset": "Models/crate",
  "parent": "platform_01",
  "mesh": {},
  "transform": {
    "position": { "x": 0, "y": 0, "z": 0 },
    "rotation": { "x": 0, "y": 0, "z": 0 },
    "scale": { "x": 1, "y": 1, "z": 1 }
  },
  "render": {
    "layer": 0,
    "visible": true,
    "enabled": true,
    "billboard": false
  },
  "tags": []
}
```

### Components

An object has no type. In memory it holds a list of `Component` subclasses (`MeshData`, `SpriteData`, `LightData`, `CameraData`, `ColliderData`, `Collider2DData`) with shared `enabled`. JSON still uses named `mesh` / `sprite` / `light` / `camera` / `collider` / `collider2D` objects (no polymorphic `$type` array — Native AOT). One object may have a mesh **and** a light **and** colliders. Primitive Mesh vs imported Mesh is empty vs non-empty `asset` on the mesh component. Sprite vs mesh stay exclusive. Collider (3D) and Collider 2D may stack; they do not overlap each other at runtime.

| Component | Meaning | Editor fallback when the asset cannot be loaded |
|-----------|---------|-------------------|
| `mesh` | 3D object (cube/sphere placeholder, or `asset` model) | Colored cube |
| `sprite` | 2D element in world space | Colored quad |
| `camera` | Authored camera (eye at `transform.position`) | Frustum marker |
| `light` | Authored light (origin at `transform.position`) | Cross + direction marker |
| `collider` | 3D overlap volume (`box` / `sphere`, local `center` / `size` / `radius`, `isTrigger`) | Green wire (box or three rings for a sphere) |
| `collider2D` | XZ ground-plane overlap (`box` / `circle`; Y on center/size ignored) | Green wire in the XZ plane |

Older JSON/world files stored a single `kind` (`mesh` / `sprite` / `camera` / `light`). Loaders copy that onto components and drop the tag. New writes omit `kind`. Do **not** bump `version`.

From E8 onward the editor renders the real asset and falls back to these shapes only when one is missing or unsupported ([asset-preview.md](./asset-preview.md)). Cameras and lights do not use `asset`.

### Camera objects (E11)

Each world should have exactly one **Main Camera** (`camera.main: true`, default id `main`). Extra cameras are added with **Object → Add Camera** or inspector **Add Component**. Eye position is `transform.position`; aim is `transform.rotation` (identity looks along −Z; X/Y/Z = pitch/yaw/roll in degrees). Vertical FOV is `camera.fovDegrees` (default 45). `camera.enabled` is the component (default true). The editor looks through Main with **View → Main Camera** / `V` (toggles free orbit). **View → Cameras** lists extras. Capture writes the current view into the camera you are looking through (or Main). The Main Camera cannot be deleted or have Camera removed.

Legacy `settings.camera` (E5) is still read as a game-view preset (position + look-at target). New worlds author cameras as objects. World files that still have `Target` and omit `Rotation` are migrated on load. Do **not** bump `version`.

Legacy `kind` used the generic `JsonStringEnumConverter<SceneObjectKind>`. New files omit it.

### Mesh placeholder shape (E7)

Optional `shape` on mesh objects. Omit or `cube` (default) keeps the cube placeholder; `sphere` selects a UV-sphere. Existing worlds without the field load unchanged. Do **not** bump `version`. Imported models (E9) ignore the hint and use `asset`. The inspector shows **Primitive Mesh** (shape, layer, effect) or **Mesh** (asset, layer, effect), never both: empty `asset` is the primitive. Each foldout has a component **enabled** checkbox, separate from object **Active** / `render.visible`. JSON uses `JsonStringEnumConverter<MeshShape>`. World files write `Shape = WorldMeshShape.Sphere` only when not cube; scaffolded `WorldObject` includes the property.

### `asset` field

Opaque string. SmashingEditor stores whatever the author types or imports. Each **consumer** maps it to its content system, for example:

| Consumer | Example resolution |
|----------|-------------------|
| SuperSmasher | `Content.Load<Model>(asset)` via MGCB |
| Another project | Addressables key, custom path, etc. |

Empty `asset` → editor and consumers use built-in placeholders (until real assets assigned).

**Recommended naming convention.** For MGCB consumers, the string is the asset's path relative to the content root, with forward slashes and no extension — `props/crate`, not `Content/props/crate.gltf`. That is exactly what `Content.Load` expects, so no translation layer is needed, and it is what the editor's asset resolution (E8) and import (E9) both produce. The convention is a consumer contract, not part of the format: the editor stores the string unchanged either way.

### Sprite sizing

A sprite's world-space size is:

```
width  = (textureWidth  / pixelsPerUnit) * scale.X
height = (textureHeight / pixelsPerUnit) * scale.Y
```

The quad is centered on the origin in XY (extent 1) and faces local −Z. `scale.Z` does not affect sprites. `pixelsPerUnit` comes from the project profile (default **100**). Sampling is `render.filter` — see [Texture filter](#texture-filter). Mesh cubes/spheres use the same centered pivot so the viewport gizmo sits in the volume. Click-to-place on the ground plane stores `GroundY + 0.5` (unit half-extent) so new objects still rest on the floor.

**Worked example.** A 200×100 PNG at `pixelsPerUnit` 100 and scale `(1, 1, 1)` occupies **2 × 1** world units — the art's aspect ratio is preserved. Scale `(0.5, 1, 1)` occupies 1 × 1. A 100×100 PNG at the same PPU occupies 1 × 1 at scale 1, matching the placeholder quad.

An unassigned or missing texture keeps the 1×1 placeholder quad scaled only by `transform.scale`, so layout stays editable without a profile.

Consumers that draw `Content.Load<Texture2D>(asset)` must apply this same formula. A different rule silently misscales every sprite in every world. SuperSmasher's obligation is recorded in [consumers/supersmasher.md](./consumers/supersmasher.md).

### `tags`

Optional string array for consumer-specific filtering (e.g. `"spawn"`, `"collision"`). Editor treats tags as editable metadata; semantics are consumer-defined.

### `parent`

Optional id of another object in the same `objects` list. Omit or null when the object is a scene root. `transform` is **local to the parent**: moving, rotating, or scaling the parent composes through every descendant. World placement is `localTRS * parentWorld` (XNA row-vector order), at any depth. Reparenting preserves world transform. A missing id, a self-parent, or a cycle is a validation error. Do **not** bump `version`.

JSON writes `"parent": "crate_01"` only when set. World files write `Parent = "crate_01"` only when set. `WorldObject.Parent` lives on the shared `SmashingEditor.World` type.

The editor Objects panel is a tree (drag onto a row to parent, onto **(scene)** to unparent). **Object → Parent** parents the rest of the selection to the primary (last selected). Delete removes descendants with the parent. Duplicate remaps `Parent` onto the copies when the parent was also duplicated.

## Validation rules (MVP)

- Supported `version` only (`1` initially).
- Unique `id` per object in `objects`.
- Non-zero scale components.
- At most one Main Camera (`camera.main`).
- Camera FOV must be between 0 and 180 degrees.
- Point/spot `range` must be a positive finite number.
- Each `render.maps` entry must name a parameter.
- Each `render.params` entry must name a parameter.
- `parent`, when set, must be another object's `id`, not self, and must not form a cycle.

## Versioning

Bump `version` in Core for breaking schema changes. Provide `MigrateV1ToV2`-style helpers in Core so editors and consumers upgrade files explicitly.

Each supported version gets its own concrete DTO set registered in `SceneJsonContext`. Migration is explicit mapping code — not reflection over property names — so older files still load in an AOT binary.
