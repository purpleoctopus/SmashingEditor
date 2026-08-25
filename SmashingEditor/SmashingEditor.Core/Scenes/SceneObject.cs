using System.Text.Json.Serialization;

namespace SmashingEditor.Core.Scenes;

/// <summary>A single placed object. <see cref="Asset"/> is an opaque string resolved by each consumer.</summary>
public sealed class SceneObject
{
    public string Id { get; set; } = string.Empty;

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

    /// <summary>FOV and Main flag when <see cref="Kind"/> is <see cref="SceneObjectKind.Camera"/>. Aim is <see cref="TransformData.Rotation"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CameraData? Camera { get; set; }

    /// <summary>Light colour and type when <see cref="Kind"/> is <see cref="SceneObjectKind.Light"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public LightData? Light { get; set; }

    public List<string> Tags { get; set; } = [];

    public static SceneObject CreateMesh(string id, Vector3Data position, MeshShape shape = MeshShape.Cube) => new()
    {
        Id = id,
        Kind = SceneObjectKind.Mesh,
        Shape = shape,
        Transform = new TransformData { Position = position }
    };

    public static SceneObject CreateSprite(string id, Vector3Data position) => new()
    {
        Id = id,
        Kind = SceneObjectKind.Sprite,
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
        Kind = SceneObjectKind.Camera,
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
        Kind = SceneObjectKind.Light,
        Transform = new TransformData { Position = position },
        Light = new LightData { Kind = kind }
    };

    public SceneObject Clone() => new()
    {
        Id = Id,
        Kind = Kind,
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
            Billboard = Render.Billboard,
            Filter = Render.Filter,
            Effect = Render.Effect,
            Maps = Render.Maps is null ? null : [.. Render.Maps.Select(map => new EffectMapBinding { Parameter = map.Parameter, Asset = map.Asset })],
            Params = Render.Params is null ? null : [.. Render.Params.Select(param => new EffectParamBinding { Name = param.Name, Value = [.. param.Value] })]
        },
        Camera = Camera?.Clone(),
        Light = Light?.Clone(),
        Tags = [.. Tags]
    };
}
