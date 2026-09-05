using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using SmashingEditor.Core.Scenes;

namespace SmashingEditor.WorldCode;

public static class WorldCodeWriter
{
    public static string Apply(string originalText, SceneData scene, WorldFileLayout layout, string path)
    {
        SyntaxTree tree = CSharpSyntaxTree.ParseText(originalText, path: path);
        CompilationUnitSyntax root = (CompilationUnitSyntax)tree.GetRoot();
        ClassDeclarationSyntax worldClass = root.DescendantNodes()
            .OfType<ClassDeclarationSyntax>()
            .First(declaration => declaration.Identifier.Text == layout.ClassName
                                  || declaration.Members.OfType<PropertyDeclarationSyntax>()
                                      .Any(property => property.Identifier.Text == WorldFileLayout.ObjectsMemberName));

        PropertyDeclarationSyntax settingsProperty = worldClass.Members
            .OfType<PropertyDeclarationSyntax>()
            .First(property => property.Identifier.Text == WorldFileLayout.SettingsMemberName);
        PropertyDeclarationSyntax objectsProperty = worldClass.Members
            .OfType<PropertyDeclarationSyntax>()
            .First(property => property.Identifier.Text == WorldFileLayout.ObjectsMemberName);

        bool changed = false;
        PropertyDeclarationSyntax newSettings = UpdateSettings(settingsProperty, scene.Settings, layout, path, ref changed);
        PropertyDeclarationSyntax newObjects = UpdateObjects(objectsProperty, scene.Objects, layout, path, ref changed);

        if (!changed)
        {
            return originalText;
        }

        ClassDeclarationSyntax newClass = worldClass.WithMembers(
            SyntaxFactory.List(
                worldClass.Members.Select(member =>
                {
                    if (member == settingsProperty)
                    {
                        return (MemberDeclarationSyntax)newSettings;
                    }

                    if (member == objectsProperty)
                    {
                        return newObjects;
                    }

                    return member;
                })));

        return root.ReplaceNode(worldClass, newClass).ToFullString();
    }

    public static string RenameClass(string originalText, string oldClassName, string newClassName, string path)
    {
        if (string.Equals(oldClassName, newClassName, StringComparison.Ordinal))
        {
            return originalText;
        }

        SyntaxTree tree = CSharpSyntaxTree.ParseText(originalText, path: path);
        CompilationUnitSyntax root = (CompilationUnitSyntax)tree.GetRoot();
        ClassDeclarationSyntax? worldClass = root.DescendantNodes()
            .OfType<ClassDeclarationSyntax>()
            .FirstOrDefault(declaration => declaration.Identifier.Text == oldClassName);
        worldClass ??= root.DescendantNodes()
            .OfType<ClassDeclarationSyntax>()
            .FirstOrDefault(declaration => declaration.Members.OfType<PropertyDeclarationSyntax>()
                .Any(property => property.Identifier.Text == WorldFileLayout.ObjectsMemberName));
        if (worldClass is null)
        {
            throw new WorldCodeFormatException(path, 0, "Could not find the world class to rename.");
        }

        SyntaxToken identifier = worldClass.Identifier;
        ClassDeclarationSyntax renamed = worldClass.WithIdentifier(
            SyntaxFactory.Identifier(identifier.LeadingTrivia, newClassName, identifier.TrailingTrivia));
        return root.ReplaceNode(worldClass, renamed).ToFullString();
    }

    private static PropertyDeclarationSyntax UpdateSettings(
        PropertyDeclarationSyntax property,
        SceneSettings settings,
        WorldFileLayout layout,
        string path,
        ref bool changed)
    {
        ExpressionSyntax? value = property.Initializer?.Value;
        InitializerExpressionSyntax? initializer = value switch
        {
            ObjectCreationExpressionSyntax creation => creation.Initializer,
            ImplicitObjectCreationExpressionSyntax implicitCreation => implicitCreation.Initializer,
            _ => null
        };

        if (initializer is null)
        {
            throw new WorldCodeFormatException(path, 1, "`Settings` lost its object initializer during save.");
        }

        InitializerExpressionSyntax updated = SetAssignment(
            initializer,
            "GroundY",
            ShouldWriteFloat(settings.GroundY, 0f) ? SyntaxFactory.ParseExpression(WorldLiterals.FormatFloat(settings.GroundY)) : null,
            layout,
            ref changed);
        updated = SetAssignment(
            updated,
            "Camera",
            settings.Camera is CameraSettings camera
                ? WorldLiterals.CameraExpression(layout.CameraTypeName, layout.VectorTypeName, camera)
                : null,
            layout,
            ref changed);
        updated = SetAssignment(
            updated,
            "Lights",
            settings.Lights is { Count: > 0 } lights
                ? WorldLiterals.LightsExpression(layout.LightTypeName, layout.LightKindEnumName, layout.VectorTypeName, lights)
                : null,
            layout,
            ref changed);

        if (updated == initializer)
        {
            return property;
        }

        ExpressionSyntax newValue = value switch
        {
            ObjectCreationExpressionSyntax creation => creation.WithInitializer(updated),
            ImplicitObjectCreationExpressionSyntax implicitCreation => implicitCreation.WithInitializer(updated),
            _ => value!
        };

        return property.WithInitializer(property.Initializer!.WithValue(newValue));
    }

