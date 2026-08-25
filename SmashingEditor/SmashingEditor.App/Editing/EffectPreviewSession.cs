using System.Collections.Concurrent;
using Microsoft.Xna.Framework.Graphics;
using SmashingEditor.Assets;
using SmashingEditor.Core.Scenes;

namespace SmashingEditor.App;

/// <summary>
/// Loads compiled effects (<c>.mgfxo</c>) from the asset root. A raw <c>.fx</c> is compiled
/// to a sibling <c>.mgfxo</c> on a background thread (Wine on Linux). Draw never waits on MGCB.
/// Failures stay on <c>BasicEffect</c> and report one status line. While MGCB runs,
/// the editor shows a full-screen <c>Compiling shaders...</c> blocker.
/// </summary>
internal sealed class EffectPreviewSession : IDisposable
{
    private readonly Dictionary<string, Effect> _effects = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Texture2D> _maps = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _failed = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _reported = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _messages = [];
    private readonly Dictionary<string, DateTime> _failedAt = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, byte> _compiling = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentQueue<CompileResult> _compiled = new();
    private AssetResolver _resolver = new(null);
    private ProjectProfile? _profile;
    private string _boundKey = string.Empty;
    private GraphicsDevice? _device;
    private int _generation;

    public IReadOnlyList<string> Messages => _messages;

    public bool IsCompiling => !_compiling.IsEmpty;

    public void Bind(AssetResolver resolver, GraphicsDevice device, ProjectProfile? profile = null)
    {
        string key = (profile?.ProfileDirectory ?? string.Empty)
                     + "|"
                     + (profile?.ResolvedAssetRoot ?? string.Empty)
                     + "|"
                     + (profile?.ResolvedContentProject ?? string.Empty);
        if (!string.Equals(key, _boundKey, StringComparison.OrdinalIgnoreCase))
        {
            Clear();
            _boundKey = key;
        }

        _resolver = resolver;
        _device = device;
        _profile = profile;
    }

    public void Prepare(IReadOnlyList<SceneObject> objects)
    {
        DrainCompiled();
        if (_device is null)
        {
            return;
        }

        for (int i = 0; i < objects.Count; i++)
        {
            SceneObject obj = objects[i];
            if (string.IsNullOrWhiteSpace(obj.Render.Effect))
            {
                continue;
            }

            AssetResolveResult resolved = _resolver.Resolve(obj.Render.Effect, AssetKind.Effect);
            if (!resolved.Found || string.IsNullOrEmpty(resolved.Path))
            {
                continue;
            }

            RequestCompile(resolved.Path);
        }
    }

    public void UploadReady(IReadOnlyList<SceneObject> objects)
    {
        if (_device is null)
        {
            return;
        }

        DrainCompiled();
        for (int i = 0; i < objects.Count; i++)
        {
            SceneObject obj = objects[i];
            if (string.IsNullOrWhiteSpace(obj.Render.Effect))
            {
                continue;
            }

            AssetResolveResult resolved = _resolver.Resolve(obj.Render.Effect, AssetKind.Effect);
            if (!resolved.Found || string.IsNullOrEmpty(resolved.Path))
            {
                continue;
            }

            TryLoadReady(resolved.Path);
        }
    }

    public void Clear()
    {
        Interlocked.Increment(ref _generation);
        DisposeEffects();
        _failed.Clear();
        _failedAt.Clear();
        _reported.Clear();
        _messages.Clear();
        _compiling.Clear();
        while (_compiled.TryDequeue(out _))
        {
        }
    }

