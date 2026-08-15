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

`settings.camera` is optional authoring metadata. SmashingEditor can use it for a “game view” preset (E5). Consumers may ignore it or adopt it as a default gameplay camera.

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

| Value | Meaning | Editor placeholder |
|-------|---------|-------------------|
| `mesh` | 3D object | Colored cube |
| `sprite` | 2D element in world space | Colored quad |

Serialized as a string-backed enum using the generic `JsonStringEnumConverter<SceneObjectKind>`. New kinds are added to the enum and to the editor's explicit `switch` — never resolved dynamically by type name, which AOT would trim.

### `asset` field

Opaque string. SmashingEditor stores whatever the author types. Each **consumer** maps it to its content system, for example:

| Consumer | Example resolution |
|----------|-------------------|
| SuperSmasher | `Content.Load<Model>(asset)` via MGCB |
| Another project | Addressables key, custom path, etc. |

Empty `asset` → editor and consumers use built-in placeholders (until real assets assigned).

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
