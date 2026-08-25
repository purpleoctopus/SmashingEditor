using System.Collections.Concurrent;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using SmashingEditor.Assets;
using SmashingEditor.Core.Scenes;

namespace SmashingEditor.App;

/// <summary>
/// Resolves, loads, and caches preview GPU resources. Decode/parse runs off the update thread;
/// <see cref="Texture2D"/> and buffer creation stay on the graphics thread.
/// </summary>
internal sealed class AssetPreviewSession : IDisposable
{
    public const long MaxCacheBytes = 256L * 1024 * 1024;

    private readonly ConcurrentQueue<CpuResult> _ready = new();
    private readonly Dictionary<string, CacheEntry> _entries = new(StringComparer.Ordinal);
    private readonly HashSet<string> _reported = new(StringComparer.Ordinal);
    private readonly List<string> _messages = [];
    private readonly HashSet<string> _loading = new(StringComparer.Ordinal);

    private AssetResolver _resolver = new(null);
    private ProjectProfile? _profile;
    private string? _boundWorldPath;
    private string? _boundProjectPath;
    private string? _boundProfilePath;
    private DateTime _profileWriteTime;
    private string? _profileMessage;
    private bool _profileAnnounced;
    private ContentProjectDocument? _contentProject;
    private DateTime _contentProjectTime;

    public float PixelsPerUnit => _profile?.ResolvedPixelsPerUnit ?? ProjectProfile.DefaultPixelsPerUnit;

    public AssetResolver Resolver => _resolver;

    public ProjectProfile? Profile => _profile;

    public IReadOnlyList<string> Messages => _messages;

    public string? TakeProfileMessage()
    {
        if (_profileAnnounced)
        {
            return null;
        }

        _profileAnnounced = true;
        return _profileMessage;
    }

