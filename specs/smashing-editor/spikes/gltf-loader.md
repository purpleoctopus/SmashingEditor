# Spike — glTF loader (E8-T05)

**Question:** which glTF 2.0 loader should `SmashingEditor.Assets` use, and can MGCB 3.8.5.1 build the same files so a game can load what the editor previews?

**Answer:** a **hand-written** reader over the JSON + binary chunks (source-generated `System.Text.Json`). SharpGLTF is not adopted. MGCB **can** build `.glb`.

## Loader

| Option | Verdict |
|--------|---------|
| SharpGLTF | **Rejected.** The library still fights Native AOT (`UnknownNode` / JSON extras, trimmer noise — [SharpGLTF#287](https://github.com/vpenades/SharpGLTF/issues/287), [#209](https://github.com/vpenades/SharpGLTF/issues/209)). `SmashingEditor.Assets` keeps `IsAotCompatible` and warnings-as-errors. Preview only needs positions, indices, normals, UVs, and one base-color image — not materials, animation, or skins. |
| Hand-written GLB / glTF reader | **Adopted.** `GltfModelLoader` parses the JSON chunk through `AssetJsonContext` and reads accessors as spans. Caps: 250k vertices, 750k indices. Non-triangle primitives and unsupported accessor types are refused. |
| OBJ | Hand-written `ObjModelLoader`. MagicaVoxel vertex colours and `map_Kd`. |

Measured on linux-x64, .NET 10, 2026-08-16:

| Check | Result |
|-------|--------|
| Load sample cube `.glb` | 24 vertices, 36 indices, bounds centered on the origin |
| Load `.gltf` + external `.bin` | Same mesh |
| Truncated / malformed GLB | `InvalidDataException`, placeholder fallback |
| `dotnet build SmashingEditor.Assets` | 0 warnings (`IsAotCompatible`) |

The editor executable is JIT, so a third-party native loader would have been *allowed* in App. It is still the wrong place: loaders belong in Assets, and Assets stays AOT-clean for games that might later reuse it.

## MGCB (MonoGame 3.8.5.1)

```
dotnet exec ~/.nuget/packages/dotnet-mgcb/3.8.5.1/tools/net8.0/any/mgcb.dll Content.mgcb
```

with `/importer:OpenAssetImporter` `/processor:ModelProcessor` `/build:crate.glb` (the sample cube from `GltfSampleWriter`):

**Build 1 succeeded, 0 failed.** Output `crate.xnb` (3383 bytes).

The consumer can ship the same `.glb` the editor previews. No conversion step.

## Status

Spike complete; the reader lives in `SmashingEditor.Assets/GltfModelLoader.cs`. No throwaway harness was kept.
