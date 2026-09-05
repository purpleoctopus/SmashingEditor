using Microsoft.Xna.Framework;
using SmashingEditor.Assets;
using SmashingEditor.Core.Scenes;
using SmashingEditor.WorldCode;

namespace SmashingEditor.App;

/// <summary>
/// Owns the in-memory scene and the only mutation path into it. E4 trusts <see cref="IsDirty"/>
/// to mean "differs from the last successful save", so nothing outside this type may edit objects.
/// An open project keeps a buffer per visited world so switching does not discard edits.
/// </summary>
public sealed class EditorSceneState
{
    private readonly List<OpenWorldBuffer> _buffers = [];
    private readonly List<string> _selectedIds = [];
    private readonly List<SceneObject> _clipboard = [];
    private ColliderEditTarget _colliderEdit;
    private OpenWorldBuffer _active;

    private EditorSceneState(OpenWorldBuffer active)
    {
        _buffers.Add(active);
        _active = active;
    }

    public static EditorSceneState CreateUntitled()
    {
        EditorSceneState state = new(new OpenWorldBuffer
        {
            Scene = SceneData.CreateEmpty("untitled"),
            IsDirty = false
        });
        state._active.Scene.Objects.Add(SceneCameras.CreateMain());
        state._active.SavedJson = SceneSerializer.ToJson(state._active.Scene);
        return state;
    }

    public string Name => _active.Scene.Name;

    public SceneSettings Settings => _active.Scene.Settings;

    public IReadOnlyList<SceneObject> Objects => _active.Scene.Objects;

    public bool IsDirty => _active.IsDirty;

    public bool HasUnsavedChanges => _buffers.Exists(buffer => buffer.IsDirty);

    public int DirtyWorldCount
    {
        get
        {
            int count = 0;
            foreach (OpenWorldBuffer buffer in _buffers)
            {
                if (buffer.IsDirty)
                {
                    count++;
                }
            }

            return count;
        }
    }

    public string? FilePath => _active.FilePath;

    public string? SourceText => _active.SourceText;

    public WorldFileLayout? Layout => _active.Layout;

    public WorldProjectSession? Project { get; private set; }

    internal EditorUndoStack Undo { get; } = new();

    internal bool IsRestoring { get; private set; }

    /// <summary>
    /// Disk Scene compiles plus in-memory worlds that have not been saved yet.
    /// </summary>
    public IReadOnlyList<string> WorldFiles
    {
        get
        {
            List<string> files = [];
            HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
            if (Project is not null)
            {
                foreach (string path in Project.WorldFiles)
                {
                    files.Add(path);
                    seen.Add(path);
                }
            }

            foreach (OpenWorldBuffer buffer in _buffers)
            {
                if (buffer.FilePath is string path && seen.Add(path))
                {
                    files.Add(path);
                }
            }

            return files;
        }
    }

    public SceneData Peek() => _active.Scene;

    public IReadOnlyList<string> SelectedIds
    {
        get
        {
            PruneSelection();
            return _selectedIds;
        }
    }

    public string? SelectedId
    {
        get
        {
            PruneSelection();
            return _selectedIds.Count > 0 ? _selectedIds[^1] : null;
        }
    }

    public int SelectionCount
    {
        get
        {
            PruneSelection();
            return _selectedIds.Count;
        }
    }

    public SceneObject? SelectedObject => SelectedId is string id ? FindById(id) : null;

    public bool HasClipboard => _clipboard.Count > 0;

    public bool TryGetSelectionCentroid(out Vector3Data centroid)
    {
        List<SceneObject> selected = SelectedObjects();
        if (selected.Count == 0)
        {
            centroid = Vector3Data.Zero;
            return false;
        }

        float x = 0f;
        float y = 0f;
        float z = 0f;
        foreach (SceneObject obj in selected)
        {
            Vector3Data p = ObjectTransform.FromXna(ObjectTransform.WorldTranslation(obj, _active.Scene.Objects));
            x += p.X;
            y += p.Y;
            z += p.Z;
        }

        float n = selected.Count;
        centroid = new Vector3Data(x / n, y / n, z / n);
        return true;
    }

    public ColliderEditTarget ColliderEdit
    {
        get
        {
            PruneColliderEdit();
            return _colliderEdit;
        }
    }

    public bool TrySetColliderEdit(ColliderEditTarget target)
    {
        if (target == ColliderEditTarget.None)
        {
            _colliderEdit = ColliderEditTarget.None;
            return true;
        }

        List<SceneObject> selected = SelectedObjects();
        for (int i = 0; i < selected.Count; i++)
        {
            if (target == ColliderEditTarget.Collider && selected[i].Collider is not null)
            {
                _colliderEdit = target;
                return true;
            }

            if (target == ColliderEditTarget.Collider2D && selected[i].Collider2D is not null)
            {
                _colliderEdit = target;
                return true;
            }
        }

        return false;
    }

    public bool TryGetGizmoOrigin(out Vector3Data origin)
    {
        PruneColliderEdit();
        if (_colliderEdit == ColliderEditTarget.Collider
            && TryGetColliderCentroid(ColliderEditTarget.Collider, out origin))
        {
            return true;
        }

        if (_colliderEdit == ColliderEditTarget.Collider2D
            && TryGetColliderCentroid(ColliderEditTarget.Collider2D, out origin))
        {
            return true;
        }

        return TryGetSelectionCentroid(out origin);
    }

    private bool TryGetColliderCentroid(ColliderEditTarget target, out Vector3Data origin)
    {
        origin = Vector3Data.Zero;
        List<SceneObject> selected = SelectedObjects();
        float x = 0f;
        float y = 0f;
        float z = 0f;
        int n = 0;
        for (int i = 0; i < selected.Count; i++)
        {
            SceneObject obj = selected[i];
            Vector3Data? local = target == ColliderEditTarget.Collider
                ? obj.Collider?.Center
                : obj.Collider2D?.Center;
            if (local is not Vector3Data center)
            {
                continue;
            }

            Vector3 world = ColliderGizmos.WorldCenter(obj, center, _active.Scene.Objects);
            x += world.X;
            y += world.Y;
            z += world.Z;
            n++;
        }

        if (n == 0)
        {
            return false;
        }

        origin = new Vector3Data(x / n, y / n, z / n);
        return true;
    }

    private void PruneColliderEdit()
    {
        if (_colliderEdit == ColliderEditTarget.None)
        {
            return;
        }

        List<SceneObject> selected = SelectedObjects();
        for (int i = 0; i < selected.Count; i++)
        {
            if (_colliderEdit == ColliderEditTarget.Collider && selected[i].Collider is not null)
            {
                return;
            }

            if (_colliderEdit == ColliderEditTarget.Collider2D && selected[i].Collider2D is not null)
            {
                return;
            }
        }

        _colliderEdit = ColliderEditTarget.None;
    }

    public bool IsSelected(string id)
    {
        PruneSelection();
        return _selectedIds.Contains(id);
    }

    public SceneObject Place(SceneObjectKind kind, Vector3Data position, MeshShape shape = MeshShape.Cube)
    {
        BeforeMutate();
        string id = NextId(kind);
        SceneObject obj = kind switch
        {
            SceneObjectKind.Mesh => SceneObject.CreateMesh(id, position, shape),
            SceneObjectKind.Sprite => SceneObject.CreateSprite(id, position),
            SceneObjectKind.Camera => SceneObject.CreateCamera(
                id,
                position.Y < 1f ? new Vector3Data(position.X, 5f, position.Z) : position),
            SceneObjectKind.Light => SceneObject.CreateLight(
                id,
                SceneLightKind.Point,
                position.Y < 1f ? new Vector3Data(position.X, 2f, position.Z) : position),
            _ => SceneObject.CreateMesh(id, position, shape)
        };

        _active.Scene.Objects.Add(obj);
        _active.Scene.Metadata.ModifiedUtc = DateTimeOffset.UtcNow;
        ReplaceSelection(id);
        _active.IsDirty = true;
        return obj;
    }

