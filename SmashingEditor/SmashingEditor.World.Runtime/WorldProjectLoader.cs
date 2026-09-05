using SmashingEditor.World;

namespace SmashingEditor.World.Runtime;

public readonly record struct WorldSceneSource(string Name, WorldSettings Settings, WorldObject[] Objects);

public readonly record struct LoadedWorld(string Name, WorldSettings Settings, WorldObject[] Objects);

/// <summary>
/// Loads authored scenes. <see cref="Load"/> is one world; <see cref="LoadAll"/> merges
/// several and prefixes ids so two files can both have "main".
/// </summary>
public static class WorldProjectLoader
{
    public static LoadedWorld Load(WorldSceneSource scene) =>
        new(scene.Name, scene.Settings, scene.Objects);

    public static LoadedWorld LoadAll(WorldSceneSource[] scenes)
    {
        if (scenes.Length == 0)
        {
            throw new InvalidOperationException("The World project contains no Scene files.");
        }

        List<WorldObject> objects = new();
        for (int i = 0; i < scenes.Length; i++)
        {
            WorldSceneSource scene = scenes[i];
            for (int j = 0; j < scene.Objects.Length; j++)
            {
                objects.Add(Relocate(scene.Name, scene.Objects[j]));
            }
        }

        return new LoadedWorld("World project", scenes[0].Settings, [.. objects]);
    }

    private static WorldObject Relocate(string scene, WorldObject obj)
    {
        string prefix = scene + ":";
        string parent = string.IsNullOrWhiteSpace(obj.Parent) ? string.Empty : prefix + obj.Parent;
        WorldEffectMap[] maps = obj.Maps.Length == 0 ? obj.Maps : CopyMaps(obj.Maps);
        WorldEffectParam[] parameters = obj.Params.Length == 0 ? obj.Params : CopyParams(obj.Params);
        List<Component> components = CopyComponents(obj.Components);
        PrefixTransformParent(components, prefix);
        return new WorldObject
        {
            Id = prefix + obj.Id,
            Components = components,
            Kind = obj.Kind,
            HasMesh = obj.HasMesh,
            HasSprite = obj.HasSprite,
            Shape = obj.Shape,
            Asset = obj.Asset,
            Parent = parent,
            Position = obj.Position,
            Rotation = obj.Rotation,
            Scale = obj.Scale,
            Layer = obj.Layer,
            Visible = obj.Visible,
            RendererEnabled = obj.RendererEnabled,
            Billboard = obj.Billboard,
            Filter = obj.Filter,
            Effect = obj.Effect,
            Maps = maps,
            Params = parameters,
            Target = obj.Target,
            FovDegrees = obj.FovDegrees,
            Main = obj.Main,
            HasCamera = obj.HasCamera,
            CameraEnabled = obj.CameraEnabled,
            HasLight = obj.HasLight,
            LightEnabled = obj.LightEnabled,
            LightKind = obj.LightKind,
            Color = obj.Color,
            Intensity = obj.Intensity,
            Range = obj.Range,
            InnerConeDegrees = obj.InnerConeDegrees,
            OuterConeDegrees = obj.OuterConeDegrees,
            ShadowType = obj.ShadowType,
            ShadowColor = obj.ShadowColor,
            ShadowStrength = obj.ShadowStrength,
            ShadowResolution = obj.ShadowResolution,
            ShadowBias = obj.ShadowBias,
            ShadowNormalBias = obj.ShadowNormalBias,
            ShadowNearPlane = obj.ShadowNearPlane,
            HasCollider = obj.HasCollider,
            ColliderEnabled = obj.ColliderEnabled,
            ColliderKind = obj.ColliderKind,
            ColliderCenter = obj.ColliderCenter,
            ColliderSize = obj.ColliderSize,
            ColliderRadius = obj.ColliderRadius,
            ColliderIsTrigger = obj.ColliderIsTrigger,
            HasCollider2D = obj.HasCollider2D,
            Collider2DEnabled = obj.Collider2DEnabled,
            Collider2DKind = obj.Collider2DKind,
            Collider2DCenter = obj.Collider2DCenter,
            Collider2DSize = obj.Collider2DSize,
            Collider2DRadius = obj.Collider2DRadius,
            Collider2DIsTrigger = obj.Collider2DIsTrigger,
            Tags = obj.Tags
        };
    }

