using Microsoft.Xna.Framework.Graphics;
using SmashingEditor.Assets;
using SmashingEditor.Core.Scenes;

namespace SmashingEditor.App;

/// <summary>
/// Loads compiled effects (<c>.mgfxo</c>) from the asset root. Raw <c>.fx</c> is not compiled
/// here (MGCB EffectProcessor needs Wine on Linux); those objects stay on <c>BasicEffect</c>.
/// </summary>
internal sealed class EffectPreviewSession : IDisposable
{
    private readonly Dictionary<string, Effect> _effects = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Texture2D> _maps = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _failed = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _messages = [];
    private AssetResolver _resolver = new(null);
    private GraphicsDevice? _device;

    public IReadOnlyList<string> Messages => _messages;

    public void Bind(AssetResolver resolver, GraphicsDevice device)
    {
        if (!ReferenceEquals(_resolver, resolver))
        {
            Clear();
        }

        _resolver = resolver;
        _device = device;
    }

    public void Clear()
    {
        DisposeEffects();
        _failed.Clear();
        _messages.Clear();
    }

    public CustomPreview Lookup(SceneObject obj)
    {
        if (string.IsNullOrWhiteSpace(obj.Render.Effect) || _device is null)
        {
            return CustomPreview.None;
        }

        AssetResolveResult resolved = _resolver.Resolve(obj.Render.Effect, AssetKind.Effect);
        if (!resolved.Found)
        {
            Report(obj.Render.Effect, resolved.Reason ?? "effect missing");
            return CustomPreview.None;
        }

        string path = resolved.Path!;
        if (_failed.Contains(path))
        {
            return CustomPreview.None;
        }

        if (!_effects.TryGetValue(path, out Effect? effect))
        {
            if (!TryLoad(path, out effect, out string? error))
            {
                _failed.Add(path);
                Report(obj.Render.Effect, error ?? "effect failed to load");
                return CustomPreview.None;
            }

            _effects[path] = effect;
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

        return new CustomPreview(effect, maps);
    }

    public void Dispose() => DisposeEffects();

    private bool TryLoad(string path, out Effect effect, out string? error)
    {
        effect = null!;
        error = null;
        string ext = Path.GetExtension(path);
        try
        {
            if (ext.Equals(".mgfxo", StringComparison.OrdinalIgnoreCase))
            {
                effect = new Effect(_device!, File.ReadAllBytes(path));
                return true;
            }

            if (ext.Equals(".fx", StringComparison.OrdinalIgnoreCase))
            {
                error = "effect: compile .fx to .mgfxo (MGCB EffectProcessor; Linux needs Wine) or fall back to BasicEffect";
                return false;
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
        if (!_failed.Add(key))
        {
            return;
        }

        _messages.Add(message);
    }

    private void DisposeEffects()
    {
        foreach (Effect effect in _effects.Values)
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
}

internal readonly struct CustomPreview
{
    public CustomPreview(Effect? effect, IReadOnlyList<(string Parameter, Texture2D Texture)> maps)
    {
        Effect = effect;
        Maps = maps;
    }

    public Effect? Effect { get; }

    public IReadOnlyList<(string Parameter, Texture2D Texture)> Maps { get; }

    public static CustomPreview None { get; } = new(null, []);
}