    private static PropertyDeclarationSyntax UpdateObjects(
        PropertyDeclarationSyntax property,
        IReadOnlyList<SceneObject> objects,
        WorldFileLayout layout,
        string path,
        ref bool changed)
    {
        if (property.Initializer?.Value is not CollectionExpressionSyntax collection)
        {
            throw new WorldCodeFormatException(path, 1, "`Objects` lost its collection expression during save.");
        }

        Dictionary<string, int> sceneIndex = [];
        for (int i = 0; i < objects.Count; i++)
        {
            sceneIndex[objects[i].Id] = i;
        }

        SeparatedSyntaxList<CollectionElementSyntax> elements = collection.Elements;
        HashSet<string> fileIds = [];
        for (int i = 0; i < elements.Count; i++)
        {
            if (ReadIdFromElement(elements[i]) is string fileId)
            {
                fileIds.Add(fileId);
            }
        }

        List<int> sceneForElement = [];
        for (int i = 0; i < elements.Count; i++)
        {
            string? id = ReadIdFromElement(elements[i]);
            if (id is not null && sceneIndex.TryGetValue(id, out int matched))
            {
                sceneForElement.Add(matched);
                continue;
            }

            // Rename keeps the slot: the file id is gone, but the scene object at this
            // index is not in the file either.
            if (i < objects.Count && !fileIds.Contains(objects[i].Id))
            {
                sceneForElement.Add(i);
                continue;
            }

            sceneForElement.Add(-1);
        }

        for (int i = elements.Count - 1; i >= 0; i--)
        {
            if (sceneForElement[i] >= 0)
            {
                continue;
            }

            elements = elements.RemoveAt(i);
            sceneForElement.RemoveAt(i);
            changed = true;
        }

        HashSet<string> present = [];
        for (int i = 0; i < elements.Count; i++)
        {
            if (elements[i] is not ExpressionElementSyntax expressionElement
                || expressionElement.Expression is not ObjectCreationExpressionSyntax creation)
            {
                continue;
            }

            int index = sceneForElement[i];
            present.Add(objects[index].Id);
            ObjectCreationExpressionSyntax updated = UpdateObject(creation, objects[index], layout, ref changed);
            if (updated != creation)
            {
                elements = elements.Replace(expressionElement, expressionElement.WithExpression(updated));
            }
        }

        foreach (SceneObject sceneObject in objects)
        {
            if (present.Contains(sceneObject.Id))
            {
                continue;
            }

            CollectionExpressionSyntax current = collection.WithElements(elements);
            ExpressionElementSyntax added = CreateElement(
                sceneObject,
                layout,
                current,
                elements.Count > 0 ? elements[^1] : null);
            elements = elements.Add(added);
            changed = true;
        }

        if (!changed)
        {
            return property;
        }

        CollectionExpressionSyntax newCollection = collection.WithElements(elements);
        return property.WithInitializer(property.Initializer!.WithValue(newCollection));
    }