    public CustomPreview Lookup(SceneObject obj)
    {
        if (string.IsNullOrWhiteSpace(obj.Render.Effect) || _device is null)
        {
            return CustomPreview.None;
        }

        DrainCompiled();
        AssetResolveResult resolved = _resolver.Resolve(obj.Render.Effect, AssetKind.Effect);
        if (!resolved.Found)
        {
            Report(obj.Render.Effect, resolved.Reason ?? "effect missing");
            return CustomPreview.None;
        }

        string path = resolved.Path!;
        RequestCompile(path);
        if (IsFailed(path) || !TryLoadReady(path))
        {
            return CustomPreview.None;
        }

        if (!_effects.TryGetValue(path, out Effect? effect))
        {
            return CustomPreview.None;
        }

        List<(string Parameter, Texture2D Texture)> maps = [];
        if (obj.Render.Maps is { Count: > 0 } bindings)
        {
            for (int i = 0; i < bindings.Count; i++)
            {
                EffectMapBinding binding = bindings[i];
                if (string.IsNullOrWhiteSpace(binding.Parameter) || string.IsNullOrWhiteSpace(binding.Asset))
                {
                    continue;
                }

                AssetResolveResult map = _resolver.Resolve(binding.Asset, AssetKind.Sprite);
                if (!map.Found)
                {
                    Report(binding.Asset, map.Reason ?? "map missing");
                    continue;
                }

                if (TryGetMap(map.Path!, out Texture2D texture))
                {
                    maps.Add((binding.Parameter, texture));
                }
            }
        }

        string gpuKey = path;
        return new CustomPreview(effect, maps, obj.Render.Params, message => NoteGpuError(gpuKey, message));
    }

    public IReadOnlyList<EffectParamInfo> Describe(SceneObject? obj)
    {
        if (obj is null || string.IsNullOrWhiteSpace(obj.Render.Effect))
        {
            return [];
        }

        AssetResolveResult resolved = _resolver.Resolve(obj.Render.Effect, AssetKind.Effect);
        if (!resolved.Found || string.IsNullOrEmpty(resolved.Path))
        {
            return [];
        }

        string path = resolved.Path;
        if (_effects.TryGetValue(path, out Effect? effect))
        {
            return EffectParameterCatalog.FromEffect(effect);
        }

        string source = path;
        if (path.EndsWith(".mgfxo", StringComparison.OrdinalIgnoreCase))
        {
            string fx = Path.ChangeExtension(path, ".fx");
            if (File.Exists(fx))
            {
                source = fx;
            }
        }

        return EffectSourceReader.TryDescribeFile(source, out List<EffectParamInfo> parameters)
            ? parameters
            : [];
    }

    public void Dispose() => Clear();

    private void RequestCompile(string path)
    {
        if (!path.EndsWith(".fx", StringComparison.OrdinalIgnoreCase)
            || IsFailed(path)
            || CompiledEffectFile.IsCurrent(path, CompiledEffectFile.MgfxoPath(path)))
        {
            return;
        }

        if (!_compiling.TryAdd(path, 0))
        {
            return;
        }

        int generation = _generation;
        ProjectProfile? profile = _profile;
        Task.Run(() =>
        {
            try
            {
                bool ok = EffectCompiler.TryEnsureCompiled(path, profile, out string mgfxo, out string message);
                _compiled.Enqueue(new CompileResult(generation, path, ok, mgfxo, message));
            }
            catch (Exception exception)
            {
                _compiled.Enqueue(new CompileResult(
                    generation,
                    path,
                    false,
                    path,
                    "effect: " + exception.Message));
            }
        });
    }

    private void DrainCompiled()
    {
        while (_compiled.TryDequeue(out CompileResult result))
        {
            _compiling.TryRemove(result.FxPath, out _);
            if (result.Generation != _generation)
            {
                continue;
            }

            if (!result.Ok)
            {
                RememberFailure(result.FxPath);
                Report(result.FxPath, string.IsNullOrEmpty(result.Message)
                    ? "effect: compile failed"
                    : result.Message);
                continue;
            }

            _resolver.Clear();
        }
    }

    private bool TryLoadReady(string path)
    {
        if (_effects.ContainsKey(path) || _device is null || IsFailed(path))
        {
            return _effects.ContainsKey(path);
        }

        if (!TryLoad(path, out Effect effect, out string loadPath, out string? error, out bool pending))
        {
            if (pending)
            {
                return false;
            }

            RememberFailure(path);
            Report(path, error ?? "effect failed to load");
            return false;
        }

        _effects[loadPath] = effect;
        if (!string.Equals(loadPath, path, StringComparison.OrdinalIgnoreCase))
        {
            _effects[path] = effect;
            _resolver.Clear();
        }

        return true;
    }

