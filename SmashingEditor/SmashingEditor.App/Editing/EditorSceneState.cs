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
    private OpenWorldBuffer _active;
    private string? _selectedId;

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

    public SceneObject Place(SceneObjectKind kind, Vector3Data position, MeshShape shape = MeshShape.Cube)
    {
        BeforeMutate();
        string id = NextId(kind);
        SceneObject obj = kind == SceneObjectKind.Mesh
            ? SceneObject.CreateMesh(id, position, shape)
            : SceneObject.CreateSprite(id, position);

        _active.Scene.Objects.Add(obj);
        _active.Scene.Metadata.ModifiedUtc = DateTimeOffset.UtcNow;
        _selectedId = id;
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
        SceneObject? selected = SelectedObject;
        if (selected is null)
        {
            return false;
        }

        BeforeMutate();
        _active.Scene.Objects.Remove(selected);
        _active.Scene.Metadata.ModifiedUtc = DateTimeOffset.UtcNow;
        _selectedId = null;
        _active.IsDirty = true;
        return true;
    }

    public void Select(string? id)
    {
        _selectedId = id is not null && FindById(id) is not null ? id : null;
    }

    public void CycleSelection(int direction)
    {
        if (_active.Scene.Objects.Count == 0)
        {
            _selectedId = null;
            return;
        }

        int current = SelectedId is string id
            ? _active.Scene.Objects.FindIndex(o => o.Id == id)
            : -1;

        int count = _active.Scene.Objects.Count;
        int next = current < 0
            ? (direction >= 0 ? 0 : count - 1)
            : ((current + direction) % count + count) % count;

        _selectedId = _active.Scene.Objects[next].Id;
    }

    public bool TryNudgeSelected(float dx, float dy, float dz)
    {
        SceneObject? selected = SelectedObject;
        if (selected is null)
        {
            return false;
        }

        BeforeMutate();
        Vector3Data p = selected.Transform.Position;
        selected.Transform.Position = new Vector3Data(p.X + dx, p.Y + dy, p.Z + dz);
        _active.Scene.Metadata.ModifiedUtc = DateTimeOffset.UtcNow;
        _active.IsDirty = true;
        return true;
    }

    public bool TrySetSelectedPosition(Vector3Data position, string? coalesceKey = null)
    {
        SceneObject? selected = SelectedObject;
        if (selected is null)
        {
            return false;
        }

        BeforeMutate(coalesceKey);
        selected.Transform.Position = position;
        Touch();
        return true;
    }

    public bool TrySetSelectedAsset(string asset, string? coalesceKey = null)
    {
        SceneObject? selected = SelectedObject;
        if (selected is null)
        {
            return false;
        }

        BeforeMutate(coalesceKey);
        selected.Asset = asset;
        Touch();
        return true;
    }

    public bool TrySetSelectedRotation(Vector3Data rotation, string? coalesceKey = null)
    {
        SceneObject? selected = SelectedObject;
        if (selected is null)
        {
            return false;
        }

        BeforeMutate(coalesceKey);
        selected.Transform.Rotation = rotation;
        Touch();
        return true;
    }

    public bool TrySetSelectedScale(Vector3Data scale, string? coalesceKey = null)
    {
        SceneObject? selected = SelectedObject;
        if (selected is null || scale.X == 0f || scale.Y == 0f || scale.Z == 0f)
        {
            return false;
        }

        BeforeMutate(coalesceKey);
        selected.Transform.Scale = scale;
        Touch();
        return true;
    }

    public bool TrySetSelectedKind(SceneObjectKind kind)
    {
        SceneObject? selected = SelectedObject;
        if (selected is null)
        {
            return false;
        }

        if (selected.Kind == kind)
        {
            return true;
        }

        BeforeMutate();
        selected.Kind = kind;
        if (kind == SceneObjectKind.Sprite)
        {
            selected.Render.Billboard = true;
        }

        Touch();
        return true;
    }

    public bool TrySetSelectedVisible(bool visible)
    {
        SceneObject? selected = SelectedObject;
        if (selected is null)
        {
            return false;
        }

        BeforeMutate();
        selected.Render.Visible = visible;
        Touch();
        return true;
    }

    public bool TrySetSelectedBillboard(bool billboard)
    {
        SceneObject? selected = SelectedObject;
        if (selected is null || selected.Kind != SceneObjectKind.Sprite)
        {
            return false;
        }

        BeforeMutate();
        selected.Render.Billboard = billboard;
        Touch();
        return true;
    }

    public bool TrySetSelectedFilter(SpriteFilter filter)
    {
        SceneObject? selected = SelectedObject;
        if (selected is null || selected.Kind != SceneObjectKind.Sprite)
        {
            return false;
        }

        if (!Enum.IsDefined(filter))
        {
            return false;
        }

        BeforeMutate();
        selected.Render.Filter = filter;
        Touch();
        return true;
    }

    public bool TrySetSelectedTags(IReadOnlyList<string> tags)
    {
        SceneObject? selected = SelectedObject;
        if (selected is null)
        {
            return false;
        }

        BeforeMutate();
        selected.Tags.Clear();
        selected.Tags.AddRange(tags);
        Touch();
        return true;
    }

    public bool TrySetSelectedLayer(int layer, string? coalesceKey = null)
    {
        SceneObject? selected = SelectedObject;
        if (selected is null)
        {
            return false;
        }

        BeforeMutate(coalesceKey);
        selected.Render.Layer = layer;
        Touch();
        return true;
    }

    public bool TryToggleSelectedBillboard()
    {
        SceneObject? selected = SelectedObject;
        if (selected is null || selected.Kind != SceneObjectKind.Sprite)
        {
            return false;
        }

        BeforeMutate();
        selected.Render.Billboard = !selected.Render.Billboard;
        Touch();
        return true;
    }

    public bool TrySnapSelectedY(float offsetFromGround)
    {
        SceneObject? selected = SelectedObject;
        if (selected is null)
        {
            return false;
        }

        BeforeMutate();
        Vector3Data p = selected.Transform.Position;
        selected.Transform.Position = new Vector3Data(p.X, _active.Scene.Settings.GroundY + offsetFromGround, p.Z);
        Touch();
        return true;
    }

    public void SetGroundY(float groundY)
    {
        BeforeMutate();
        _active.Scene.Settings.GroundY = groundY;
        Touch();
    }

    public bool TrySetCameraPreset(CameraSettings preset, bool overwrite)
    {
        if (!overwrite && _active.Scene.Settings.Camera is not null)
        {
            return false;
        }

        BeforeMutate();
        _active.Scene.Settings.Camera = preset;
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
            if (string.Equals(obj.Asset, rewritten, StringComparison.Ordinal))
            {
                continue;
            }

            obj.Asset = rewritten;
            count++;
        }

        return count;
    }

    private void BeforeMutate(string? coalesceKey = null) => Undo.Record(this, coalesceKey);

    internal string CaptureJson() => SceneSerializer.ToJson(_active.Scene);

    internal void Restore(string json, string? selectedId)
    {
        IsRestoring = true;
        try
        {
            _active.Scene = SceneSerializer.FromJson(json);
            _selectedId = selectedId is string id && FindById(id) is not null ? id : null;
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
        _selectedId = null;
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

        buffer.SourceText = text;
        buffer.Layout = read.Layout;
        buffer.IsDirty = false;
        buffer.SavedJson = SceneSerializer.ToJson(buffer.Scene);

        return text;
    }

    private void Activate(OpenWorldBuffer buffer)
    {
        _active.SelectedId = _selectedId;
        _active = buffer;
        _selectedId = buffer.SelectedId;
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

    private sealed class OpenWorldBuffer
    {
        public string? FilePath { get; set; }

        public required SceneData Scene { get; set; }

        public string? SourceText { get; set; }

        public WorldFileLayout? Layout { get; set; }

        public bool IsDirty { get; set; }

        public string SavedJson { get; set; } = string.Empty;

        public string? SelectedId { get; set; }
    }
}