    private static ObjectCreationExpressionSyntax UpdateObject(
        ObjectCreationExpressionSyntax creation,
        SceneObject sceneObject,
        WorldFileLayout layout,
        ref bool changed)
    {
        InitializerExpressionSyntax initializer = creation.Initializer!;
        InitializerExpressionSyntax updated = initializer;
        updated = SetAssignment(updated, "Id", WorldLiterals.StringExpression(sceneObject.Id), layout, ref changed);
        updated = SetAssignment(updated, "Kind", null, layout, ref changed);
        updated = SetAssignment(
            updated,
            "HasMesh",
            sceneObject.Mesh is not null ? WorldLiterals.BoolExpression(true) : null,
            layout,
            ref changed);
        updated = SetAssignment(
            updated,
            "HasSprite",
            sceneObject.Sprite is not null ? WorldLiterals.BoolExpression(true) : null,
            layout,
            ref changed);
        updated = SetAssignment(
            updated,
            "Shape",
            sceneObject.Mesh is not null && sceneObject.Shape != MeshShape.Cube
                ? WorldLiterals.MeshShapeExpression(layout.MeshShapeEnumName, sceneObject.Shape)
                : null,
            layout,
            ref changed);
        updated = SetAssignment(
            updated,
            "Asset",
            string.IsNullOrEmpty(sceneObject.Asset) ? null : WorldLiterals.StringExpression(sceneObject.Asset),
            layout,
            ref changed);
        updated = SetAssignment(
            updated,
            "Parent",
            string.IsNullOrWhiteSpace(sceneObject.Parent) ? null : WorldLiterals.StringExpression(sceneObject.Parent),
            layout,
            ref changed);
        updated = SetAssignment(
            updated,
            "Position",
            WorldLiterals.VectorExpression(layout.VectorTypeName, sceneObject.Transform.Position),
            layout,
            ref changed);
        updated = SetAssignment(
            updated,
            "Rotation",
            sceneObject.Camera is not null
            || !IsZero(sceneObject.Transform.Rotation)
                ? WorldLiterals.VectorExpression(layout.VectorTypeName, sceneObject.Transform.Rotation)
                : null,
            layout,
            ref changed);
        updated = SetAssignment(
            updated,
            "Scale",
            IsOne(sceneObject.Transform.Scale)
                ? null
                : WorldLiterals.VectorExpression(layout.VectorTypeName, sceneObject.Transform.Scale),
            layout,
            ref changed);
        updated = SetAssignment(
            updated,
            "Layer",
            sceneObject.Render.Layer == 0 ? null : WorldLiterals.IntExpression(sceneObject.Render.Layer),
            layout,
            ref changed);
        updated = SetAssignment(
            updated,
            "Visible",
            sceneObject.Render.Visible ? null : WorldLiterals.BoolExpression(false),
            layout,
            ref changed);
        bool hasRenderer = SceneComponents.HasRenderer(sceneObject);
        updated = SetAssignment(
            updated,
            "RendererEnabled",
            hasRenderer && !SceneComponents.RendererEnabled(sceneObject) ? WorldLiterals.BoolExpression(false) : null,
            layout,
            ref changed);
        updated = SetAssignment(
            updated,
            "Billboard",
            sceneObject.Render.Billboard ? WorldLiterals.BoolExpression(true) : null,
            layout,
            ref changed);
        updated = SetAssignment(
            updated,
            "Filter",
            sceneObject.Render.Filter != SpriteFilter.Point
                ? WorldLiterals.TextureFilterExpression(layout.FilterEnumName, sceneObject.Render.Filter)
                : null,
            layout,
            ref changed);
        updated = SetAssignment(
            updated,
            "Effect",
            string.IsNullOrWhiteSpace(sceneObject.Render.Effect) ? null : WorldLiterals.StringExpression(sceneObject.Render.Effect),
            layout,
            ref changed);
        updated = SetAssignment(
            updated,
            "Maps",
            sceneObject.Render.Maps is { Count: > 0 } maps
                ? WorldLiterals.MapsExpression(layout.EffectMapTypeName, maps)
                : null,
            layout,
            ref changed);
        updated = SetAssignment(
            updated,
            "Params",
            sceneObject.Render.Params is { Count: > 0 } parameters
                ? WorldLiterals.ParamsExpression(layout.EffectParamTypeName, parameters)
                : null,
            layout,
            ref changed);
        bool hasCamera = sceneObject.Camera is not null;
        CameraData camera = sceneObject.Camera ?? new CameraData();
        updated = SetAssignment(
            updated,
            "Target",
            null,
            layout,
            ref changed);
        updated = SetAssignment(
            updated,
            "FovDegrees",
            hasCamera && ShouldWriteFloat(camera.FovDegrees, SceneCameras.DefaultFovDegrees)
                ? SyntaxFactory.ParseExpression(WorldLiterals.FormatFloat(camera.FovDegrees))
                : null,
            layout,
            ref changed);
        updated = SetAssignment(
            updated,
            "Main",
            hasCamera && camera.Main ? WorldLiterals.BoolExpression(true) : null,
            layout,
            ref changed);
        updated = SetAssignment(
            updated,
            "HasCamera",
            hasCamera ? WorldLiterals.BoolExpression(true) : null,
            layout,
            ref changed);
        updated = SetAssignment(
            updated,
            "CameraEnabled",
            hasCamera && !camera.Enabled ? WorldLiterals.BoolExpression(false) : null,
            layout,
            ref changed);
        bool hasLight = sceneObject.Light is not null;
        LightData light = sceneObject.Light ?? new LightData();
        updated = SetAssignment(
            updated,
            "HasLight",
            hasLight ? WorldLiterals.BoolExpression(true) : null,
            layout,
            ref changed);
        updated = SetAssignment(
            updated,
            "LightEnabled",
            hasLight && !light.Enabled ? WorldLiterals.BoolExpression(false) : null,
            layout,
            ref changed);
        updated = SetAssignment(
            updated,
            "LightKind",
            hasLight && light.Kind != SceneLightKind.Directional
                ? WorldLiterals.LightKindExpression(layout.LightKindEnumName, light.Kind)
                : null,
            layout,
            ref changed);
        updated = SetAssignment(
            updated,
            "Color",
            hasLight && !IsWhite(light.Color)
                ? WorldLiterals.VectorExpression(layout.VectorTypeName, light.Color)
                : null,
            layout,
            ref changed);
        updated = SetAssignment(
            updated,
            "Intensity",
            hasLight && ShouldWriteFloat(light.Intensity, 1f)
                ? SyntaxFactory.ParseExpression(WorldLiterals.FormatFloat(light.Intensity))
                : null,
            layout,
            ref changed);
        updated = SetAssignment(
            updated,
            "Range",
            hasLight && light.Kind != SceneLightKind.Directional && ShouldWriteFloat(light.Range, 10f)
                ? SyntaxFactory.ParseExpression(WorldLiterals.FormatFloat(light.Range))
                : null,
            layout,
            ref changed);
        updated = SetAssignment(
            updated,
            "InnerConeDegrees",
            hasLight && light.Kind == SceneLightKind.Spot && ShouldWriteFloat(light.InnerConeDegrees, 20f)
                ? SyntaxFactory.ParseExpression(WorldLiterals.FormatFloat(light.InnerConeDegrees))
                : null,
            layout,
            ref changed);
        updated = SetAssignment(
            updated,
            "OuterConeDegrees",
            hasLight && light.Kind == SceneLightKind.Spot && ShouldWriteFloat(light.OuterConeDegrees, 30f)
                ? SyntaxFactory.ParseExpression(WorldLiterals.FormatFloat(light.OuterConeDegrees))
                : null,
            layout,
            ref changed);
        updated = SetAssignment(
            updated,
            "ShadowType",
            hasLight && light.ShadowType != LightShadowType.Soft
                ? WorldLiterals.ShadowTypeExpression(layout.ShadowTypeEnumName, light.ShadowType)
                : null,
            layout,
            ref changed);
        updated = SetAssignment(
            updated,
            "ShadowColor",
            hasLight && !IsBlack(light.ShadowColor)
                ? WorldLiterals.VectorExpression(layout.VectorTypeName, light.ShadowColor)
                : null,
            layout,
            ref changed);
        updated = SetAssignment(
            updated,
            "ShadowStrength",
            hasLight && ShouldWriteFloat(light.ShadowStrength, LightData.DefaultShadowStrength)
                ? SyntaxFactory.ParseExpression(WorldLiterals.FormatFloat(light.ShadowStrength))
                : null,
            layout,
            ref changed);
        updated = SetAssignment(
            updated,
            "ShadowResolution",
            hasLight && light.ShadowResolution != LightData.DefaultShadowResolution
                ? WorldLiterals.IntExpression(light.ShadowResolution)
                : null,
            layout,
            ref changed);
        updated = SetAssignment(
            updated,
            "ShadowBias",
            hasLight && ShouldWriteFloat(light.ShadowBias, LightData.DefaultShadowBias)
                ? SyntaxFactory.ParseExpression(WorldLiterals.FormatFloat(light.ShadowBias))
                : null,
            layout,
            ref changed);
        updated = SetAssignment(
            updated,
            "ShadowNormalBias",
            hasLight && ShouldWriteFloat(light.ShadowNormalBias, LightData.DefaultShadowNormalBias)
                ? SyntaxFactory.ParseExpression(WorldLiterals.FormatFloat(light.ShadowNormalBias))
                : null,
            layout,
            ref changed);
        updated = SetAssignment(
            updated,
            "ShadowNearPlane",
            hasLight && ShouldWriteFloat(light.ShadowNearPlane, LightData.DefaultShadowNearPlane)
                ? SyntaxFactory.ParseExpression(WorldLiterals.FormatFloat(light.ShadowNearPlane))
                : null,
            layout,
            ref changed);
        bool hasCollider = sceneObject.Collider is not null;
        ColliderData collider = sceneObject.Collider ?? new ColliderData();
        updated = SetAssignment(
            updated,
            "HasCollider",
            hasCollider ? WorldLiterals.BoolExpression(true) : null,
            layout,
            ref changed);
        updated = SetAssignment(
            updated,
            "ColliderEnabled",
            hasCollider && !collider.Enabled ? WorldLiterals.BoolExpression(false) : null,
            layout,
            ref changed);
        updated = SetAssignment(
            updated,
            "ColliderKind",
            hasCollider && collider.Kind != SceneColliderKind.Box
                ? WorldLiterals.ColliderKindExpression(layout.ColliderKindEnumName, collider.Kind)
                : null,
            layout,
            ref changed);
        updated = SetAssignment(
            updated,
            "ColliderCenter",
            hasCollider && !IsZero(collider.Center)
                ? WorldLiterals.VectorExpression(layout.VectorTypeName, collider.Center)
                : null,
            layout,
            ref changed);
        updated = SetAssignment(
            updated,
            "ColliderSize",
            hasCollider && collider.Kind == SceneColliderKind.Box && !IsOne(collider.Size)
                ? WorldLiterals.VectorExpression(layout.VectorTypeName, collider.Size)
                : null,
            layout,
            ref changed);
        updated = SetAssignment(
            updated,
            "ColliderRadius",
            hasCollider && collider.Kind == SceneColliderKind.Sphere && ShouldWriteFloat(collider.Radius, ColliderData.DefaultRadius)
                ? SyntaxFactory.ParseExpression(WorldLiterals.FormatFloat(collider.Radius))
                : null,
            layout,
            ref changed);
        updated = SetAssignment(
            updated,
            "ColliderIsTrigger",
            hasCollider && collider.IsTrigger ? WorldLiterals.BoolExpression(true) : null,
            layout,
            ref changed);
        bool hasCollider2D = sceneObject.Collider2D is not null;
        Collider2DData collider2D = sceneObject.Collider2D ?? new Collider2DData();
        updated = SetAssignment(
            updated,
            "HasCollider2D",
            hasCollider2D ? WorldLiterals.BoolExpression(true) : null,
            layout,
            ref changed);
        updated = SetAssignment(
            updated,
            "Collider2DEnabled",
            hasCollider2D && !collider2D.Enabled ? WorldLiterals.BoolExpression(false) : null,
            layout,
            ref changed);
        updated = SetAssignment(
            updated,
            "Collider2DKind",
            hasCollider2D && collider2D.Kind != SceneCollider2DKind.Box
                ? WorldLiterals.Collider2DKindExpression(layout.Collider2DKindEnumName, collider2D.Kind)
                : null,
            layout,
            ref changed);
        updated = SetAssignment(
            updated,
            "Collider2DCenter",
            hasCollider2D && !IsZero(collider2D.Center)
                ? WorldLiterals.VectorExpression(layout.VectorTypeName, collider2D.Center)
                : null,
            layout,
            ref changed);
        updated = SetAssignment(
            updated,
            "Collider2DSize",
            hasCollider2D && collider2D.Kind == SceneCollider2DKind.Box && !IsOne(collider2D.Size)
                ? WorldLiterals.VectorExpression(layout.VectorTypeName, collider2D.Size)
                : null,
            layout,
            ref changed);
        updated = SetAssignment(
            updated,
            "Collider2DRadius",
            hasCollider2D && collider2D.Kind == SceneCollider2DKind.Circle && ShouldWriteFloat(collider2D.Radius, Collider2DData.DefaultRadius)
                ? SyntaxFactory.ParseExpression(WorldLiterals.FormatFloat(collider2D.Radius))
                : null,
            layout,
            ref changed);
        updated = SetAssignment(
            updated,
            "Collider2DIsTrigger",
            hasCollider2D && collider2D.IsTrigger ? WorldLiterals.BoolExpression(true) : null,
            layout,
            ref changed);
        updated = SetAssignment(
            updated,
            "Tags",
            sceneObject.Tags.Count == 0 ? null : WorldLiterals.TagsExpression(sceneObject.Tags),
            layout,
            ref changed);

        return updated == initializer ? creation : creation.WithInitializer(updated);
    }