    public SceneObject PlaceLight(SceneLightKind lightKind, Vector3Data position)
    {
        BeforeMutate();
        string id = NextLightId(lightKind);
        float lift = lightKind == SceneLightKind.Directional ? 4f : 2f;
        Vector3Data placed = position.Y < 1f ? new Vector3Data(position.X, lift, position.Z) : position;
        SceneObject obj = SceneObject.CreateLight(id, lightKind, placed);
        _active.Scene.Objects.Add(obj);
        _active.Scene.Metadata.ModifiedUtc = DateTimeOffset.UtcNow;
        ReplaceSelection(id);
        _active.IsDirty = true;
        return obj;
    }

    public SceneObject PlaceImported(SceneObjectKind kind, Vector3Data position, string asset)
    {
        SceneObject obj = Place(kind, position);
        obj.Asset = asset;
        return obj;
    }

    public bool RemoveSelected()
    {
        List<SceneObject> selected = SelectedObjects();
        if (selected.Count == 0)
        {
            return false;
        }

        List<SceneObject> removable = [.. selected.Where(obj => !SceneCameras.IsMain(obj))];
        if (removable.Count == 0)
        {
            return false;
        }

        BeforeMutate();
        HashSet<string> removeIds = new(StringComparer.Ordinal);
        foreach (SceneObject obj in removable)
        {
            removeIds.Add(obj.Id);
            List<SceneObject> descendants = [];
            SceneHierarchy.CollectDescendants(_active.Scene.Objects, obj.Id, descendants);
            foreach (SceneObject child in descendants)
            {
                if (!SceneCameras.IsMain(child))
                {
                    removeIds.Add(child.Id);
                }
            }
        }

        foreach (SceneObject obj in _active.Scene.Objects)
        {
            string? parentId = SceneHierarchy.Normalize(obj.Parent);
            if (parentId is not null && removeIds.Contains(parentId) && !removeIds.Contains(obj.Id))
            {
                Matrix world = ObjectTransform.AuthoredWorldMatrix(obj, _active.Scene.Objects);
                obj.Parent = null;
                ObjectTransform.TryWriteLocalFromWorld(obj, _active.Scene.Objects, world);
            }
        }

        _active.Scene.Objects.RemoveAll(obj => removeIds.Contains(obj.Id));

        _selectedIds.Clear();
        Touch();
        return true;
    }

    public void Select(string? id)
    {
        _selectedIds.Clear();
        if (id is not null && FindById(id) is not null)
        {
            _selectedIds.Add(id);
        }
    }

    public void AddToSelection(string id)
    {
        if (FindById(id) is null)
        {
            return;
        }

        _selectedIds.Remove(id);
        _selectedIds.Add(id);
    }

    public void ToggleSelection(string id)
    {
        if (FindById(id) is null)
        {
            return;
        }

        if (!_selectedIds.Remove(id))
        {
            _selectedIds.Add(id);
        }
    }

    public void SelectMany(IEnumerable<string> ids, bool additive)
    {
        if (!additive)
        {
            _selectedIds.Clear();
        }

        foreach (string id in ids)
        {
            if (FindById(id) is null)
            {
                continue;
            }

            _selectedIds.Remove(id);
            _selectedIds.Add(id);
        }
    }

    public void SelectAll()
    {
        _selectedIds.Clear();
        foreach (SceneObject obj in _active.Scene.Objects)
        {
            _selectedIds.Add(obj.Id);
        }
    }

    public void CycleSelection(int direction)
    {
        if (_active.Scene.Objects.Count == 0)
        {
            _selectedIds.Clear();
            return;
        }

        int current = SelectedId is string id
            ? _active.Scene.Objects.FindIndex(o => o.Id == id)
            : -1;

        int count = _active.Scene.Objects.Count;
        int next = current < 0
            ? (direction >= 0 ? 0 : count - 1)
            : ((current + direction) % count + count) % count;

        ReplaceSelection(_active.Scene.Objects[next].Id);
    }

    public bool TryNudgeSelected(float dx, float dy, float dz)
    {
        List<SceneObject> selected = SelectedObjects();
        if (selected.Count == 0)
        {
            return false;
        }

        BeforeMutate();
        foreach (SceneObject obj in selected)
        {
            if (!SceneHierarchy.IsSelectionRoot(obj, _active.Scene.Objects, _selectedIds))
            {
                continue;
            }

            Matrix world = ObjectTransform.AuthoredWorldMatrix(obj, _active.Scene.Objects);
            world.Translation += new Vector3(dx, dy, dz);
            ObjectTransform.TryWriteLocalPositionFromWorld(obj, _active.Scene.Objects, world);
        }

        Touch();
        return true;
    }

    public bool TrySetObjectPosition(string id, Vector3Data position, string? coalesceKey = null)
    {
        SceneObject? obj = FindById(id);
        if (obj is null)
        {
            return false;
        }

        BeforeMutate(coalesceKey);
        obj.Transform.Position = position;
        Touch();
        return true;
    }

    public bool TrySetObjectRotation(string id, Vector3Data rotation, string? coalesceKey = null)
    {
        SceneObject? obj = FindById(id);
        if (obj is null)
        {
            return false;
        }

        BeforeMutate(coalesceKey);
        obj.Transform.Rotation = rotation;
        Touch();
        return true;
    }

    public bool TrySetObjectScale(string id, Vector3Data scale, string? coalesceKey = null)
    {
        SceneObject? obj = FindById(id);
        if (obj is null || scale.X == 0f || scale.Y == 0f || scale.Z == 0f)
        {
            return false;
        }

        BeforeMutate(coalesceKey);
        obj.Transform.Scale = scale;
        Touch();
        return true;
    }

    public bool TrySetSelectedPosition(Vector3Data position, string? coalesceKey = null)
    {
        return ForEachSelected(obj => obj.Transform.Position = position, coalesceKey);
    }

    public bool TrySetSelectedAsset(string asset, string? coalesceKey = null)
    {
        return ForEachSelected(obj => obj.Asset = asset, coalesceKey);
    }

    public bool TrySetSelectedEffect(string? effect, string? coalesceKey = null)
    {
        string? trimmed = string.IsNullOrWhiteSpace(effect) ? null : effect.Trim();
        return ForEachSelected(obj => obj.Render.Effect = trimmed, coalesceKey);
    }

    public bool TrySetSelectedMaps(List<EffectMapBinding>? maps)
    {
        List<EffectMapBinding>? copy = maps is { Count: > 0 }
            ? [.. maps.Select(map => new EffectMapBinding { Parameter = map.Parameter, Asset = map.Asset })]
            : null;
        return ForEachSelected(obj => obj.Render.Maps = copy, "inspector-maps");
    }

    public bool TrySetSelectedParams(List<EffectParamBinding>? parameters)
    {
        List<EffectParamBinding>? copy = parameters is { Count: > 0 }
            ? [.. parameters.Select(parameter => new EffectParamBinding { Name = parameter.Name, Value = [.. parameter.Value] })]
            : null;
        return ForEachSelected(obj => obj.Render.Params = copy, "inspector-params");
    }

    public bool TrySetSelectedRotation(Vector3Data rotation, string? coalesceKey = null)
    {
        return ForEachSelected(obj => obj.Transform.Rotation = rotation, coalesceKey);
    }

