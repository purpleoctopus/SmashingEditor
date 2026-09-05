using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;

namespace SmashingEditor.World.Runtime;

/// <summary>
/// Loads authored asset strings through MonoGame Content. Failed or empty keys become placeholders.
/// </summary>
public sealed class WorldAssets
{
    private readonly ContentManager _content;
    private readonly Dictionary<string, Texture2D> _textures = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Model> _models = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Effect> _effects = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _missing = new(StringComparer.OrdinalIgnoreCase);

    public WorldAssets(ContentManager content)
    {
        _content = content;
    }

    public Texture2D? Texture(string asset) => TryGet(asset, _textures);

    public Model? Model(string asset) => TryGet(asset, _models);

    public Effect? Effect(string asset) => TryGet(asset, _effects);

    private T? TryGet<T>(string asset, Dictionary<string, T> cache)
        where T : class
    {
        if (string.IsNullOrWhiteSpace(asset) || _missing.Contains(asset))
        {
            return null;
        }

        if (cache.TryGetValue(asset, out T? loaded))
        {
            return loaded;
        }

        T? value = LoadOrNull<T>(asset);
        if (value is null)
        {
            return null;
        }

        cache[asset] = value;
        return value;
    }

    private T? LoadOrNull<T>(string asset)
    {
        try
        {
            return _content.Load<T>(asset);
        }
        catch (Exception exception)
        {
            Warn(asset, exception.Message);
            return default;
        }
    }

    private void Warn(string asset, string reason)
    {
        if (_missing.Add(asset))
        {
            Console.WriteLine($"World asset '{asset}' skipped: {reason}");
        }
    }
}