    private static ExpressionElementSyntax CreateElement(
        SceneObject sceneObject,
        WorldFileLayout layout,
        CollectionExpressionSyntax collection,
        CollectionElementSyntax? previous)
    {
        ObjectCreationExpressionSyntax creation = CreateObject(sceneObject, layout);
        SyntaxTriviaList leading = previous?.GetLeadingTrivia()
                                   ?? (collection.Elements.Count > 0
                                       ? collection.Elements[^1].GetLeadingTrivia()
                                       : SyntaxFactory.TriviaList(
                                           SyntaxFactory.EndOfLine(layout.NewLine),
                                           SyntaxFactory.Whitespace("        ")));

        return SyntaxFactory.ExpressionElement(creation).WithLeadingTrivia(leading);
    }

    private static ObjectCreationExpressionSyntax CreateObject(SceneObject sceneObject, WorldFileLayout layout)
    {
        string indent = "            ";
        string nl = layout.NewLine;
        List<string> lines =
        [
            $"Id = {WorldLiterals.StringExpression(sceneObject.Id).ToFullString()}",
        ];

        if (sceneObject.Mesh is not null)
        {
            lines.Add("HasMesh = true");
        }

        if (sceneObject.Sprite is not null)
        {
            lines.Add("HasSprite = true");
        }

        if (sceneObject.Mesh is not null && sceneObject.Shape != MeshShape.Cube)
        {
            lines.Add($"Shape = {layout.MeshShapeEnumName}.{sceneObject.Shape}");
        }

        if (!string.IsNullOrEmpty(sceneObject.Asset))
        {
            lines.Add($"Asset = {WorldLiterals.StringExpression(sceneObject.Asset).ToFullString()}");
        }

        if (!string.IsNullOrWhiteSpace(sceneObject.Parent))
        {
            lines.Add($"Parent = {WorldLiterals.StringExpression(sceneObject.Parent).ToFullString()}");
        }

        lines.Add(
            $"Position = new {layout.VectorTypeName}({WorldLiterals.FormatFloat(sceneObject.Transform.Position.X)}, {WorldLiterals.FormatFloat(sceneObject.Transform.Position.Y)}, {WorldLiterals.FormatFloat(sceneObject.Transform.Position.Z)})");

        if (sceneObject.Camera is not null || !IsZero(sceneObject.Transform.Rotation))
        {
            Vector3Data r = sceneObject.Transform.Rotation;
            lines.Add(
                $"Rotation = new {layout.VectorTypeName}({WorldLiterals.FormatFloat(r.X)}, {WorldLiterals.FormatFloat(r.Y)}, {WorldLiterals.FormatFloat(r.Z)})");
        }

        if (!IsOne(sceneObject.Transform.Scale))
        {
            Vector3Data s = sceneObject.Transform.Scale;
            lines.Add(
                $"Scale = new {layout.VectorTypeName}({WorldLiterals.FormatFloat(s.X)}, {WorldLiterals.FormatFloat(s.Y)}, {WorldLiterals.FormatFloat(s.Z)})");
        }

        if (sceneObject.Render.Layer != 0)
        {
            lines.Add($"Layer = {sceneObject.Render.Layer}");
        }

        if (!sceneObject.Render.Visible)
        {
            lines.Add("Visible = false");
        }

        if (SceneComponents.HasRenderer(sceneObject) && !SceneComponents.RendererEnabled(sceneObject))
        {
            lines.Add("RendererEnabled = false");
        }

        if (sceneObject.Render.Billboard)
        {
            lines.Add("Billboard = true");
        }

        if (sceneObject.Render.Filter != SpriteFilter.Point)
        {
            lines.Add($"Filter = {layout.FilterEnumName}.{sceneObject.Render.Filter}");
        }

        if (!string.IsNullOrWhiteSpace(sceneObject.Render.Effect))
        {
            lines.Add($"Effect = {WorldLiterals.StringExpression(sceneObject.Render.Effect).ToFullString()}");
        }

        if (sceneObject.Render.Maps is { Count: > 0 } maps)
        {
            lines.Add($"Maps = {WorldLiterals.MapsExpression(layout.EffectMapTypeName, maps).ToFullString()}");
        }

        if (sceneObject.Render.Params is { Count: > 0 } parameters)
        {
            lines.Add($"Params = {WorldLiterals.ParamsExpression(layout.EffectParamTypeName, parameters).ToFullString()}");
        }

        if (sceneObject.Camera is not null)
        {
            CameraData camera = sceneObject.Camera;
            if (ShouldWriteFloat(camera.FovDegrees, SceneCameras.DefaultFovDegrees))
            {
                lines.Add($"FovDegrees = {WorldLiterals.FormatFloat(camera.FovDegrees)}");
            }

            if (camera.Main)
            {
                lines.Add("Main = true");
            }

            lines.Add("HasCamera = true");

            if (!camera.Enabled)
            {
                lines.Add("CameraEnabled = false");
            }
        }

        if (sceneObject.Light is not null)
        {
            LightData light = sceneObject.Light;
            lines.Add("HasLight = true");

            if (!light.Enabled)
            {
                lines.Add("LightEnabled = false");
            }

            if (light.Kind != SceneLightKind.Directional)
            {
                lines.Add($"LightKind = {layout.LightKindEnumName}.{light.Kind}");
            }

            if (!IsWhite(light.Color))
            {
                Vector3Data c = light.Color;
                lines.Add(
                    $"Color = new {layout.VectorTypeName}({WorldLiterals.FormatFloat(c.X)}, {WorldLiterals.FormatFloat(c.Y)}, {WorldLiterals.FormatFloat(c.Z)})");
            }

            if (ShouldWriteFloat(light.Intensity, 1f))
            {
                lines.Add($"Intensity = {WorldLiterals.FormatFloat(light.Intensity)}");
            }

            if (light.Kind != SceneLightKind.Directional && ShouldWriteFloat(light.Range, 10f))
            {
                lines.Add($"Range = {WorldLiterals.FormatFloat(light.Range)}");
            }

            if (light.Kind == SceneLightKind.Spot)
            {
                if (ShouldWriteFloat(light.InnerConeDegrees, 20f))
                {
                    lines.Add($"InnerConeDegrees = {WorldLiterals.FormatFloat(light.InnerConeDegrees)}");
                }

                if (ShouldWriteFloat(light.OuterConeDegrees, 30f))
                {
                    lines.Add($"OuterConeDegrees = {WorldLiterals.FormatFloat(light.OuterConeDegrees)}");
                }
            }

            if (light.ShadowType != LightShadowType.Soft)
            {
                lines.Add($"ShadowType = {layout.ShadowTypeEnumName}.{light.ShadowType}");
            }

            if (!IsBlack(light.ShadowColor))
            {
                Vector3Data c = light.ShadowColor;
                lines.Add(
                    $"ShadowColor = new {layout.VectorTypeName}({WorldLiterals.FormatFloat(c.X)}, {WorldLiterals.FormatFloat(c.Y)}, {WorldLiterals.FormatFloat(c.Z)})");
            }

            if (ShouldWriteFloat(light.ShadowStrength, LightData.DefaultShadowStrength))
            {
                lines.Add($"ShadowStrength = {WorldLiterals.FormatFloat(light.ShadowStrength)}");
            }

            if (light.ShadowResolution != LightData.DefaultShadowResolution)
            {
                lines.Add($"ShadowResolution = {light.ShadowResolution}");
            }

            if (ShouldWriteFloat(light.ShadowBias, LightData.DefaultShadowBias))
            {
                lines.Add($"ShadowBias = {WorldLiterals.FormatFloat(light.ShadowBias)}");
            }

            if (ShouldWriteFloat(light.ShadowNormalBias, LightData.DefaultShadowNormalBias))
            {
                lines.Add($"ShadowNormalBias = {WorldLiterals.FormatFloat(light.ShadowNormalBias)}");
            }

            if (ShouldWriteFloat(light.ShadowNearPlane, LightData.DefaultShadowNearPlane))
            {
                lines.Add($"ShadowNearPlane = {WorldLiterals.FormatFloat(light.ShadowNearPlane)}");
            }
        }

        if (sceneObject.Collider is not null)
        {
            ColliderData collider = sceneObject.Collider;
            lines.Add("HasCollider = true");
            if (!collider.Enabled)
            {
                lines.Add("ColliderEnabled = false");
            }

            if (collider.Kind != SceneColliderKind.Box)
            {
                lines.Add($"ColliderKind = {layout.ColliderKindEnumName}.{collider.Kind}");
            }

            if (!IsZero(collider.Center))
            {
                Vector3Data c = collider.Center;
                lines.Add(
                    $"ColliderCenter = new {layout.VectorTypeName}({WorldLiterals.FormatFloat(c.X)}, {WorldLiterals.FormatFloat(c.Y)}, {WorldLiterals.FormatFloat(c.Z)})");
            }

            if (collider.Kind == SceneColliderKind.Box && !IsOne(collider.Size))
            {
                Vector3Data s = collider.Size;
                lines.Add(
                    $"ColliderSize = new {layout.VectorTypeName}({WorldLiterals.FormatFloat(s.X)}, {WorldLiterals.FormatFloat(s.Y)}, {WorldLiterals.FormatFloat(s.Z)})");
            }

            if (collider.Kind == SceneColliderKind.Sphere && ShouldWriteFloat(collider.Radius, ColliderData.DefaultRadius))
            {
                lines.Add($"ColliderRadius = {WorldLiterals.FormatFloat(collider.Radius)}");
            }

            if (collider.IsTrigger)
            {
                lines.Add("ColliderIsTrigger = true");
            }
        }

        if (sceneObject.Collider2D is not null)
        {
            Collider2DData collider2D = sceneObject.Collider2D;
            lines.Add("HasCollider2D = true");
            if (!collider2D.Enabled)
            {
                lines.Add("Collider2DEnabled = false");
            }

            if (collider2D.Kind != SceneCollider2DKind.Box)
            {
                lines.Add($"Collider2DKind = {layout.Collider2DKindEnumName}.{collider2D.Kind}");
            }

            if (!IsZero(collider2D.Center))
            {
                Vector3Data c = collider2D.Center;
                lines.Add(
                    $"Collider2DCenter = new {layout.VectorTypeName}({WorldLiterals.FormatFloat(c.X)}, {WorldLiterals.FormatFloat(c.Y)}, {WorldLiterals.FormatFloat(c.Z)})");
            }

            if (collider2D.Kind == SceneCollider2DKind.Box && !IsOne(collider2D.Size))
            {
                Vector3Data s = collider2D.Size;
                lines.Add(
                    $"Collider2DSize = new {layout.VectorTypeName}({WorldLiterals.FormatFloat(s.X)}, {WorldLiterals.FormatFloat(s.Y)}, {WorldLiterals.FormatFloat(s.Z)})");
            }

            if (collider2D.Kind == SceneCollider2DKind.Circle && ShouldWriteFloat(collider2D.Radius, Collider2DData.DefaultRadius))
            {
                lines.Add($"Collider2DRadius = {WorldLiterals.FormatFloat(collider2D.Radius)}");
            }

            if (collider2D.IsTrigger)
            {
                lines.Add("Collider2DIsTrigger = true");
            }
        }

        if (sceneObject.Tags.Count > 0)
        {
            lines.Add($"Tags = {WorldLiterals.TagsExpression(sceneObject.Tags).ToFullString()}");
        }

        string body = string.Join("," + nl + indent, lines);
        return (ObjectCreationExpressionSyntax)SyntaxFactory.ParseExpression(
            $"new {layout.ObjectTypeName}{nl}        {{{nl}{indent}{body},{nl}        }}");
    }