    public bool TrySetSelectedScale(Vector3Data scale, string? coalesceKey = null)
    {
        if (scale.X == 0f || scale.Y == 0f || scale.Z == 0f)
        {
            return false;
        }

        return ForEachSelected(obj => obj.Transform.Scale = scale, coalesceKey);
    }

    public bool TrySetSelectedShape(MeshShape shape)
    {
        if (!Enum.IsDefined(shape))
        {
            return false;
        }

        return ForEachSelected(obj =>
        {
            if (obj.Mesh is not null)
            {
                obj.Shape = shape;
            }
        });
    }

    public bool TrySetSelectedKind(SceneObjectKind kind)
    {
        if (!Enum.IsDefined(kind) || kind == SceneObjectKind.None)
        {
            return false;
        }

        if (kind != SceneObjectKind.Camera
            && SelectedObjects().Exists(SceneCameras.IsMain))
        {
            return false;
        }

        return ForEachSelected(obj => ApplyRendererKind(obj, kind));
    }

    private static void ApplyRendererKind(SceneObject obj, SceneObjectKind kind)
    {
        if (kind == SceneObjectKind.Sprite)
        {
            obj.Sprite ??= new SpriteData();
            obj.Mesh = null;
            obj.Render.Billboard = true;
            obj.Render.Enabled = true;
            obj.Sprite.Enabled = true;
            return;
        }

        if (kind == SceneObjectKind.Mesh)
        {
            obj.Mesh ??= new MeshData();
            obj.Sprite = null;
            obj.Render.Billboard = false;
            obj.Render.Enabled = true;
            obj.Mesh.Enabled = true;
            return;
        }

        if (kind == SceneObjectKind.Camera)
        {
            obj.Camera ??= new CameraData();
            return;
        }

        if (kind == SceneObjectKind.Light)
        {
            obj.Light ??= new LightData();
        }
    }

    public bool TrySetSelectedVisible(bool visible)
    {
        return ForEachSelected(obj => obj.Render.Visible = visible);
    }

    public bool TrySetSelectedRendererEnabled(bool enabled)
    {
        return ForEachSelected(obj =>
        {
            if (SceneComponents.HasRenderer(obj))
            {
                SceneComponents.SetRendererEnabled(obj, enabled);
            }
        });
    }

    public bool TrySetSelectedLightEnabled(bool enabled)
    {
        return ForEachSelected(obj =>
        {
            if (obj.Light is null)
            {
                return;
            }

            obj.Light.Enabled = enabled;
        });
    }

    public bool TrySetSelectedCameraEnabled(bool enabled)
    {
        return ForEachSelected(obj =>
        {
            if (obj.Camera is null)
            {
                return;
            }

            obj.Camera.Enabled = enabled;
        });
    }

    public bool TrySetSelectedColliderEnabled(bool enabled)
    {
        return ForEachSelected(obj =>
        {
            if (obj.Collider is null)
            {
                return;
            }

            obj.Collider.Enabled = enabled;
        });
    }

    public bool TrySetSelectedCollider2DEnabled(bool enabled)
    {
        return ForEachSelected(obj =>
        {
            if (obj.Collider2D is null)
            {
                return;
            }

            obj.Collider2D.Enabled = enabled;
        });
    }

    public bool TrySetSelectedColliderKind(SceneColliderKind kind)
    {
        if (!Enum.IsDefined(kind))
        {
            return false;
        }

        return ForEachSelected(obj =>
        {
            if (obj.Collider is null)
            {
                return;
            }

            obj.Collider.Kind = kind;
        });
    }

    public bool TrySetSelectedCollider2DKind(SceneCollider2DKind kind)
    {
        if (!Enum.IsDefined(kind))
        {
            return false;
        }

        return ForEachSelected(obj =>
        {
            if (obj.Collider2D is null)
            {
                return;
            }

            obj.Collider2D.Kind = kind;
        });
    }

    public bool TrySetSelectedColliderCenter(Vector3Data center, string? coalesceKey = null)
    {
        return ForEachSelected(obj =>
        {
            if (obj.Collider is null)
            {
                return;
            }

            obj.Collider.Center = center;
        }, coalesceKey);
    }

    public bool TrySetSelectedColliderSize(Vector3Data size, string? coalesceKey = null)
    {
        return ForEachSelected(obj =>
        {
            if (obj.Collider is null)
            {
                return;
            }

            obj.Collider.Size = size;
        }, coalesceKey);
    }

    public bool TrySetSelectedColliderRadius(float radius, string? coalesceKey = null)
    {
        return ForEachSelected(obj =>
        {
            if (obj.Collider is null)
            {
                return;
            }

            obj.Collider.Radius = radius;
        }, coalesceKey);
    }

    public bool TrySetSelectedColliderIsTrigger(bool isTrigger)
    {
        return ForEachSelected(obj =>
        {
            if (obj.Collider is null)
            {
                return;
            }

            obj.Collider.IsTrigger = isTrigger;
        });
    }

    public bool TrySetColliderCenter(string id, Vector3Data center, string? coalesceKey = null)
    {
        SceneObject? obj = FindById(id);
        if (obj?.Collider is null)
        {
            return false;
        }

        BeforeMutate(coalesceKey);
        obj.Collider.Center = center;
        Touch();
        return true;
    }

    public bool TrySetColliderSize(string id, Vector3Data size, string? coalesceKey = null)
    {
        SceneObject? obj = FindById(id);
        if (obj?.Collider is null)
        {
            return false;
        }

        BeforeMutate(coalesceKey);
        obj.Collider.Size = size;
        Touch();
        return true;
    }

    public bool TrySetColliderRadius(string id, float radius, string? coalesceKey = null)
    {
        SceneObject? obj = FindById(id);
        if (obj?.Collider is null)
        {
            return false;
        }

        BeforeMutate(coalesceKey);
        obj.Collider.Radius = radius;
        Touch();
        return true;
    }

    public bool TrySetCollider2DCenter(string id, Vector3Data center, string? coalesceKey = null)
    {
        SceneObject? obj = FindById(id);
        if (obj?.Collider2D is null)
        {
            return false;
        }

        BeforeMutate(coalesceKey);
        obj.Collider2D.Center = center;
        Touch();
        return true;
    }

    public bool TrySetCollider2DSize(string id, Vector3Data size, string? coalesceKey = null)
    {
        SceneObject? obj = FindById(id);
        if (obj?.Collider2D is null)
        {
            return false;
        }

        BeforeMutate(coalesceKey);
        obj.Collider2D.Size = size;
        Touch();
        return true;
    }

    public bool TrySetCollider2DRadius(string id, float radius, string? coalesceKey = null)
    {
        SceneObject? obj = FindById(id);
        if (obj?.Collider2D is null)
        {
            return false;
        }

        BeforeMutate(coalesceKey);
        obj.Collider2D.Radius = radius;
        Touch();
        return true;
    }

    public bool TrySetSelectedCollider2DCenter(Vector3Data center, string? coalesceKey = null)
    {
        return ForEachSelected(obj =>
        {
            if (obj.Collider2D is null)
            {
                return;
            }

            obj.Collider2D.Center = center;
        }, coalesceKey);
    }

    public bool TrySetSelectedCollider2DSize(Vector3Data size, string? coalesceKey = null)
    {
        return ForEachSelected(obj =>
        {
            if (obj.Collider2D is null)
            {
                return;
            }

            obj.Collider2D.Size = size;
        }, coalesceKey);
    }

