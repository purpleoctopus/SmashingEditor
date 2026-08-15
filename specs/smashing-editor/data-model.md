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

## 2.5D authoring contract

These rules are how SmashingEditor previews a scene. A consumer that wants editor/game parity must apply the same ones. They are generic — nothing here is SuperSmasher-specific.

### `settings.camera`

When present, this is the intended gameplay framing: world-space `position`, look-at `target`, and vertical `fovDegrees`. The editor can look through it (`V` toggles free orbit). A game may copy it into its runtime camera or ignore it. Absence means there is no agreed view, not “use a hidden default”.

### Sprite draw order

Visible sprites are drawn **after** all visible meshes, sorted by:

1. `render.layer` ascending (higher layer on top)
2. Euclidean distance from `transform.position` to the camera, descending (nearer sprite on top when layers match)

Hidden objects (`render.visible == false`) are skipped. The comparer is `SpriteDrawOrder.Compare` in `SmashingEditor.Core`.

### Billboard default

Sprites default to `render.billboard: true`. That is a Y-axis (cylindrical) billboard: the quad stays vertical and yaws to face the camera. `false` uses `transform.rotation` as Euler degrees (X/Y/Z = pitch/yaw/roll). Meshes ignore the flag.

### Ground height

`settings.groundY` is the placement plane. Objects sitting on the floor use `position.y == groundY`. To avoid z-fighting with the ground or overlapping quads, floating decals commonly sit at `groundY + 0.01` or `groundY + 0.1`.

Sprite sizing is owned by E8-T01; see [Sprite sizing](#sprite-sizing) below. Do not invent a second rule here.

## Scene object

```json
{
  "id": "crate_01",
  "kind": "mesh",
  "asset": "Models/crate",
  "transform": {
    "position": { "x": 0, "y": 0, "z": 0 },
    "rotation": { "x": 0, "y": 0, "z": 0 },
    "scale": { "x": 1, "y": 1, "z": 1 }
  },
  "render": {
    "layer": 0,
    "visible": true,
    "billboard": false
  },
  "tags": []
}
```

### `kind` values (MVP)

| Value | Meaning | Editor fallback when the asset cannot be loaded |
|-------|---------|-------------------|
| `mesh` | 3D object | Colored cube |
| `sprite` | 2D element in world space | Colored quad |

From E8 onward the editor renders the real asset and falls back to these shapes only when one is missing or unsupported ([asset-preview.md](./asset-preview.md)).

### Mesh placeholder shape (E7)

Optional `shape` on mesh objects. Omit or `cube` (default) keeps the cube placeholder; `sphere` selects a UV-sphere. Existing worlds without the field load unchanged. Do **not** bump `version`. Imported models (E9) ignore the hint and use `asset`. JSON uses `JsonStringEnumConverter<MeshShape>`. World files write `Shape = WorldMeshShape.Sphere` only when not cube; scaffolded `WorldObject` includes the property.

Serialized as a string-backed enum using the generic `JsonStringEnumConverter<SceneObjectKind>`. New kinds are added to the enum and to the editor's explicit `switch` — never resolved dynamically by type name, which AOT would trim.

### `asset` field

Opaque string. SmashingEditor stores whatever the author types or imports. Each **consumer** maps it to its content system, for example:

| Consumer | Example resolution |
|----------|-------------------|
| SuperSmasher | `Content.Load<Model>(asset)` via MGCB |
| Another project | Addressables key, custom path, etc. |

Empty `asset` → editor and consumers use built-in placeholders (until real assets assigned).

**Recommended naming convention.** For MGCB consumers, the string is the asset's path relative to the content root, with forward slashes and no extension — `props/crate`, not `Content/props/crate.gltf`. That is exactly what `Content.Load` expects, so no translation layer is needed, and it is what the editor's asset resolution (E8) and import (E9) both produce. The convention is a consumer contract, not part of the format: the editor stores the string unchanged either way.

### Sprite sizing

**Undecided — owned by E8-T01.** Whether a sprite's on-screen size comes from `transform.scale` or from its texture's pixel dimensions at a pixels-per-unit ratio must be settled here before real sprite preview is built, and **every consumer must apply the same rule**. A mismatch between editor and game silently misplaces or misscales every sprite in every world.

### `tags`

Optional string array for consumer-specific filtering (e.g. `"spawn"`, `"collision"`). Editor treats tags as editable metadata; semantics are consumer-defined.

## Validation rules (MVP)

- Supported `version` only (`1` initially).
- Unique `id` per object in `objects`.
- Non-zero scale components.
- Known `kind` values only.

## Versioning

Bump `version` in Core for breaking schema changes. Provide `MigrateV1ToV2`-style helpers in Core so editors and consumers upgrade files explicitly.

Each supported version gets its own concrete DTO set registered in `SceneJsonContext`. Migration is explicit mapping code — not reflection over property names — so older files still load in an AOT binary.