    private static InitializerExpressionSyntax SetAssignment(
        InitializerExpressionSyntax initializer,
        string name,
        ExpressionSyntax? value,
        WorldFileLayout layout,
        ref bool changed)
    {
        int index = -1;
        AssignmentExpressionSyntax? current = null;
        for (int i = 0; i < initializer.Expressions.Count; i++)
        {
            if (initializer.Expressions[i] is AssignmentExpressionSyntax assignment
                && assignment.Left is IdentifierNameSyntax identifier
                && identifier.Identifier.Text == name)
            {
                index = i;
                current = assignment;
                break;
            }
        }

        if (value is null)
        {
            if (current is null)
            {
                return initializer;
            }

            if (IsExplicitDefault(name, current.Right))
            {
                return initializer;
            }

            changed = true;
            return initializer.WithExpressions(initializer.Expressions.RemoveAt(index));
        }

        if (current is not null)
        {
            if (AssignmentsEqual(current.Right, value))
            {
                return initializer;
            }

            changed = true;
            AssignmentExpressionSyntax replaced = current.WithRight(value.WithTriviaFrom(current.Right));
            return initializer.WithExpressions(initializer.Expressions.Replace(current, replaced));
        }

        changed = true;
        SyntaxTriviaList leading;
        if (initializer.Expressions.Count > 0)
        {
            leading = initializer.Expressions[^1].GetLeadingTrivia();
            if (leading.Count == 0)
            {
                leading = SyntaxFactory.TriviaList(
                    SyntaxFactory.EndOfLine(layout.NewLine),
                    SyntaxFactory.Whitespace("            "));
            }
        }
        else
        {
            leading = SyntaxFactory.TriviaList(
                SyntaxFactory.EndOfLine(layout.NewLine),
                SyntaxFactory.Whitespace("            "));
        }

        AssignmentExpressionSyntax added = SyntaxFactory
            .AssignmentExpression(
                SyntaxKind.SimpleAssignmentExpression,
                SyntaxFactory.IdentifierName(name),
                value)
            .WithLeadingTrivia(leading)
            .WithOperatorToken(
                SyntaxFactory.Token(SyntaxKind.EqualsToken)
                    .WithLeadingTrivia(SyntaxFactory.Space)
                    .WithTrailingTrivia(SyntaxFactory.Space));

        return initializer.WithExpressions(initializer.Expressions.Add(added));
    }