    public bool TrySetSelectedCollider2DRadius(float radius, string? coalesceKey = null)
    {
        return ForEachSelected(obj =>
        {
            if (obj.Collider2D is null)
            {
                return;
            }

            obj.Collider2D.Radius = radius;
        }, coalesceKey);
    }

    public bool TrySetSelectedCollider2DIsTrigger(bool isTrigger)
    {
        return ForEachSelected(obj =>
        {
            if (obj.Collider2D is null)
            {
                return;
            }

            obj.Collider2D.IsTrigger = isTrigger;
        });
    }

    public bool TryAddComponent(AddableComponent component)
    {
        if (!Enum.IsDefined(component))
        {
            return false;
        }

        return ForEachSelected(obj => AddComponent(obj, component));
    }

    public bool TryRemoveComponent(AddableComponent component)
    {
        if (!Enum.IsDefined(component))
        {
            return false;
        }

        if (component == AddableComponent.Camera
            && SelectedObjects().Exists(SceneCameras.IsMain))
        {
            return false;
        }

        return ForEachSelected(obj => RemoveComponent(obj, component));
    }

    private static void AddComponent(SceneObject obj, AddableComponent component)
    {
        switch (component)
        {
            case AddableComponent.PrimitiveMesh:
                if (SceneComponents.HasRenderer(obj))
                {
                    return;
                }

                obj.Mesh = new MeshData();
                obj.Asset = string.Empty;
                obj.Render.Billboard = false;
                SceneComponents.SetRendererEnabled(obj, true);
                break;
            case AddableComponent.Mesh:
                if (SceneComponents.HasRenderer(obj))
                {
                    return;
                }

                obj.Mesh = new MeshData();
                obj.Render.Billboard = false;
                SceneComponents.SetRendererEnabled(obj, true);
                break;
            case AddableComponent.Sprite:
                if (SceneComponents.HasRenderer(obj))
                {
                    return;
                }

                obj.Sprite = new SpriteData();
                obj.Render.Billboard = true;
                SceneComponents.SetRendererEnabled(obj, true);
                break;
            case AddableComponent.Light:
                obj.Light ??= new LightData();
                break;
            case AddableComponent.Camera:
                obj.Camera ??= new CameraData();
                break;
            case AddableComponent.Collider:
                obj.Collider ??= new ColliderData();
                break;
            case AddableComponent.Collider2D:
                obj.Collider2D ??= new Collider2DData();
                break;
        }
    }

    private static void RemoveComponent(SceneObject obj, AddableComponent component)
    {
        switch (component)
        {
            case AddableComponent.PrimitiveMesh:
            case AddableComponent.Mesh:
                obj.Mesh = null;
                obj.Asset = obj.Sprite is null ? string.Empty : obj.Asset;
                obj.Shape = MeshShape.Cube;
                break;
            case AddableComponent.Sprite:
                obj.Sprite = null;
                obj.Render.Billboard = false;
                obj.Render.Filter = SpriteFilter.Point;
                obj.Asset = obj.Mesh is null ? string.Empty : obj.Asset;
                break;
            case AddableComponent.Light:
                obj.Light = null;
                break;
            case AddableComponent.Camera:
                if (!SceneCameras.IsMain(obj))
                {
                    obj.Camera = null;
                }

                break;
            case AddableComponent.Collider:
                obj.Collider = null;
                break;
            case AddableComponent.Collider2D:
                obj.Collider2D = null;
                break;
        }
    }

    public bool TrySetVisible(string id, bool visible)
    {
        SceneObject? obj = FindById(id);
        if (obj is null)
        {
            return false;
        }

        BeforeMutate();
        obj.Render.Visible = visible;
        Touch();
        return true;
    }

    public bool TrySetSelectedBillboard(bool billboard)
    {
        return ForEachSelected(obj =>
        {
            if (obj.Sprite is not null)
            {
                obj.Render.Billboard = billboard;
            }
        });
    }

    public bool TrySetSelectedFilter(SpriteFilter filter)
    {
        if (!Enum.IsDefined(filter))
        {
            return false;
        }

        return ForEachSelected(obj =>
        {
            if (obj.Sprite is not null)
            {
                obj.Render.Filter = filter;
            }
        });
    }

    public bool TrySetSelectedTags(IReadOnlyList<string> tags)
    {
        return ForEachSelected(obj =>
        {
            obj.Tags.Clear();
            obj.Tags.AddRange(tags);
        });
    }

    public bool TrySetSelectedLayer(int layer, string? coalesceKey = null)
    {
        return ForEachSelected(obj => obj.Render.Layer = layer, coalesceKey);
    }

    public bool TryToggleSelectedBillboard()
    {
        SceneObject? selected = SelectedObject;
        if (selected is null || selected.Sprite is null)
        {
            return false;
        }

        return TrySetSelectedBillboard(!selected.Render.Billboard);
    }

    public bool TrySnapSelectedY(float offsetFromGround)
    {
        float y = _active.Scene.Settings.GroundY + offsetFromGround;
        List<SceneObject> selected = SelectedObjects();
        if (selected.Count == 0)
        {
            return false;
        }

        BeforeMutate();
        foreach (SceneObject obj in selected)
        {
            if (!SceneHierarchy.IsSelectionRoot(obj, _active.Scene.Objects, _selectedIds))
            {
                continue;
            }

            Matrix world = ObjectTransform.AuthoredWorldMatrix(obj, _active.Scene.Objects);
            Vector3 translation = world.Translation;
            if (obj.Mesh is not null || obj.Sprite is not null)
            {
                translation.Y += y - ObjectTransform.AuthoredMinY(obj, _active.Scene.Objects);
            }
            else
            {
                translation.Y = y;
            }

            world.Translation = translation;
            ObjectTransform.TryWriteLocalPositionFromWorld(obj, _active.Scene.Objects, world);
        }

        Touch();
        return true;
    }

    public bool TrySetSelectedParent(string? parentId)
    {
        List<SceneObject> selected = SelectedObjects();
        if (selected.Count == 0)
        {
            return false;
        }

        string? next = SceneHierarchy.Normalize(parentId);
        bool any = false;
        foreach (SceneObject obj in selected)
        {
            if (CanAssignParent(obj, next))
            {
                any = true;
                break;
            }
        }

        if (!any)
        {
            return false;
        }

        BeforeMutate();
        foreach (SceneObject obj in selected)
        {
            AssignParent(obj, next);
        }

        Touch();
        return true;
    }

    public bool TrySetObjectParent(string id, string? parentId)
    {
        SceneObject? obj = FindById(id);
        if (obj is null || !CanAssignParent(obj, parentId))
        {
            return false;
        }

        BeforeMutate();
        AssignParent(obj, parentId);
        Touch();
        return true;
    }

    public bool TryParentSelectionToPrimary()
    {
        List<SceneObject> selected = SelectedObjects();
        if (selected.Count < 2)
        {
            return false;
        }

        string parentId = selected[^1].Id;
        bool any = false;
        for (int i = 0; i < selected.Count - 1; i++)
        {
            if (CanAssignParent(selected[i], parentId))
            {
                any = true;
                break;
            }
        }

        if (!any)
        {
            return false;
        }

        BeforeMutate();
        for (int i = 0; i < selected.Count - 1; i++)
        {
            AssignParent(selected[i], parentId);
        }

        Touch();
        return true;
    }

    public bool TryUnparentSelected()
    {
        List<SceneObject> selected = SelectedObjects();
        bool any = false;
        foreach (SceneObject obj in selected)
        {
            if (SceneHierarchy.Normalize(obj.Parent) is not null)
            {
                any = true;
                break;
            }
        }

        if (!any)
        {
            return false;
        }

        BeforeMutate();
        foreach (SceneObject obj in selected)
        {
            AssignParent(obj, null);
        }

        Touch();
        return true;
    }