    public void Bind(string? worldPath, string? projectPath)
    {
        string? profilePath = ProjectProfileStore.FindProfilePath(worldPath, projectPath);
        DateTime writeTime = ProfileWriteTime(profilePath);
        if (string.Equals(profilePath, _boundProfilePath, StringComparison.OrdinalIgnoreCase)
            && writeTime == _profileWriteTime
            && string.Equals(worldPath, _boundWorldPath, StringComparison.OrdinalIgnoreCase)
            && string.Equals(projectPath, _boundProjectPath, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        bool sameFile = string.Equals(profilePath, _boundProfilePath, StringComparison.OrdinalIgnoreCase)
                        && profilePath is not null;
        if (!sameFile)
        {
            ClearCache();
            _reported.Clear();
            _messages.Clear();
        }

        _boundWorldPath = worldPath;
        _boundProjectPath = projectPath;
        _boundProfilePath = profilePath;
        _profileWriteTime = writeTime;
        _profile = ProjectProfileStore.LoadBeside(worldPath, projectPath, out _profileMessage);
        _resolver = new AssetResolver(_profile);
        _profileAnnounced = sameFile;
        _contentProject = null;
    }

    private static DateTime ProfileWriteTime(string? profilePath) =>
        profilePath is not null && File.Exists(profilePath)
            ? File.GetLastWriteTimeUtc(profilePath)
            : default;

    public void Sync(IReadOnlyList<SceneObject> objects)
    {
        HashSet<string> live = new(StringComparer.Ordinal);
        for (int i = 0; i < objects.Count; i++)
        {
            SceneObject obj = objects[i];
            if (string.IsNullOrWhiteSpace(obj.Asset)
                || obj.Kind == SceneObjectKind.Camera
                || obj.Kind == SceneObjectKind.Light)
            {
                continue;
            }

            string key = Key(obj);
            live.Add(key);
            Ensure(obj, key);
        }

        Evict(live);
    }

    public void Pump(GraphicsDevice graphicsDevice, int maxUploads = 1)
    {
        int uploaded = 0;
        while (uploaded < maxUploads && _ready.TryDequeue(out CpuResult result))
        {
            _loading.Remove(result.Key);
            if (!_entries.TryGetValue(result.Key, out CacheEntry? entry))
            {
                continue;
            }

            if (result.Error is not null)
            {
                Fail(entry, result.Key, result.Error);
                continue;
            }

            try
            {
                if (result.ImageBytes is not null)
                {
                    entry.Texture = TextureLoader.LoadPremultiplied(graphicsDevice, result.ImageBytes);
                    entry.PixelSize = new Vector2(entry.Texture.Width, entry.Texture.Height);
                    entry.Bytes = entry.Texture.Width * (long)entry.Texture.Height * 4;
                }
                else if (result.Mesh is CpuMesh mesh)
                {
                    entry.Mesh = UploadMesh(graphicsDevice, mesh);
                    entry.LocalBounds = mesh.LocalBounds;
                    entry.Bytes = mesh.Vertices.Length * VertexPositionNormalTexture.VertexDeclaration.VertexStride
                                  + mesh.Indices.Length * 4L
                                  + (mesh.DiffuseImageBytes?.Length ?? 0);
                }

                entry.State = PreviewStatus.Ready;
            }
            catch (Exception exception) when (exception is InvalidOperationException or NotSupportedException or IOException)
            {
                Fail(entry, result.Key, exception.Message);
            }

            uploaded++;
        }
    }

    public PreviewSlot Lookup(SceneObject obj)
    {
        if (string.IsNullOrWhiteSpace(obj.Asset))
        {
            return PreviewSlot.Unassigned;
        }

        string key = Key(obj);
        if (!_entries.TryGetValue(key, out CacheEntry? entry))
        {
            return PreviewSlot.Pending;
        }

        entry.LastUse = DateTime.UtcNow;
        return entry.State switch
        {
            PreviewStatus.Ready => new PreviewSlot(
                PreviewStatus.Ready,
                entry.Texture,
                entry.Mesh,
                entry.PixelSize,
                entry.LocalBounds,
                null,
                PipelineScale(obj)),
            PreviewStatus.Failed => new PreviewSlot(PreviewStatus.Failed, null, null, null, null, entry.Reason),
            _ => new PreviewSlot(PreviewStatus.Pending, null, null, null, null, null, PipelineScale(obj))
        };
    }

    private float PipelineScale(SceneObject obj)
    {
        if (obj.Kind != SceneObjectKind.Mesh || string.IsNullOrWhiteSpace(obj.Asset))
        {
            return 1f;
        }

        ContentProjectDocument? document = ContentProject();
        return ContentProjectFile.ModelScale(document, obj.Asset);
    }

    private ContentProjectDocument? ContentProject()
    {
        string? path = _profile?.ResolvedContentProject;
        if (path is null || !File.Exists(path))
        {
            _contentProject = null;
            return null;
        }

        DateTime written = File.GetLastWriteTimeUtc(path);
        if (_contentProject is not null
            && string.Equals(_contentProject.Path, Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase)
            && _contentProjectTime == written)
        {
            return _contentProject;
        }

        _contentProject = ContentProjectFile.TryLoad(path, out _);
        _contentProjectTime = written;
        return _contentProject;
    }

    public void Dispose() => ClearCache();

    private void Ensure(SceneObject obj, string key)
    {
        if (_entries.ContainsKey(key) || _loading.Contains(key))
        {
            return;
        }

        AssetKind kind = obj.Kind == SceneObjectKind.Sprite ? AssetKind.Sprite : AssetKind.Model;
        AssetResolveResult resolved = _resolver.Resolve(obj.Asset, kind);
        if (!resolved.Found)
        {
            CacheEntry failed = new() { State = PreviewStatus.Failed, Reason = resolved.Reason };
            _entries[key] = failed;
            Report(key, resolved.Reason ?? "unresolved");
            return;
        }

        _entries[key] = new CacheEntry { State = PreviewStatus.Pending };
        _loading.Add(key);
        string path = resolved.Path!;
        bool sprite = kind == AssetKind.Sprite;
        _ = Task.Run(() => LoadCpu(key, path, sprite));
    }

    private void LoadCpu(string key, string path, bool sprite)
    {
        try
        {
            if (sprite)
            {
                _ready.Enqueue(new CpuResult(key, File.ReadAllBytes(path), null, null));
                return;
            }

            _ready.Enqueue(new CpuResult(key, null, ModelLoader.Load(path), null));
        }
        catch (Exception exception)
        {
            _ready.Enqueue(new CpuResult(key, null, null, exception.Message));
        }
    }

    private static GpuMesh UploadMesh(GraphicsDevice graphicsDevice, CpuMesh mesh)
    {
        VertexBuffer vertices = new(
            graphicsDevice,
            VertexPositionNormalTexture.VertexDeclaration,
            mesh.Vertices.Length,
            BufferUsage.WriteOnly);
        vertices.SetData(mesh.Vertices);

        bool shortIndices = mesh.Vertices.Length <= ushort.MaxValue;
        IndexBuffer indices;
        if (shortIndices)
        {
            ushort[] shorts = new ushort[mesh.Indices.Length];
            for (int i = 0; i < mesh.Indices.Length; i++)
            {
                shorts[i] = (ushort)mesh.Indices[i];
            }

            indices = new IndexBuffer(graphicsDevice, IndexElementSize.SixteenBits, shorts.Length, BufferUsage.WriteOnly);
            indices.SetData(shorts);
        }
        else
        {
            indices = new IndexBuffer(graphicsDevice, IndexElementSize.ThirtyTwoBits, mesh.Indices.Length, BufferUsage.WriteOnly);
            indices.SetData(mesh.Indices);
        }

        Texture2D? diffuse = mesh.DiffuseImageBytes is { Length: > 0 } bytes
            ? TextureLoader.LoadPremultiplied(graphicsDevice, bytes)
            : null;
        return new GpuMesh(vertices, indices, mesh.Indices.Length / 3, diffuse, mesh.LocalBounds);
    }

    private void Fail(CacheEntry entry, string key, string reason)
    {
        entry.DisposeGpu();
        entry.State = PreviewStatus.Failed;
        entry.Reason = reason;
        Report(key, reason);
    }

    private void Report(string key, string reason)
    {
        if (_reported.Add(key))
        {
            _messages.Add(reason);
            if (_messages.Count > 8)
            {
                _messages.RemoveAt(0);
            }
        }
    }

    private void Evict(HashSet<string> live)
    {
        long total = 0;
        foreach (CacheEntry entry in _entries.Values)
        {
            total += entry.Bytes;
        }

        if (total <= MaxCacheBytes)
        {
            return;
        }

        List<KeyValuePair<string, CacheEntry>> victims = [];
        foreach (KeyValuePair<string, CacheEntry> pair in _entries)
        {
            if (!live.Contains(pair.Key) && pair.Value.State == PreviewStatus.Ready)
            {
                victims.Add(pair);
            }
        }

        victims.Sort((a, b) => a.Value.LastUse.CompareTo(b.Value.LastUse));
        foreach (KeyValuePair<string, CacheEntry> pair in victims)
        {
            if (total <= MaxCacheBytes)
            {
                break;
            }

            total -= pair.Value.Bytes;
            pair.Value.DisposeGpu();
            _entries.Remove(pair.Key);
        }
    }

    private void ClearCache()
    {
        foreach (CacheEntry entry in _entries.Values)
        {
            entry.DisposeGpu();
        }

        _entries.Clear();
        _loading.Clear();
        while (_ready.TryDequeue(out _))
        {
        }
    }

    private static string Key(SceneObject obj) =>
        (obj.Kind == SceneObjectKind.Sprite ? "s:" : "m:") + obj.Asset;

    private sealed class CacheEntry
    {
        public PreviewStatus State { get; set; }

        public Texture2D? Texture { get; set; }

        public GpuMesh? Mesh { get; set; }

        public Vector2? PixelSize { get; set; }

        public BoundingBox? LocalBounds { get; set; }

        public string? Reason { get; set; }

        public long Bytes { get; set; }

        public DateTime LastUse { get; set; } = DateTime.UtcNow;

        public void DisposeGpu()
        {
            Texture?.Dispose();
            Texture = null;
            Mesh?.Dispose();
            Mesh = null;
            Bytes = 0;
        }
    }

    private readonly record struct CpuResult(string Key, byte[]? ImageBytes, CpuMesh? Mesh, string? Error);
}

internal enum PreviewStatus
{
    Unassigned,
    Pending,
    Failed,
    Ready
}

internal readonly struct PreviewSlot
{
    public PreviewSlot(
        PreviewStatus status,
        Texture2D? texture,
        GpuMesh? mesh,
        Vector2? pixelSize,
        BoundingBox? localBounds,
        string? reason,
        float pipelineScale = 1f)
    {
        Status = status;
        Texture = texture;
        Mesh = mesh;
        PixelSize = pixelSize;
        LocalBounds = localBounds;
        Reason = reason;
        PipelineScale = pipelineScale > 0f ? pipelineScale : 1f;
    }

    public PreviewStatus Status { get; }

    public Texture2D? Texture { get; }

    public GpuMesh? Mesh { get; }

    public Vector2? PixelSize { get; }

    public BoundingBox? LocalBounds { get; }

    public string? Reason { get; }

    public float PipelineScale { get; }

    public static PreviewSlot Unassigned { get; } = new(PreviewStatus.Unassigned, null, null, null, null, null);

    public static PreviewSlot Pending { get; } = new(PreviewStatus.Pending, null, null, null, null, null);
}