    private static bool AssignmentsEqual(ExpressionSyntax existing, ExpressionSyntax next)
    {
        if (WorldLiterals.TryReadFloat(existing, out float a) && WorldLiterals.TryReadFloat(next, out float b))
        {
            return MathF.Abs(a - b) <= 1e-5f;
        }

        if (WorldLiterals.TryReadString(existing, out string left) && WorldLiterals.TryReadString(next, out string right))
        {
            return left == right;
        }

        if (WorldLiterals.TryReadBool(existing, out bool eb) && WorldLiterals.TryReadBool(next, out bool nb))
        {
            return eb == nb;
        }

        if (WorldLiterals.TryReadInt(existing, out int ei) && WorldLiterals.TryReadInt(next, out int ni))
        {
            return ei == ni;
        }

        if (WorldLiterals.TryReadLightKind(existing, out SceneLightKind elk)
            && WorldLiterals.TryReadLightKind(next, out SceneLightKind nlk))
        {
            return elk == nlk;
        }

        if (WorldLiterals.TryReadColliderKind(existing, out SceneColliderKind eck)
            && WorldLiterals.TryReadColliderKind(next, out SceneColliderKind nck))
        {
            return eck == nck;
        }

        if (WorldLiterals.TryReadCollider2DKind(existing, out SceneCollider2DKind ec2)
            && WorldLiterals.TryReadCollider2DKind(next, out SceneCollider2DKind nc2))
        {
            return ec2 == nc2;
        }

        if (WorldLiterals.TryReadKind(existing, out SceneObjectKind ek) && WorldLiterals.TryReadKind(next, out SceneObjectKind nk))
        {
            return ek == nk;
        }

        if (WorldLiterals.TryReadMeshShape(existing, out MeshShape es) && WorldLiterals.TryReadMeshShape(next, out MeshShape ns))
        {
            return es == ns;
        }

        if (WorldLiterals.TryReadTextureFilter(existing, out SpriteFilter ef)
            && WorldLiterals.TryReadTextureFilter(next, out SpriteFilter nf))
        {
            return ef == nf;
        }

        if (WorldLiterals.TryReadVector(existing, out Vector3Data ev) && WorldLiterals.TryReadVector(next, out Vector3Data nv))
        {
            return VectorsEqual(ev, nv);
        }

        if (WorldLiterals.TryReadCamera(existing, out CameraSettings ec, out _)
            && WorldLiterals.TryReadCamera(next, out CameraSettings nc, out _))
        {
            return CamerasEqual(ec, nc);
        }

        if (WorldLiterals.TryReadLights(existing, out List<SceneLight> el, out _, out _)
            && WorldLiterals.TryReadLights(next, out List<SceneLight> nl, out _, out _))
        {
            return LightsEqual(el, nl);
        }

        if (WorldLiterals.TryReadMaps(existing, out List<EffectMapBinding> em, out _)
            && WorldLiterals.TryReadMaps(next, out List<EffectMapBinding> nm, out _))
        {
            return MapsEqual(em, nm);
        }

        if (WorldLiterals.TryReadParams(existing, out List<EffectParamBinding> ep, out _)
            && WorldLiterals.TryReadParams(next, out List<EffectParamBinding> np, out _))
        {
            return ParamsEqual(ep, np);
        }

        if (WorldLiterals.TryReadStringArray(existing, out string[] ea) && WorldLiterals.TryReadStringArray(next, out string[] na))
        {
            return ea.SequenceEqual(na);
        }

        return string.Equals(existing.ToString(), next.ToString(), StringComparison.Ordinal);
    }