    public bool TrySetObjectLocalPositionFromWorld(string id, Matrix world, string? coalesceKey = null)
    {
        SceneObject? obj = FindById(id);
        if (obj is null)
        {
            return false;
        }

        if (!ObjectTransform.TryLocalPositionFromWorld(obj, _active.Scene.Objects, world, out Vector3Data position))
        {
            return false;
        }

        BeforeMutate(coalesceKey);
        obj.Transform.Position = position;
        Touch();
        return true;
    }

    public bool TrySetObjectLocalFromWorld(
        string id,
        Matrix world,
        string? coalesceKey = null,
        Vector3Data? nearestRotation = null)
    {
        SceneObject? obj = FindById(id);
        if (obj is null)
        {
            return false;
        }

        if (!ObjectTransform.TryLocalFromWorld(
                obj,
                _active.Scene.Objects,
                world,
                out Vector3Data position,
                out Vector3Data rotation,
                out Vector3Data scale,
                nearestRotation ?? obj.Transform.Rotation))
        {
            return false;
        }

        BeforeMutate(coalesceKey);
        obj.Transform.Position = position;
        obj.Transform.Rotation = rotation;
        obj.Transform.Scale = scale;
        Touch();
        return true;
    }

    private bool CanAssignParent(SceneObject obj, string? parentId)
    {
        string? next = SceneHierarchy.Normalize(parentId);
        string? current = SceneHierarchy.Normalize(obj.Parent);
        if (string.Equals(current, next, StringComparison.Ordinal))
        {
            return false;
        }

        if (next is null)
        {
            return true;
        }

        if (string.Equals(next, obj.Id, StringComparison.Ordinal) || FindById(next) is null)
        {
            return false;
        }

        return !SceneHierarchy.CreatesCycle(_active.Scene.Objects, obj.Id, next);
    }

    private void AssignParent(SceneObject obj, string? parentId)
    {
        string? next = SceneHierarchy.Normalize(parentId);
        if (!CanAssignParent(obj, next))
        {
            return;
        }

        string? previous = SceneHierarchy.Normalize(obj.Parent);
        Matrix world = ObjectTransform.AuthoredWorldMatrix(obj, _active.Scene.Objects);
        obj.Parent = next;
        if (!ObjectTransform.TryWriteLocalFromWorld(obj, _active.Scene.Objects, world))
        {
            obj.Parent = previous;
        }
    }

    public int DuplicateSelected(float offsetX = 1f) => CloneSelection(SelectedObjects(), offsetX);

    public void CopySelected()
    {
        _clipboard.Clear();
        foreach (SceneObject obj in SelectedObjects())
        {
            _clipboard.Add(obj.Clone());
        }
    }

    public int PasteClipboard(float offsetX = 1f) => CloneSelection(_clipboard, offsetX);

    public bool TryRenameObject(string id, string newId)
    {
        if (!TryValidateObjectId(newId, out string trimmed))
        {
            return false;
        }

        SceneObject? obj = FindById(id);
        if (obj is null)
        {
            return false;
        }

        if (string.Equals(obj.Id, trimmed, StringComparison.Ordinal))
        {
            return true;
        }

        if (FindById(trimmed) is not null)
        {
            return false;
        }

        BeforeMutate();
        int index = _selectedIds.IndexOf(id);
        SceneHierarchy.RewriteParentIds(_active.Scene.Objects, obj.Id, trimmed);
        obj.Id = trimmed;
        if (index >= 0)
        {
            _selectedIds[index] = trimmed;
        }

        Touch();
        return true;
    }

    public void SetGroundY(float groundY)
    {
        BeforeMutate();
        _active.Scene.Settings.GroundY = groundY;
        Touch();
    }

    public bool TrySetSelectedLightKind(SceneLightKind kind)
    {
        if (!Enum.IsDefined(kind))
        {
            return false;
        }

        return ForEachSelected(obj =>
        {
            if (!SceneLights.IsLight(obj))
            {
                return;
            }

            obj.Light ??= new LightData();
            obj.Light.Kind = kind;
            LightData defaults = new();
            if (kind == SceneLightKind.Directional)
            {
                obj.Light.Range = defaults.Range;
            }

            if (kind != SceneLightKind.Spot)
            {
                obj.Light.InnerConeDegrees = defaults.InnerConeDegrees;
                obj.Light.OuterConeDegrees = defaults.OuterConeDegrees;
            }
        });
    }

    public bool TrySetSelectedLightColor(Vector3Data color, string? coalesceKey = null)
    {
        return ForEachSelected(obj =>
        {
            if (!SceneLights.IsLight(obj))
            {
                return;
            }

            obj.Light ??= new LightData();
            obj.Light.Color = color;
        }, coalesceKey);
    }

    public bool TrySetSelectedLightIntensity(float intensity, string? coalesceKey = null)
    {
        if (!float.IsFinite(intensity) || intensity < 0f)
        {
            return false;
        }

        return ForEachSelected(obj =>
        {
            if (!SceneLights.IsLight(obj))
            {
                return;
            }

            obj.Light ??= new LightData();
            obj.Light.Intensity = intensity;
        }, coalesceKey);
    }

    public bool TrySetSelectedLightRange(float range, string? coalesceKey = null)
    {
        if (!float.IsFinite(range) || range <= 0f)
        {
            return false;
        }

        return ForEachSelected(obj =>
        {
            if (!SceneLights.IsLight(obj))
            {
                return;
            }

            obj.Light ??= new LightData();
            obj.Light.Range = range;
        }, coalesceKey);
    }

    public bool TrySetSelectedLightInnerCone(float degrees, string? coalesceKey = null)
    {
        if (!float.IsFinite(degrees) || degrees <= 0f)
        {
            return false;
        }

        return ForEachSelected(obj =>
        {
            if (!SceneLights.IsLight(obj))
            {
                return;
            }

            obj.Light ??= new LightData();
            obj.Light.InnerConeDegrees = degrees;
        }, coalesceKey);
    }

    public bool TrySetSelectedLightOuterCone(float degrees, string? coalesceKey = null)
    {
        if (!float.IsFinite(degrees) || degrees <= 0f)
        {
            return false;
        }

        return ForEachSelected(obj =>
        {
            if (!SceneLights.IsLight(obj))
            {
                return;
            }

            obj.Light ??= new LightData();
            obj.Light.OuterConeDegrees = degrees;
        }, coalesceKey);
    }

    public bool TrySetSelectedLightShadowType(LightShadowType type)
    {
        if (!Enum.IsDefined(type))
        {
            return false;
        }

        return ForEachSelected(obj =>
        {
            if (!SceneLights.IsLight(obj))
            {
                return;
            }

            obj.Light ??= new LightData();
            obj.Light.ShadowType = type;
        });
    }

    public bool TrySetSelectedLightShadowColor(Vector3Data color, string? coalesceKey = null)
    {
        return ForEachSelected(obj =>
        {
            if (!SceneLights.IsLight(obj))
            {
                return;
            }

            obj.Light ??= new LightData();
            obj.Light.ShadowColor = color;
        }, coalesceKey);
    }

    public bool TrySetSelectedLightShadowStrength(float strength, string? coalesceKey = null)
    {
        if (!float.IsFinite(strength))
        {
            return false;
        }

        return ForEachSelected(obj =>
        {
            if (!SceneLights.IsLight(obj))
            {
                return;
            }

            obj.Light ??= new LightData();
            obj.Light.ShadowStrength = Math.Clamp(strength, 0f, 1f);
        }, coalesceKey);
    }

