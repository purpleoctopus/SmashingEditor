using SmashingEditor.Core.Scenes;

namespace SmashingEditor.App;

/// <summary>
/// Owns the in-memory scene and the only mutation path into it. E4 trusts <see cref="IsDirty"/>
/// to mean "differs from the last successful save", so nothing outside this type may edit objects.
/// </summary>
public sealed class EditorSceneState
{
    private readonly SceneData _scene;
    private string? _selectedId;

    public EditorSceneState(SceneData scene)
    {
        _scene = scene;
    }

    public static EditorSceneState CreateUntitled() => new(SceneData.CreateEmpty("untitled"));

    public string Name => _scene.Name;

    public SceneSettings Settings => _scene.Settings;

    public IReadOnlyList<SceneObject> Objects => _scene.Objects;

    public bool IsDirty { get; private set; }

    /// <summary>Path of the last successful save. Null until E4 wires persistence.</summary>
    public string? FilePath { get; private set; }

    public string? SelectedId
    {
        get
        {
            if (_selectedId is not null && FindById(_selectedId) is null)
            {
                _selectedId = null;
            }

            return _selectedId;
        }
    }

    public SceneObject? SelectedObject => SelectedId is string id ? FindById(id) : null;

    public SceneObject Place(SceneObjectKind kind, Vector3Data position)
    {
        string id = NextId(kind);
        SceneObject obj = kind == SceneObjectKind.Mesh
            ? SceneObject.CreateMesh(id, position)
            : SceneObject.CreateSprite(id, position);

        _scene.Objects.Add(obj);
        _scene.Metadata.ModifiedUtc = DateTimeOffset.UtcNow;
        _selectedId = id;
        IsDirty = true;
        return obj;
    }

    public bool RemoveSelected()
    {
        SceneObject? selected = SelectedObject;
        if (selected is null)
        {
            return false;
        }

        _scene.Objects.Remove(selected);
        _scene.Metadata.ModifiedUtc = DateTimeOffset.UtcNow;
        _selectedId = null;
        IsDirty = true;
        return true;
    }

    public void Select(string? id)
    {
        _selectedId = id is not null && FindById(id) is not null ? id : null;
    }

    public void CycleSelection(int direction)
    {
        if (_scene.Objects.Count == 0)
        {
            _selectedId = null;
            return;
        }

        int current = SelectedId is string id
            ? _scene.Objects.FindIndex(o => o.Id == id)
            : -1;

        int count = _scene.Objects.Count;
        int next = current < 0
            ? (direction >= 0 ? 0 : count - 1)
            : ((current + direction) % count + count) % count;

        _selectedId = _scene.Objects[next].Id;
    }

    public bool TryNudgeSelected(float dx, float dy, float dz)
    {
        SceneObject? selected = SelectedObject;
        if (selected is null)
        {
            return false;
        }

        Vector3Data p = selected.Transform.Position;
        selected.Transform.Position = new Vector3Data(p.X + dx, p.Y + dy, p.Z + dz);
        _scene.Metadata.ModifiedUtc = DateTimeOffset.UtcNow;
        IsDirty = true;
        return true;
    }

    public bool TrySetSelectedPosition(Vector3Data position)
    {
        SceneObject? selected = SelectedObject;
        if (selected is null)
        {
            return false;
        }

        selected.Transform.Position = position;
        _scene.Metadata.ModifiedUtc = DateTimeOffset.UtcNow;
        IsDirty = true;
        return true;
    }

    /// <summary>Called by E4 after a verified write. E3 never saves, so this stays unused for now.</summary>
    public void MarkClean(string? filePath)
    {
        FilePath = filePath;
        IsDirty = false;
    }

    public string NextId(SceneObjectKind kind)
    {
        string prefix = kind == SceneObjectKind.Mesh ? "mesh" : "sprite";
        int n = 1;
        while (true)
        {
            string id = $"{prefix}_{n:D2}";
            if (FindById(id) is null)
            {
                return id;
            }

            n++;
        }
    }

    private SceneObject? FindById(string id)
    {
        for (int i = 0; i < _scene.Objects.Count; i++)
        {
            if (_scene.Objects[i].Id == id)
            {
                return _scene.Objects[i];
            }
        }

        return null;
    }
}