    private static string? ReadIdFromElement(CollectionElementSyntax element)
    {
        return element is ExpressionElementSyntax expressionElement
               && expressionElement.Expression is ObjectCreationExpressionSyntax creation
            ? ReadId(creation)
            : null;
    }

    private static string? ReadId(ObjectCreationExpressionSyntax creation)
    {
        foreach (ExpressionSyntax expression in creation.Initializer!.Expressions)
        {
            if (expression is AssignmentExpressionSyntax assignment
                && assignment.Left is IdentifierNameSyntax name
                && name.Identifier.Text == "Id"
                && WorldLiterals.TryReadString(assignment.Right, out string id))
            {
                return id;
            }
        }

        return null;
    }

    private static bool IsExplicitDefault(string name, ExpressionSyntax existing) => name switch
    {
        "GroundY" => WorldLiterals.TryReadFloat(existing, out float groundY) && MathF.Abs(groundY) <= 1e-5f,
        "Asset" => WorldLiterals.TryReadString(existing, out string asset) && asset.Length == 0,
        "Parent" => WorldLiterals.TryReadString(existing, out string parent) && parent.Length == 0,
        "Rotation" => WorldLiterals.TryReadVector(existing, out Vector3Data rotation) && IsZero(rotation),
        "Scale" => WorldLiterals.TryReadVector(existing, out Vector3Data scale) && IsOne(scale),
        "Layer" => WorldLiterals.TryReadInt(existing, out int layer) && layer == 0,
        "Visible" => WorldLiterals.TryReadBool(existing, out bool visible) && visible,
        "RendererEnabled" => WorldLiterals.TryReadBool(existing, out bool rendererEnabled) && rendererEnabled,
        "Billboard" => WorldLiterals.TryReadBool(existing, out bool billboard) && !billboard,
        "Filter" => WorldLiterals.TryReadTextureFilter(existing, out SpriteFilter filter) && filter == SpriteFilter.Point,
        "Shape" => WorldLiterals.TryReadMeshShape(existing, out MeshShape shape) && shape == MeshShape.Cube,
        "Tags" => WorldLiterals.TryReadStringArray(existing, out string[] tags) && tags.Length == 0,
        "Effect" => WorldLiterals.TryReadString(existing, out string effect) && effect.Length == 0,
        "Maps" => WorldLiterals.TryReadMaps(existing, out List<EffectMapBinding> maps, out _) && maps.Count == 0,
        "Params" => WorldLiterals.TryReadParams(existing, out List<EffectParamBinding> parameters, out _) && parameters.Count == 0,
        "Lights" => WorldLiterals.TryReadLights(existing, out List<SceneLight> lights, out _, out _) && lights.Count == 0,
        "Target" => WorldLiterals.TryReadVector(existing, out Vector3Data target) && IsZero(target),
        "FovDegrees" => WorldLiterals.TryReadFloat(existing, out float fov) && MathF.Abs(fov - SceneCameras.DefaultFovDegrees) <= 1e-5f,
        "Main" => WorldLiterals.TryReadBool(existing, out bool main) && !main,
        "HasMesh" => WorldLiterals.TryReadBool(existing, out bool hasMesh) && !hasMesh,
        "HasSprite" => WorldLiterals.TryReadBool(existing, out bool hasSprite) && !hasSprite,
        "HasCamera" => WorldLiterals.TryReadBool(existing, out bool hasCamera) && !hasCamera,
        "CameraEnabled" => WorldLiterals.TryReadBool(existing, out bool cameraEnabled) && cameraEnabled,
        "HasLight" => WorldLiterals.TryReadBool(existing, out bool hasLight) && !hasLight,
        "LightEnabled" => WorldLiterals.TryReadBool(existing, out bool lightEnabled) && lightEnabled,
        "LightKind" => WorldLiterals.TryReadLightKind(existing, out SceneLightKind lightKind) && lightKind == SceneLightKind.Directional,
        "Color" => WorldLiterals.TryReadVector(existing, out Vector3Data color) && IsWhite(color),
        "Intensity" => WorldLiterals.TryReadFloat(existing, out float intensity) && MathF.Abs(intensity - 1f) <= 1e-5f,
        "Range" => WorldLiterals.TryReadFloat(existing, out float range) && MathF.Abs(range - 10f) <= 1e-5f,
        "InnerConeDegrees" => WorldLiterals.TryReadFloat(existing, out float inner) && MathF.Abs(inner - 20f) <= 1e-5f,
        "OuterConeDegrees" => WorldLiterals.TryReadFloat(existing, out float outer) && MathF.Abs(outer - 30f) <= 1e-5f,
        "ShadowType" => WorldLiterals.TryReadShadowType(existing, out LightShadowType shadowType) && shadowType == LightShadowType.Soft,
        "ShadowColor" => WorldLiterals.TryReadVector(existing, out Vector3Data shadowColor) && IsBlack(shadowColor),
        "ShadowStrength" => WorldLiterals.TryReadFloat(existing, out float shadowStrength) && MathF.Abs(shadowStrength - LightData.DefaultShadowStrength) <= 1e-5f,
        "ShadowResolution" => WorldLiterals.TryReadInt(existing, out int shadowResolution) && shadowResolution == LightData.DefaultShadowResolution,
        "ShadowBias" => WorldLiterals.TryReadFloat(existing, out float shadowBias) && MathF.Abs(shadowBias - LightData.DefaultShadowBias) <= 1e-5f,
        "ShadowNormalBias" => WorldLiterals.TryReadFloat(existing, out float shadowNormal) && MathF.Abs(shadowNormal - LightData.DefaultShadowNormalBias) <= 1e-5f,
        "ShadowNearPlane" => WorldLiterals.TryReadFloat(existing, out float shadowNear) && MathF.Abs(shadowNear - LightData.DefaultShadowNearPlane) <= 1e-5f,
        "HasCollider" => WorldLiterals.TryReadBool(existing, out bool hasCollider) && !hasCollider,
        "ColliderEnabled" => WorldLiterals.TryReadBool(existing, out bool colliderEnabled) && colliderEnabled,
        "ColliderKind" => WorldLiterals.TryReadColliderKind(existing, out SceneColliderKind colliderKind) && colliderKind == SceneColliderKind.Box,
        "ColliderCenter" => WorldLiterals.TryReadVector(existing, out Vector3Data colliderCenter) && IsZero(colliderCenter),
        "ColliderSize" => WorldLiterals.TryReadVector(existing, out Vector3Data colliderSize) && IsOne(colliderSize),
        "ColliderRadius" => WorldLiterals.TryReadFloat(existing, out float colliderRadius) && MathF.Abs(colliderRadius - ColliderData.DefaultRadius) <= 1e-5f,
        "ColliderIsTrigger" => WorldLiterals.TryReadBool(existing, out bool colliderIsTrigger) && !colliderIsTrigger,
        "HasCollider2D" => WorldLiterals.TryReadBool(existing, out bool hasCollider2D) && !hasCollider2D,
        "Collider2DEnabled" => WorldLiterals.TryReadBool(existing, out bool collider2DEnabled) && collider2DEnabled,
        "Collider2DKind" => WorldLiterals.TryReadCollider2DKind(existing, out SceneCollider2DKind collider2DKind) && collider2DKind == SceneCollider2DKind.Box,
        "Collider2DCenter" => WorldLiterals.TryReadVector(existing, out Vector3Data collider2DCenter) && IsZero(collider2DCenter),
        "Collider2DSize" => WorldLiterals.TryReadVector(existing, out Vector3Data collider2DSize) && IsOne(collider2DSize),
        "Collider2DRadius" => WorldLiterals.TryReadFloat(existing, out float collider2DRadius) && MathF.Abs(collider2DRadius - Collider2DData.DefaultRadius) <= 1e-5f,
        "Collider2DIsTrigger" => WorldLiterals.TryReadBool(existing, out bool collider2DIsTrigger) && !collider2DIsTrigger,
        _ => false
    };