    private bool TryLoad(string path, out Effect effect, out string loadPath, out string? error, out bool pending)
    {
        effect = null!;
        loadPath = path;
        error = null;
        pending = false;
        string ext = Path.GetExtension(path);
        try
        {
            if (ext.Equals(".fx", StringComparison.OrdinalIgnoreCase))
            {
                string mgfxo = CompiledEffectFile.MgfxoPath(path);
                if (!CompiledEffectFile.IsCurrent(path, mgfxo))
                {
                    pending = _compiling.ContainsKey(path);
                    error = pending ? null : "effect: compile did not run";
                    return false;
                }

                loadPath = mgfxo;
                ext = ".mgfxo";
                path = mgfxo;
            }

            if (ext.Equals(".mgfxo", StringComparison.OrdinalIgnoreCase))
            {
                byte[] bytes = File.ReadAllBytes(path);
                if (CompiledEffectFile.HasDesktopGlPixelPackOverflow(bytes))
                {
                    error = "effect: DesktopGL pixel constants overflow the compiled pack; keeping BasicEffect";
                    return false;
                }

                effect = new Effect(_device!, bytes);
                return true;
            }

            error = $"effect: unsupported extension '{ext}'";
            return false;
        }
        catch (Exception exception)
        {
            error = "effect: " + exception.Message;
            return false;
        }
    }

    private void NoteGpuError(string path, string message)
    {
        if (_effects.TryGetValue(path, out Effect? effect))
        {
            List<string> keys = [];
            foreach (KeyValuePair<string, Effect> pair in _effects)
            {
                if (ReferenceEquals(pair.Value, effect))
                {
                    keys.Add(pair.Key);
                }
            }

            for (int i = 0; i < keys.Count; i++)
            {
                _effects.Remove(keys[i]);
            }

            try
            {
                effect.Dispose();
            }
            catch (Exception)
            {
            }
        }

        RememberFailure(path);
        Report(path, "effect: " + message);
    }

    private bool IsFailed(string path)
    {
        if (!_failed.Contains(path))
        {
            return false;
        }

        if (File.Exists(path)
            && _failedAt.TryGetValue(path, out DateTime stamp)
            && File.GetLastWriteTimeUtc(path) > stamp)
        {
            _failed.Remove(path);
            _failedAt.Remove(path);
            _reported.Remove(path);
            return false;
        }

        return true;
    }

    private void RememberFailure(string path)
    {
        _failed.Add(path);
        _failedAt[path] = File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.UtcNow;
    }

    private bool TryGetMap(string path, out Texture2D texture)
    {
        if (_maps.TryGetValue(path, out texture!))
        {
            return true;
        }

        try
        {
            using FileStream stream = File.OpenRead(path);
            texture = Texture2D.FromStream(_device!, stream);
            _maps[path] = texture;
            return true;
        }
        catch (Exception exception)
        {
            Report(path, "map: " + exception.Message);
            texture = null!;
            return false;
        }
    }

    private void Report(string key, string message)
    {
        if (!_reported.Add(key))
        {
            return;
        }

        _messages.Add(message);
    }

    private void DisposeEffects()
    {
        HashSet<Effect> unique = [];
        foreach (Effect effect in _effects.Values)
        {
            unique.Add(effect);
        }

        foreach (Effect effect in unique)
        {
            effect.Dispose();
        }

        _effects.Clear();
        foreach (Texture2D map in _maps.Values)
        {
            map.Dispose();
        }

        _maps.Clear();
    }

    private readonly record struct CompileResult(
        int Generation,
        string FxPath,
        bool Ok,
        string MgfxoPath,
        string Message);
}

internal readonly struct CustomPreview
{
    public CustomPreview(
        Effect? effect,
        IReadOnlyList<(string Parameter, Texture2D Texture)> maps,
        IReadOnlyList<EffectParamBinding>? parameters = null,
        Action<string>? onGpuError = null)
    {
        Effect = effect;
        Maps = maps;
        Params = parameters;
        OnGpuError = onGpuError;
    }

    public Effect? Effect { get; }

    public IReadOnlyList<(string Parameter, Texture2D Texture)> Maps { get; }

    public IReadOnlyList<EffectParamBinding>? Params { get; }

    public Action<string>? OnGpuError { get; }

    public static CustomPreview None { get; } = new(null, []);
}
