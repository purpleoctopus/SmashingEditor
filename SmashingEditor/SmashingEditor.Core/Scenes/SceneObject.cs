using System.Text.Json.Serialization;

namespace SmashingEditor.Core.Scenes;

/// <summary>
/// A single placed object. Components live in <see cref="Components"/>; the object itself has no type.
/// Transform is required and is not a component. JSON still uses named <c>mesh</c> / <c>sprite</c> /
/// <c>camera</c> / <c>light</c> / <c>collider</c> / <c>collider2D</c> slots (no polymorphic array — Native AOT forbids <c>$type</c>).
/// </summary>
public sealed class SceneObject
{
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// Legacy JSON/world type tag. Omitted on new writes. Loaders copy it onto
    /// <see cref="Mesh"/> / <see cref="Sprite"/> / <see cref="Light"/> / <see cref="Camera"/>.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public SceneObjectKind Kind { get; set; }

    public string Asset { get; set; } = string.Empty;

    /// <summary>
    /// Id of the parent object. Omitted when unparented. <see cref="TransformData"/> is then
    /// local to that parent; world placement is the parent chain composed with this transform.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Parent
    {
        get => _parent;
        set => _parent = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    private string? _parent;

    /// <summary>Placeholder mesh shape. Omitted from JSON when cube so existing files are unchanged.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public MeshShape Shape { get; set; }

    public TransformData Transform { get; set; } = new();

    public RenderData Render { get; set; } = new();

    /// <summary>Authored components, in inspector order. Not written to JSON.</summary>
    [JsonIgnore]
    public List<Component> Components { get; } = [];

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public MeshData? Mesh
    {
        get => GetComponent<MeshData>();
        set
        {
            RemoveComponent<MeshData>();
            if (value is null)
            {
                return;
            }

            RemoveComponent<SpriteData>();
            Components.Add(value);
        }
    }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SpriteData? Sprite
    {
        get => GetComponent<SpriteData>();
        set
        {
            RemoveComponent<SpriteData>();
            if (value is null)
            {
                return;
            }

            RemoveComponent<MeshData>();
            Components.Add(value);
        }
    }

    /// <summary>FOV and Main flag when a camera component is present. Aim is <see cref="TransformData.Rotation"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CameraData? Camera
    {
        get => GetComponent<CameraData>();
        set => SetComponent(value);
    }

    /// <summary>Light colour and type when a light component is present.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public LightData? Light
    {
        get => GetComponent<LightData>();
        set => SetComponent(value);
    }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ColliderData? Collider
    {
        get => GetComponent<ColliderData>();
        set => SetComponent(value);
    }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Collider2DData? Collider2D
    {
        get => GetComponent<Collider2DData>();
        set => SetComponent(value);
    }

    public List<string> Tags { get; set; } = [];

    public T? GetComponent<T>() where T : Component
    {
        for (int i = 0; i < Components.Count; i++)
        {
            if (Components[i] is T match)
            {
                return match;
            }
        }

        return null;
    }

    public bool RemoveComponent<T>() where T : Component
    {
        for (int i = 0; i < Components.Count; i++)
        {
            if (Components[i] is T)
            {
                Components.RemoveAt(i);
                return true;
            }
        }

        return false;
    }

    public static SceneObject CreateMesh(string id, Vector3Data position, MeshShape shape = MeshShape.Cube) => new()
    {
        Id = id,
        Shape = shape,
        Mesh = new MeshData(),
        Transform = new TransformData { Position = position }
    };

    public static SceneObject CreateSprite(string id, Vector3Data position) => new()
    {
        Id = id,
        Sprite = new SpriteData(),
        Transform = new TransformData { Position = position },
        Render = new RenderData { Billboard = true }
    };

    public static SceneObject CreateCamera(
        string id,
        Vector3Data position,
        float fovDegrees = SceneCameras.DefaultFovDegrees,
        bool main = false) => new()
    {
        Id = id,
        Transform = new TransformData
        {
            Position = position,
            Rotation = SceneCameras.LookRotation(position, Vector3Data.Zero)
        },
        Camera = new CameraData
        {
            Main = main,
            FovDegrees = fovDegrees
        }
    };

    public static SceneObject CreateLight(string id, SceneLightKind kind, Vector3Data position) => new()
    {
        Id = id,
        Transform = new TransformData { Position = position },
        Light = new LightData { Kind = kind }
    };

    public SceneObject Clone()
    {
        SceneObject copy = new()
        {
            Id = Id,
            Asset = Asset,
            Parent = Parent,
            Shape = Shape,
            Transform = new TransformData
            {
                Position = Transform.Position,
                Rotation = Transform.Rotation,
                Scale = Transform.Scale
            },
            Render = new RenderData
            {
                Layer = Render.Layer,
                Visible = Render.Visible,
                Enabled = Render.Enabled,
                Billboard = Render.Billboard,
                Filter = Render.Filter,
                Effect = Render.Effect,
                Maps = Render.Maps is null ? null : [.. Render.Maps.Select(map => new EffectMapBinding { Parameter = map.Parameter, Asset = map.Asset })],
                Params = Render.Params is null ? null : [.. Render.Params.Select(param => new EffectParamBinding { Name = param.Name, Value = [.. param.Value] })]
            },
            Tags = [.. Tags]
        };
        for (int i = 0; i < Components.Count; i++)
        {
            copy.Components.Add(Components[i].Clone());
        }

        return copy;
    }

    private void SetComponent<T>(T? value) where T : Component
    {
        RemoveComponent<T>();
        if (value is not null)
        {
            Components.Add(value);
        }
    }
}