    private static bool ShouldWriteFloat(float value, float defaultValue) => MathF.Abs(value - defaultValue) > 1e-5f;

    private static bool IsZero(Vector3Data value) =>
        MathF.Abs(value.X) <= 1e-5f && MathF.Abs(value.Y) <= 1e-5f && MathF.Abs(value.Z) <= 1e-5f;

    private static bool IsOne(Vector3Data value) =>
        MathF.Abs(value.X - 1f) <= 1e-5f && MathF.Abs(value.Y - 1f) <= 1e-5f && MathF.Abs(value.Z - 1f) <= 1e-5f;

    private static bool IsWhite(Vector3Data value) =>
        MathF.Abs(value.X - 1f) <= 1e-5f && MathF.Abs(value.Y - 1f) <= 1e-5f && MathF.Abs(value.Z - 1f) <= 1e-5f;

    private static bool IsBlack(Vector3Data value) =>
        MathF.Abs(value.X) <= 1e-5f && MathF.Abs(value.Y) <= 1e-5f && MathF.Abs(value.Z) <= 1e-5f;

    private static bool CamerasEqual(CameraSettings a, CameraSettings b) =>
        VectorsEqual(a.Position, b.Position)
        && VectorsEqual(a.Target, b.Target)
        && MathF.Abs(a.FovDegrees - b.FovDegrees) <= 1e-5f;

    private static bool LightsEqual(List<SceneLight> a, List<SceneLight> b)
    {
        SceneData left = SceneData.CreateEmpty("cmp");
        left.Settings.Lights = a;
        SceneData right = SceneData.CreateEmpty("cmp");
        right.Settings.Lights = b;
        return SceneEquivalence.AreEquivalent(left, right, out _);
    }

    private static bool ParamsEqual(List<EffectParamBinding> a, List<EffectParamBinding> b)
    {
        SceneData left = SceneData.CreateEmpty("cmp");
        left.Objects.Add(new SceneObject { Id = "a", Kind = SceneObjectKind.Mesh, Render = new RenderData { Params = a } });
        SceneData right = SceneData.CreateEmpty("cmp");
        right.Objects.Add(new SceneObject { Id = "a", Kind = SceneObjectKind.Mesh, Render = new RenderData { Params = b } });
        return SceneEquivalence.AreEquivalent(left, right, out _);
    }

    private static bool MapsEqual(List<EffectMapBinding> a, List<EffectMapBinding> b)
    {
        SceneData left = SceneData.CreateEmpty("cmp");
        left.Objects.Add(new SceneObject { Id = "a", Kind = SceneObjectKind.Mesh, Render = new RenderData { Maps = a } });
        SceneData right = SceneData.CreateEmpty("cmp");
        right.Objects.Add(new SceneObject { Id = "a", Kind = SceneObjectKind.Mesh, Render = new RenderData { Maps = b } });
        return SceneEquivalence.AreEquivalent(left, right, out _);
    }

    private static bool VectorsEqual(Vector3Data a, Vector3Data b) =>
        MathF.Abs(a.X - b.X) <= 1e-5f && MathF.Abs(a.Y - b.Y) <= 1e-5f && MathF.Abs(a.Z - b.Z) <= 1e-5f;
}