    public bool TrySetSelectedLightShadowResolution(int resolution)
    {
        int clamped = SceneShadows.ClampResolution(resolution);
        return ForEachSelected(obj =>
        {
            if (!SceneLights.IsLight(obj))
            {
                return;
            }

            obj.Light ??= new LightData();
            obj.Light.ShadowResolution = clamped;
        });
    }

    public bool TrySetSelectedLightShadowBias(float bias, string? coalesceKey = null)
    {
        if (!float.IsFinite(bias) || bias < 0f)
        {
            return false;
        }

        return ForEachSelected(obj =>
        {
            if (!SceneLights.IsLight(obj))
            {
                return;
            }

            obj.Light ??= new LightData();
            obj.Light.ShadowBias = bias;
        }, coalesceKey);
    }

    public bool TrySetSelectedLightShadowNormalBias(float bias, string? coalesceKey = null)
    {
        if (!float.IsFinite(bias) || bias < 0f)
        {
            return false;
        }

        return ForEachSelected(obj =>
        {
            if (!SceneLights.IsLight(obj))
            {
                return;
            }

            obj.Light ??= new LightData();
            obj.Light.ShadowNormalBias = bias;
        }, coalesceKey);
    }

    public bool TrySetSelectedLightShadowNearPlane(float nearPlane, string? coalesceKey = null)
    {
        if (!float.IsFinite(nearPlane) || nearPlane <= 0f)
        {
            return false;
        }

        return ForEachSelected(obj =>
        {
            if (!SceneLights.IsLight(obj))
            {
                return;
            }

            obj.Light ??= new LightData();
            obj.Light.ShadowNearPlane = Math.Clamp(nearPlane, 0.05f, 50f);
        }, coalesceKey);
    }

    public bool TrySetCameraPreset(CameraSettings preset, bool overwrite, string? cameraId = null)
    {
        SceneObject? camera = cameraId is string id
            ? FindById(id)
            : SceneCameras.FindMain(_active.Scene.Objects);
        if (camera is not null && !SceneCameras.IsCamera(camera))
        {
            return false;
        }

        if (camera is not null && !overwrite && cameraId is null && _active.Scene.Settings.Camera is not null)
        {
            return false;
        }

        BeforeMutate();
        if (camera is null)
        {
            camera = SceneCameras.CreateMain();
            _active.Scene.Objects.Insert(0, camera);
        }

        SceneCameras.ApplySettings(camera, preset);
        _active.Scene.Settings.Camera = null;
        Touch();
        return true;
    }

    public bool TrySetSelectedFov(float fovDegrees, string? coalesceKey = null)
    {
        if (!float.IsFinite(fovDegrees) || fovDegrees <= 0f || fovDegrees >= 180f)
        {
            return false;
        }

        return ForEachSelected(obj =>
        {
            if (!SceneCameras.IsCamera(obj))
            {
                return;
            }

            obj.Camera ??= new CameraData();
            obj.Camera.FovDegrees = fovDegrees;
        }, coalesceKey);
    }

    public bool TrySetMainCamera(string id)
    {
        SceneObject? camera = FindById(id);
        if (camera is null || !SceneCameras.IsCamera(camera) || SceneCameras.IsMain(camera))
        {
            return false;
        }

        BeforeMutate();
        for (int i = 0; i < _active.Scene.Objects.Count; i++)
        {
            SceneObject obj = _active.Scene.Objects[i];
            if (obj.Camera is null)
            {
                continue;
            }

            obj.Camera.Main = string.Equals(obj.Id, id, StringComparison.Ordinal);
        }

        camera.Camera ??= new CameraData();
        camera.Camera.Main = true;
        Touch();
        return true;
    }

    private void Touch()
    {
        _active.Scene.Metadata.ModifiedUtc = DateTimeOffset.UtcNow;
        _active.IsDirty = true;
    }

    /// <summary>
    /// Updates <see cref="SceneObject.Asset"/> on every open world after a file or folder under
    /// <c>assetRoot</c> moved or was renamed. Unvisited project worlds are loaded into buffers.
    /// The world files are marked dirty; they are not written until save.
    /// </summary>
    public int RetargetAssets(string sourceRelative, string destinationRelative, bool isDirectory)
    {
        string from = AssetPathSafety.ToForwardSlashes(sourceRelative).Trim('/');
        string to = AssetPathSafety.ToForwardSlashes(destinationRelative).Trim('/');
        if (from.Length == 0 || string.Equals(from, to, StringComparison.OrdinalIgnoreCase))
        {
            return 0;
        }

        EnsureProjectWorldsBuffered();
        if (CountAssetMatches(_active.Scene, sourceRelative, destinationRelative, isDirectory) > 0)
        {
            BeforeMutate();
        }

        int updated = 0;
        foreach (OpenWorldBuffer buffer in _buffers)
        {
            int count = RewriteSceneAssets(buffer.Scene, sourceRelative, destinationRelative, isDirectory);
            if (count == 0)
            {
                continue;
            }

            buffer.Scene.Metadata.ModifiedUtc = DateTimeOffset.UtcNow;
            buffer.IsDirty = true;
            updated += count;
        }

        return updated;
    }