    private static List<Component> CopyComponents(List<Component> components)
    {
        if (components.Count == 0)
        {
            return [];
        }

        List<Component> copy = new(components.Count);
        for (int i = 0; i < components.Count; i++)
        {
            copy.Add(CloneComponent(components[i]));
        }

        return copy;
    }

    private static void PrefixTransformParent(List<Component> components, string prefix)
    {
        for (int i = 0; i < components.Count; i++)
        {
            if (components[i] is not TransformComponent pose || string.IsNullOrWhiteSpace(pose.Parent))
            {
                continue;
            }

            components[i] = new TransformComponent
            {
                Enabled = pose.Enabled,
                Position = pose.Position,
                Rotation = pose.Rotation,
                Scale = pose.Scale,
                Parent = prefix + pose.Parent,
            };
        }
    }

    private static Component CloneComponent(Component component) => component switch
    {
        TransformComponent pose => new TransformComponent
        {
            Enabled = pose.Enabled,
            Position = pose.Position,
            Rotation = pose.Rotation,
            Scale = pose.Scale,
            Parent = pose.Parent,
        },
        MeshComponent mesh => new MeshComponent
        {
            Enabled = mesh.Enabled,
            Shape = mesh.Shape,
            Asset = mesh.Asset,
            Effect = mesh.Effect,
            Maps = mesh.Maps.Length == 0 ? mesh.Maps : CopyMaps(mesh.Maps),
            Params = mesh.Params.Length == 0 ? mesh.Params : CopyParams(mesh.Params),
        },
        SpriteComponent sprite => new SpriteComponent
        {
            Enabled = sprite.Enabled,
            Asset = sprite.Asset,
            Billboard = sprite.Billboard,
            Filter = sprite.Filter,
            Effect = sprite.Effect,
            Maps = sprite.Maps.Length == 0 ? sprite.Maps : CopyMaps(sprite.Maps),
            Params = sprite.Params.Length == 0 ? sprite.Params : CopyParams(sprite.Params),
        },
        LightComponent light => new LightComponent
        {
            Enabled = light.Enabled,
            Kind = light.Kind,
            Color = light.Color,
            Intensity = light.Intensity,
            Range = light.Range,
            InnerConeDegrees = light.InnerConeDegrees,
            OuterConeDegrees = light.OuterConeDegrees,
            ShadowType = light.ShadowType,
            ShadowColor = light.ShadowColor,
            ShadowStrength = light.ShadowStrength,
            ShadowResolution = light.ShadowResolution,
            ShadowBias = light.ShadowBias,
            ShadowNormalBias = light.ShadowNormalBias,
            ShadowNearPlane = light.ShadowNearPlane,
        },
        CameraComponent camera => new CameraComponent
        {
            Enabled = camera.Enabled,
            FovDegrees = camera.FovDegrees,
            Main = camera.Main,
        },
        ColliderComponent collider => new ColliderComponent
        {
            Enabled = collider.Enabled,
            Kind = collider.Kind,
            Center = collider.Center,
            Size = collider.Size,
            Radius = collider.Radius,
            IsTrigger = collider.IsTrigger,
        },
        Collider2DComponent collider2D => new Collider2DComponent
        {
            Enabled = collider2D.Enabled,
            Kind = collider2D.Kind,
            Center = collider2D.Center,
            Size = collider2D.Size,
            Radius = collider2D.Radius,
            IsTrigger = collider2D.IsTrigger,
        },
        _ => component,
    };

    private static WorldEffectMap[] CopyMaps(WorldEffectMap[] maps)
    {
        WorldEffectMap[] copy = new WorldEffectMap[maps.Length];
        for (int i = 0; i < maps.Length; i++)
        {
            copy[i] = new WorldEffectMap
            {
                Parameter = maps[i].Parameter,
                Asset = maps[i].Asset
            };
        }

        return copy;
    }

    private static WorldEffectParam[] CopyParams(WorldEffectParam[] parameters)
    {
        WorldEffectParam[] copy = new WorldEffectParam[parameters.Length];
        for (int i = 0; i < parameters.Length; i++)
        {
            copy[i] = new WorldEffectParam
            {
                Name = parameters[i].Name,
                Value = parameters[i].Value
            };
        }

        return copy;
    }
}