    private void EnsureProjectWorldsBuffered()
    {
        foreach (string path in WorldFiles)
        {
            if (FindBuffer(path) is not null || !File.Exists(path))
            {
                continue;
            }

            try
            {
                WorldReadResult read = WorldPersistence.Open(path);
                _buffers.Add(BufferFrom(read, path, dirty: false));
            }
            catch (Exception exception) when (
                exception is WorldCodeFormatException or IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    private static int CountAssetMatches(
        SceneData scene,
        string sourceRelative,
        string destinationRelative,
        bool isDirectory)
    {
        int count = 0;
        foreach (SceneObject obj in scene.Objects)
        {
            if (!string.Equals(
                    obj.Asset,
                    AssetBrowser.RewriteAsset(obj.Asset, sourceRelative, destinationRelative, isDirectory),
                    StringComparison.Ordinal))
            {
                count++;
            }

            if (!string.IsNullOrWhiteSpace(obj.Render.Effect)
                && !string.Equals(
                    obj.Render.Effect,
                    AssetBrowser.RewriteAsset(obj.Render.Effect, sourceRelative, destinationRelative, isDirectory),
                    StringComparison.Ordinal))
            {
                count++;
            }

            if (obj.Render.Maps is { Count: > 0 } maps)
            {
                for (int i = 0; i < maps.Count; i++)
                {
                    if (!string.Equals(
                            maps[i].Asset,
                            AssetBrowser.RewriteAsset(maps[i].Asset, sourceRelative, destinationRelative, isDirectory),
                            StringComparison.Ordinal))
                    {
                        count++;
                    }
                }
            }
        }

        return count;
    }

    private static int RewriteSceneAssets(
        SceneData scene,
        string sourceRelative,
        string destinationRelative,
        bool isDirectory)
    {
        int count = 0;
        foreach (SceneObject obj in scene.Objects)
        {
            string rewritten = AssetBrowser.RewriteAsset(obj.Asset, sourceRelative, destinationRelative, isDirectory);
            if (!string.Equals(obj.Asset, rewritten, StringComparison.Ordinal))
            {
                obj.Asset = rewritten;
                count++;
            }

            string? effect = obj.Render.Effect;
            if (!string.IsNullOrWhiteSpace(effect))
            {
                string nextEffect = AssetBrowser.RewriteAsset(effect, sourceRelative, destinationRelative, isDirectory);
                if (!string.Equals(effect, nextEffect, StringComparison.Ordinal))
                {
                    obj.Render.Effect = nextEffect;
                    count++;
                }
            }

            if (obj.Render.Maps is { Count: > 0 } maps)
            {
                for (int i = 0; i < maps.Count; i++)
                {
                    string nextMap = AssetBrowser.RewriteAsset(maps[i].Asset, sourceRelative, destinationRelative, isDirectory);
                    if (!string.Equals(maps[i].Asset, nextMap, StringComparison.Ordinal))
                    {
                        maps[i].Asset = nextMap;
                        count++;
                    }
                }
            }
        }

        return count;
    }

    private void BeforeMutate(string? coalesceKey = null) => Undo.Record(this, coalesceKey);

    internal string CaptureJson() => SceneSerializer.ToJson(_active.Scene);

    internal void Restore(string json, IReadOnlyList<string> selectedIds)
    {
        IsRestoring = true;
        try
        {
            _active.Scene = SceneSerializer.FromJson(json);
            _selectedIds.Clear();
            foreach (string id in selectedIds)
            {
                if (FindById(id) is not null)
                {
                    _selectedIds.Add(id);
                }
            }

            _active.IsDirty = json != _active.SavedJson;
        }
        finally
        {
            IsRestoring = false;
        }
    }

    public void LoadWorld(WorldReadResult result, string filePath, WorldProjectSession? project = null)
    {
        Undo.Clear();
        Project = project;
        _buffers.Clear();
        OpenWorldBuffer buffer = BufferFrom(result, filePath, dirty: false);
        _buffers.Add(buffer);
        _active = buffer;
        _selectedIds.Clear();
    }

    public void LoadOpen(WorldOpenResult opened) =>
        LoadWorld(opened.Read, opened.FilePath, opened.Project);

    public void AddDraftWorld(WorldReadResult result, string filePath)
    {
        string fullPath = Path.GetFullPath(filePath);
        if (ContainsWorld(fullPath))
        {
            throw new WorldCodeFormatException(fullPath, 0, "World already open in this project.");
        }

        OpenWorldBuffer buffer = BufferFrom(result, fullPath, dirty: true);
        _buffers.Add(buffer);
        Undo.Clear();
        Activate(buffer);
    }

    public string RenameWorld(string sourcePath, string newName)
    {
        if (Project is null)
        {
            throw new WorldCodeFormatException(sourcePath, 0, "no world project open; open a .csproj");
        }

        if (!WorldScaffolder.TryValidateWorldName(newName, out string identifier, out string error))
        {
            throw new WorldCodeFormatException(sourcePath, 0, error);
        }

        string source = Path.GetFullPath(sourcePath);
        OpenWorldBuffer buffer = BufferFor(source);
        string directory = Path.GetDirectoryName(source) ?? Project.Directory;
        string destination = Path.GetFullPath(Path.Combine(directory, identifier + ".cs"));
        if (string.Equals(source, destination, StringComparison.OrdinalIgnoreCase))
        {
            return identifier;
        }

        if (ContainsWorld(destination) || File.Exists(destination))
        {
            throw new WorldCodeFormatException(destination, 0, $"{identifier}.cs is already in this project");
        }

        if (buffer.SourceText is null || buffer.Layout is null)
        {
            throw new WorldCodeFormatException(source, 0, "world has no source to rename");
        }

        string oldClass = buffer.Layout.ClassName;
        buffer.SourceText = WorldCodeWriter.RenameClass(buffer.SourceText, oldClass, identifier, source);
        buffer.Layout.ClassName = identifier;

        if (File.Exists(source))
        {
            AtomicTextFile.Write(destination, buffer.SourceText);
            File.Delete(source);
        }

        if (ListContainsPath(Project.WorldFiles, source))
        {
            WorldProjectFile.RenameSceneCompile(Project.ProjectPath, Path.GetFileName(source), Path.GetFileName(destination));
            Project = WorldProject.Load(Project.ProjectPath);
        }

        buffer.FilePath = destination;
        return identifier;
    }

    public string DeleteWorld(string path)
    {
        if (Project is null)
        {
            throw new WorldCodeFormatException(path, 0, "no world project open; open a .csproj");
        }

        string fullPath = Path.GetFullPath(path);
        bool registered = ListContainsPath(Project.WorldFiles, fullPath);
        if (registered && Project.WorldFiles.Count <= 1)
        {
            throw new WorldCodeFormatException(fullPath, 0, "cannot delete the last world in the project");
        }

        if (!registered && WorldFiles.Count <= 1)
        {
            throw new WorldCodeFormatException(fullPath, 0, "cannot delete the last world");
        }

        if (IsCurrentPath(fullPath))
        {
            string? other = null;
            foreach (string file in WorldFiles)
            {
                if (!string.Equals(file, fullPath, StringComparison.OrdinalIgnoreCase))
                {
                    other = file;
                    break;
                }
            }

            if (other is null)
            {
                throw new WorldCodeFormatException(fullPath, 0, "cannot delete the last world");
            }

            SwitchTo(other);
        }

        OpenWorldBuffer? buffer = FindBuffer(fullPath);
        if (buffer is not null)
        {
            _buffers.Remove(buffer);
        }

        if (File.Exists(fullPath))
        {
            File.Delete(fullPath);
        }

        if (registered)
        {
            WorldProjectFile.RemoveSceneCompile(Project.ProjectPath, Path.GetFileName(fullPath));
            Project = WorldProject.Load(Project.ProjectPath);
        }

        return Path.GetFileNameWithoutExtension(fullPath);
    }

    private OpenWorldBuffer BufferFor(string path)
    {
        OpenWorldBuffer? buffer = FindBuffer(path);
        if (buffer is not null)
        {
            return buffer;
        }

        if (!File.Exists(path))
        {
            throw new WorldCodeFormatException(path, 0, "File not found.");
        }

        WorldReadResult read = WorldPersistence.Open(path);
        buffer = BufferFrom(read, path, dirty: false);
        _buffers.Add(buffer);
        return buffer;
    }

    public void SwitchTo(string path)
    {
        string fullPath = Path.GetFullPath(path);
        if (IsCurrentPath(fullPath))
        {
            return;
        }

        OpenWorldBuffer? buffer = FindBuffer(fullPath);
        if (buffer is null)
        {
            WorldReadResult read = WorldPersistence.Open(fullPath);
            buffer = BufferFrom(read, fullPath, dirty: false);
            _buffers.Add(buffer);
        }

        Undo.Clear();
        Activate(buffer);
    }

    public bool IsCurrentPath(string path) =>
        _active.FilePath is string current
        && string.Equals(current, Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase);

    public bool ContainsWorld(string path)
    {
        string fullPath = Path.GetFullPath(path);
        foreach (string file in WorldFiles)
        {
            if (string.Equals(file, fullPath, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    public bool IsWorldDirty(string path)
    {
        OpenWorldBuffer? buffer = FindBuffer(path);
        return buffer is not null && buffer.IsDirty;
    }

    public int IndexOfWorld(string path)
    {
        string fullPath = Path.GetFullPath(path);
        IReadOnlyList<string> files = WorldFiles;
        for (int i = 0; i < files.Count; i++)
        {
            if (string.Equals(files[i], fullPath, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    public string SaveCurrent() => SaveBuffer(_active);

    public IReadOnlyList<string> SaveAllDirty()
    {
        List<string> saved = [];
        foreach (OpenWorldBuffer buffer in _buffers)
        {
            if (!buffer.IsDirty)
            {
                continue;
            }

            SaveBuffer(buffer);
            if (buffer.FilePath is string path)
            {
                saved.Add(path);
            }
        }

        return saved;
    }

    public string NextId(SceneObject obj, ISet<string>? reserved = null)
    {
        SceneObjectKind kind =
            obj.Sprite is not null ? SceneObjectKind.Sprite
            : obj.Mesh is not null ? SceneObjectKind.Mesh
            : obj.Light is not null ? SceneObjectKind.Light
            : obj.Camera is not null ? SceneObjectKind.Camera
            : SceneObjectKind.None;
        return NextId(kind, reserved);
    }

    public string NextId(SceneObjectKind kind, ISet<string>? reserved = null)
    {
        string prefix = kind switch
        {
            SceneObjectKind.Mesh => "mesh",
            SceneObjectKind.Sprite => "sprite",
            SceneObjectKind.Camera => "camera",
            SceneObjectKind.Light => "light",
            _ => "object"
        };
        return NextUnusedId(prefix, reserved);
    }

    private string NextLightId(SceneLightKind kind)
    {
        string prefix = kind switch
        {
            SceneLightKind.Directional => "dir",
            SceneLightKind.Point => "point",
            _ => "spot"
        };
        return NextUnusedId(prefix);
    }

    private string NextUnusedId(string prefix, ISet<string>? reserved = null)
    {
        int n = 1;
        while (true)
        {
            string id = $"{prefix}_{n:D2}";
            if (FindById(id) is null && (reserved is null || !reserved.Contains(id)))
            {
                return id;
            }

            n++;
        }
    }

    private string SaveBuffer(OpenWorldBuffer buffer)
    {
        if (buffer.FilePath is null || buffer.SourceText is null || buffer.Layout is null)
        {
            throw new WorldCodeFormatException(
                buffer.FilePath ?? string.Empty,
                0,
                "no world file open; use saveas <folder>");
        }

        string text = WorldPersistence.Save(buffer.FilePath, buffer.SourceText, buffer.Scene, buffer.Layout);
        WorldReadResult read = WorldCodeReader.Read(text, buffer.FilePath);

        if (Project is not null && !ListContainsPath(Project.WorldFiles, buffer.FilePath))
        {
            WorldProjectFile.AddSceneCompile(Project.ProjectPath, Path.GetFileName(buffer.FilePath));
            Project = WorldProject.Load(Project.ProjectPath);
        }

        if (Project is not null)
        {
            string ns = string.IsNullOrWhiteSpace(buffer.Layout.NamespaceName)
                ? WorldScaffolder.ToNamespace(Project.DisplayName)
                : buffer.Layout.NamespaceName;
            WorldRuntimeScaffolder.Ensure(
                Project.Directory,
                ns,
                Path.GetFileName(Project.ProjectPath));
        }

        buffer.SourceText = text;
        buffer.Layout = read.Layout;
        buffer.IsDirty = false;
        buffer.SavedJson = SceneSerializer.ToJson(buffer.Scene);

        return text;
    }

    private void Activate(OpenWorldBuffer buffer)
    {
        _active.SelectedIds = [.. _selectedIds];
        _active = buffer;
        _selectedIds.Clear();
        _selectedIds.AddRange(buffer.SelectedIds);
        _colliderEdit = ColliderEditTarget.None;
    }

    private OpenWorldBuffer? FindBuffer(string path)
    {
        string fullPath = Path.GetFullPath(path);
        foreach (OpenWorldBuffer buffer in _buffers)
        {
            if (buffer.FilePath is string file
                && string.Equals(file, fullPath, StringComparison.OrdinalIgnoreCase))
            {
                return buffer;
            }
        }

        return null;
    }

    private static OpenWorldBuffer BufferFrom(WorldReadResult result, string filePath, bool dirty) =>
        new()
        {
            FilePath = Path.GetFullPath(filePath),
            Scene = result.Scene,
            SourceText = result.Text,
            Layout = result.Layout,
            IsDirty = dirty,
            SavedJson = dirty ? string.Empty : SceneSerializer.ToJson(result.Scene)
        };

    private static bool ListContainsPath(IReadOnlyList<string> files, string path)
    {
        foreach (string file in files)
        {
            if (string.Equals(file, path, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private SceneObject? FindById(string id)
    {
        for (int i = 0; i < _active.Scene.Objects.Count; i++)
        {
            if (_active.Scene.Objects[i].Id == id)
            {
                return _active.Scene.Objects[i];
            }
        }

        return null;
    }

    private void PruneSelection()
    {
        for (int i = _selectedIds.Count - 1; i >= 0; i--)
        {
            if (FindById(_selectedIds[i]) is null)
            {
                _selectedIds.RemoveAt(i);
            }
        }
    }

    private void ReplaceSelection(string id)
    {
        _selectedIds.Clear();
        _selectedIds.Add(id);
    }

    private List<SceneObject> SelectedObjects()
    {
        PruneSelection();
        List<SceneObject> selected = [];
        foreach (string id in _selectedIds)
        {
            if (FindById(id) is SceneObject obj)
            {
                selected.Add(obj);
            }
        }

        return selected;
    }

    private bool ForEachSelected(Action<SceneObject> mutate, string? coalesceKey = null)
    {
        List<SceneObject> selected = SelectedObjects();
        if (selected.Count == 0)
        {
            return false;
        }

        BeforeMutate(coalesceKey);
        foreach (SceneObject obj in selected)
        {
            mutate(obj);
        }

        Touch();
        return true;
    }

    private int CloneSelection(IReadOnlyList<SceneObject> source, float offsetX)
    {
        if (source.Count == 0)
        {
            return 0;
        }

        BeforeMutate();
        HashSet<string> sourceIds = new(StringComparer.Ordinal);
        foreach (SceneObject obj in source)
        {
            sourceIds.Add(obj.Id);
        }

        Dictionary<string, string> oldToNew = new(StringComparer.Ordinal);
        HashSet<string> reserved = new(StringComparer.Ordinal);
        List<SceneObject> clones = [];
        foreach (SceneObject obj in source)
        {
            SceneObject clone = obj.Clone();
            clone.Id = NextId(clone, reserved);
            reserved.Add(clone.Id);
            if (clone.Camera is not null)
            {
                clone.Camera.Main = false;
            }

            oldToNew[obj.Id] = clone.Id;
            clones.Add(clone);
        }

        for (int i = 0; i < source.Count; i++)
        {
            SceneObject original = source[i];
            SceneObject clone = clones[i];
            string? originalParent = SceneHierarchy.Normalize(original.Parent);
            if (originalParent is not null && oldToNew.TryGetValue(originalParent, out string? remapped))
            {
                clone.Parent = remapped;
            }

            bool root = originalParent is null || !sourceIds.Contains(originalParent);
            if (root)
            {
                Vector3Data p = clone.Transform.Position;
                clone.Transform.Position = new Vector3Data(p.X + offsetX, p.Y, p.Z);
            }

            _active.Scene.Objects.Add(clone);
        }

        _selectedIds.Clear();
        foreach (SceneObject clone in clones)
        {
            _selectedIds.Add(clone.Id);
        }

        Touch();
        return clones.Count;
    }

    public static bool TryValidateObjectId(string id, out string trimmed)
    {
        trimmed = id.Trim();
        if (trimmed.Length == 0)
        {
            return false;
        }

        foreach (char c in trimmed)
        {
            if (char.IsWhiteSpace(c) || c is '/' or '\\')
            {
                return false;
            }
        }

        return true;
    }

    private sealed class OpenWorldBuffer
    {
        public string? FilePath { get; set; }

        public required SceneData Scene { get; set; }

        public string? SourceText { get; set; }

        public WorldFileLayout? Layout { get; set; }

        public bool IsDirty { get; set; }

        public string SavedJson { get; set; } = string.Empty;

        public List<string> SelectedIds { get; set; } = [];
    }
}
