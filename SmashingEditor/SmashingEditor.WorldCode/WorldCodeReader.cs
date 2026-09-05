using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using SmashingEditor.Core.Scenes;

namespace SmashingEditor.WorldCode;

public readonly struct WorldReadResult
{
    public required SceneData Scene { get; init; }

    public required WorldFileLayout Layout { get; init; }

    public required string Text { get; init; }
}

public static class WorldCodeReader
{
    public static WorldReadResult ReadFile(string path)
    {
        string text = File.ReadAllText(path);
        return Read(text, path);
    }

    public static WorldReadResult Read(string text, string path)
    {
        SyntaxTree tree = CSharpSyntaxTree.ParseText(text, path: path);
        IEnumerable<Diagnostic> errors = tree.GetDiagnostics()
            .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);

        Diagnostic? firstError = errors.FirstOrDefault();
        if (firstError is not null)
        {
            throw Fail(path, LineOf(firstError.Location), $"C# parse error: {firstError.GetMessage()}");
        }

        SyntaxNode root = tree.GetRoot();

        ClassDeclarationSyntax worldClass = FindWorldClass(root, path);
        string namespaceName = NamespaceOf(worldClass);
        string newLine = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";

        PropertyDeclarationSyntax settingsProperty = FindProperty(worldClass, WorldFileLayout.SettingsMemberName, path);
        PropertyDeclarationSyntax objectsProperty = FindProperty(worldClass, WorldFileLayout.ObjectsMemberName, path);

        InitializerExpressionSyntax settingsInitializer = RequireObjectInitializer(
            settingsProperty,
            WorldFileLayout.SettingsMemberName,
            path);
        CollectionExpressionSyntax objectsCollection = RequireCollection(objectsProperty, path);

        string settingsTypeName = TypeNameOf(settingsProperty.Type) ?? WorldFileLayout.DefaultSettingsTypeName;
        string objectTypeName = ArrayElementTypeName(objectsProperty.Type) ?? WorldFileLayout.DefaultObjectTypeName;

        List<SceneObject> objects = [];
        HashSet<string> ids = new(StringComparer.Ordinal);
        string kindEnumName = WorldFileLayout.DefaultKindEnumName;
        string meshShapeEnumName = WorldFileLayout.DefaultMeshShapeEnumName;
        string filterEnumName = WorldFileLayout.DefaultFilterEnumName;
        string vectorTypeName = WorldFileLayout.DefaultVectorTypeName;
        string lightKindEnumName = WorldFileLayout.DefaultLightKindEnumName;
        string shadowTypeEnumName = WorldFileLayout.DefaultShadowTypeEnumName;
        string colliderKindEnumName = WorldFileLayout.DefaultColliderKindEnumName;
        string collider2DKindEnumName = WorldFileLayout.DefaultCollider2DKindEnumName;

        foreach (CollectionElementSyntax element in objectsCollection.Elements)
        {
            if (element is not ExpressionElementSyntax expressionElement)
            {
                throw Fail(path, LineOf(element), "Objects entries must be object initializers, not spreads or other elements.");
            }

            if (expressionElement.Expression is not ObjectCreationExpressionSyntax creation
                || creation.Initializer is null)
            {
                throw Fail(
                    path,
                    LineOf(expressionElement),
                    "Each Objects entry must be `new TypeName { Name = literal, ... }`.");
            }

            objectTypeName = creation.Type.ToString();
            SceneObject parsed = ReadObject(
                creation,
                path,
                ref kindEnumName,
                ref meshShapeEnumName,
                ref filterEnumName,
                ref vectorTypeName,
                ref lightKindEnumName,
                ref shadowTypeEnumName,
                ref colliderKindEnumName,
                ref collider2DKindEnumName);
            if (!ids.Add(parsed.Id))
            {
                throw Fail(path, LineOf(creation), $"Duplicate id '{parsed.Id}'.");
            }

            objects.Add(parsed);
        }

        float groundY = 0f;
        CameraSettings? camera = null;
        string cameraTypeName = WorldFileLayout.DefaultCameraTypeName;
        List<SceneLight>? lights = null;
        string lightTypeName = WorldFileLayout.DefaultLightTypeName;
        foreach (ExpressionSyntax expression in settingsInitializer.Expressions)
        {
            if (expression is not AssignmentExpressionSyntax assignment
                || assignment.Left is not IdentifierNameSyntax name)
            {
                throw Fail(path, LineOf(expression), "Settings entries must be `Name = value` assignments.");
            }

            if (name.Identifier.Text == "GroundY")
            {
                if (!WorldLiterals.TryReadFloat(assignment.Right, out groundY))
                {
                    throw Fail(path, LineOf(assignment.Right), "GroundY must be a numeric literal.");
                }
            }
            else if (name.Identifier.Text == "Camera")
            {
                if (!WorldLiterals.TryReadCamera(assignment.Right, out CameraSettings parsed, out cameraTypeName))
                {
                    throw Fail(
                        path,
                        LineOf(assignment.Right),
                        "Camera must be `new CameraSettings { Position = new Vector3(...), Target = new Vector3(...), FovDegrees = n }`.");
                }

                camera = parsed;
                CaptureVectorTypeFromCamera(assignment.Right, ref vectorTypeName);
            }
            else if (name.Identifier.Text == "Lights")
            {
                if (!WorldLiterals.TryReadLights(assignment.Right, out List<SceneLight> parsedLights, out lightTypeName, out lightKindEnumName))
                {
                    throw Fail(
                        path,
                        LineOf(assignment.Right),
                        "Lights must be a collection of `new WorldLight { Id = \"...\", Kind = WorldLightKind.Directional, ... }`.");
                }

                lights = parsedLights;
            }
        }

        SceneData scene = new()
        {
            Name = worldClass.Identifier.Text,
            Settings = new SceneSettings { GroundY = groundY, Camera = camera, Lights = lights is { Count: > 0 } ? lights : null },
            Objects = objects
        };

        SceneLights.PromoteSettingsLights(scene);
        SceneComponents.MigrateLegacyKind(scene);

        IReadOnlyList<string> validation = SceneValidator.Validate(scene);
        if (validation.Count > 0)
        {
            throw Fail(path, LineOf(objectsProperty), string.Join(" ", validation));
        }

        return new WorldReadResult
        {
            Scene = scene,
            Text = text,
            Layout = new WorldFileLayout
            {
                ObjectTypeName = objectTypeName,
                KindEnumName = kindEnumName,
                MeshShapeEnumName = meshShapeEnumName,
                FilterEnumName = filterEnumName,
                SettingsTypeName = settingsTypeName,
                VectorTypeName = vectorTypeName,
                CameraTypeName = cameraTypeName,
                LightTypeName = lightTypeName,
                LightKindEnumName = lightKindEnumName,
                ShadowTypeEnumName = shadowTypeEnumName,
                ColliderKindEnumName = colliderKindEnumName,
                Collider2DKindEnumName = collider2DKindEnumName,
                ClassName = worldClass.Identifier.Text,
                NamespaceName = namespaceName,
                NewLine = newLine
            }
        };
    }

    private static SceneObject ReadObject(
        ObjectCreationExpressionSyntax creation,
        string path,
        ref string kindEnumName,
        ref string meshShapeEnumName,
        ref string filterEnumName,
        ref string vectorTypeName,
        ref string lightKindEnumName,
        ref string shadowTypeEnumName,
        ref string colliderKindEnumName,
        ref string collider2DKindEnumName)
    {
        string id = string.Empty;
        SceneObjectKind kind = SceneObjectKind.None;
        MeshShape shape = MeshShape.Cube;
        string asset = string.Empty;
        Vector3Data position = Vector3Data.Zero;
        Vector3Data rotation = Vector3Data.Zero;
        Vector3Data scale = Vector3Data.One;
        int layer = 0;
        bool visible = true;
        bool rendererEnabled = true;
        bool billboard = false;
        SpriteFilter filter = SpriteFilter.Point;
        string? effect = null;
        List<EffectMapBinding>? maps = null;
        List<EffectParamBinding>? parameters = null;
        Vector3Data cameraTarget = Vector3Data.Zero;
        float fovDegrees = SceneCameras.DefaultFovDegrees;
        bool cameraMain = false;
        bool hasCameraTarget = false;
        bool hasFov = false;
        bool hasMain = false;
        bool hasHasCamera = false;
        bool cameraEnabled = true;
        bool hasRotation = false;
        SceneLightKind lightKind = SceneLightKind.Directional;
        Vector3Data lightColor = new(1f, 1f, 1f);
        float intensity = 1f;
        float range = 10f;
        float innerCone = 20f;
        float outerCone = 30f;
        bool hasLightKind = false;
        bool hasHasLight = false;
        bool hasHasMesh = false;
        bool hasHasSprite = false;
        bool lightEnabled = true;
        bool hasColor = false;
        bool hasIntensity = false;
        bool hasRange = false;
        bool hasInnerCone = false;
        bool hasOuterCone = false;
        LightShadowType shadowType = LightShadowType.Soft;
        Vector3Data shadowColor = Vector3Data.Zero;
        float shadowStrength = LightData.DefaultShadowStrength;
        int shadowResolution = LightData.DefaultShadowResolution;
        float shadowBias = LightData.DefaultShadowBias;
        float shadowNormalBias = LightData.DefaultShadowNormalBias;
        float shadowNearPlane = LightData.DefaultShadowNearPlane;
        bool hasShadowType = false;
        bool hasShadowColor = false;
        bool hasShadowStrength = false;
        bool hasShadowResolution = false;
        bool hasShadowBias = false;
        bool hasShadowNormalBias = false;
        bool hasShadowNearPlane = false;
        bool hasHasCollider = false;
        bool colliderEnabled = true;
        SceneColliderKind colliderKind = SceneColliderKind.Box;
        Vector3Data colliderCenter = Vector3Data.Zero;
        Vector3Data colliderSize = Vector3Data.One;
        float colliderRadius = ColliderData.DefaultRadius;
        bool colliderIsTrigger = false;
        bool hasColliderKind = false;
        bool hasColliderCenter = false;
        bool hasColliderSize = false;
        bool hasColliderRadius = false;
        bool hasColliderIsTrigger = false;
        bool hasHasCollider2D = false;
        bool collider2DEnabled = true;
        SceneCollider2DKind collider2DKind = SceneCollider2DKind.Box;
        Vector3Data collider2DCenter = Vector3Data.Zero;
        Vector3Data collider2DSize = Vector3Data.One;
        float collider2DRadius = Collider2DData.DefaultRadius;
        bool collider2DIsTrigger = false;
        bool hasCollider2DKind = false;
        bool hasCollider2DCenter = false;
        bool hasCollider2DSize = false;
        bool hasCollider2DRadius = false;
        bool hasCollider2DIsTrigger = false;
        string? parent = null;
        string[] tags = [];
        bool hasId = false;
        bool hasPosition = false;

        foreach (ExpressionSyntax expression in creation.Initializer!.Expressions)
        {
            if (expression is not AssignmentExpressionSyntax assignment
                || assignment.Left is not IdentifierNameSyntax name)
            {
                throw Fail(path, LineOf(expression), "Object entries must be `Name = literal` assignments.");
            }

            string property = name.Identifier.Text;
            int line = LineOf(assignment.Right);

            switch (property)
            {
                case "Id":
                    if (!WorldLiterals.TryReadString(assignment.Right, out id))
                    {
                        throw Fail(path, line, "Id must be a string literal.");
                    }

                    hasId = true;
                    break;
                case "Kind":
                    if (assignment.Right is MemberAccessExpressionSyntax member)
                    {
                        kindEnumName = member.Expression.ToString();
                    }

                    if (!WorldLiterals.TryReadKind(assignment.Right, out kind))
                    {
                        throw Fail(path, line, "Kind must be an enum member such as WorldObjectKind.Mesh.");
                    }

                    break;
                case "HasMesh":
                    if (!WorldLiterals.TryReadBool(assignment.Right, out bool hasMeshFlag))
                    {
                        throw Fail(path, line, "HasMesh must be true or false.");
                    }

                    hasHasMesh = hasMeshFlag;
                    break;
                case "HasSprite":
                    if (!WorldLiterals.TryReadBool(assignment.Right, out bool hasSpriteFlag))
                    {
                        throw Fail(path, line, "HasSprite must be true or false.");
                    }

                    hasHasSprite = hasSpriteFlag;
                    break;
                case "Shape":
                    if (assignment.Right is MemberAccessExpressionSyntax shapeMember)
                    {
                        meshShapeEnumName = shapeMember.Expression.ToString();
                    }

                    if (!WorldLiterals.TryReadMeshShape(assignment.Right, out shape))
                    {
                        throw Fail(path, line, "Shape must be an enum member such as WorldMeshShape.Sphere.");
                    }

                    break;
                case "Asset":
                    if (!WorldLiterals.TryReadString(assignment.Right, out asset))
                    {
                        throw Fail(path, line, "Asset must be a string literal.");
                    }

                    break;
                case "Parent":
                    if (!WorldLiterals.TryReadString(assignment.Right, out string parentId) || string.IsNullOrWhiteSpace(parentId))
                    {
                        throw Fail(path, line, "Parent must be a string literal.");
                    }

                    parent = parentId;
                    break;
                case "Position":
                    CaptureVectorType(assignment.Right, ref vectorTypeName);
                    if (!WorldLiterals.TryReadVector(assignment.Right, out position))
                    {
                        throw Fail(path, line, "Position must be `new Vector3(x, y, z)` with numeric literals.");
                    }

                    hasPosition = true;
                    break;
                case "Rotation":
                    CaptureVectorType(assignment.Right, ref vectorTypeName);
                    if (!WorldLiterals.TryReadVector(assignment.Right, out rotation))
                    {
                        throw Fail(path, line, "Rotation must be `new Vector3(x, y, z)` with numeric literals.");
                    }

                    hasRotation = true;
                    break;
                case "Scale":
                    CaptureVectorType(assignment.Right, ref vectorTypeName);
                    if (!WorldLiterals.TryReadVector(assignment.Right, out scale))
                    {
                        throw Fail(path, line, "Scale must be `new Vector3(x, y, z)` with numeric literals.");
                    }

                    break;
                case "Layer":
                    if (!WorldLiterals.TryReadInt(assignment.Right, out layer))
                    {
                        throw Fail(path, line, "Layer must be an integer literal.");
                    }

                    break;
                case "Visible":
                    if (!WorldLiterals.TryReadBool(assignment.Right, out visible))
                    {
                        throw Fail(path, line, "Visible must be true or false.");
                    }

                    break;
                case "RendererEnabled":
                    if (!WorldLiterals.TryReadBool(assignment.Right, out rendererEnabled))
                    {
                        throw Fail(path, line, "RendererEnabled must be true or false.");
                    }

                    break;
                case "Billboard":
                    if (!WorldLiterals.TryReadBool(assignment.Right, out billboard))
                    {
                        throw Fail(path, line, "Billboard must be true or false.");
                    }

                    break;
                case "Filter":
                    if (assignment.Right is MemberAccessExpressionSyntax filterMember)
                    {
                        filterEnumName = filterMember.Expression.ToString();
                    }

                    if (!WorldLiterals.TryReadTextureFilter(assignment.Right, out filter))
                    {
                        throw Fail(path, line, "Filter must be an enum member such as WorldTextureFilter.Linear.");
                    }

                    break;
                case "Effect":
                    if (!WorldLiterals.TryReadString(assignment.Right, out string effectName) || string.IsNullOrWhiteSpace(effectName))
                    {
                        throw Fail(path, line, "Effect must be a string literal.");
                    }

                    effect = effectName;
                    break;
                case "Maps":
                    if (!WorldLiterals.TryReadMaps(assignment.Right, out List<EffectMapBinding> parsedMaps, out _))
                    {
                        throw Fail(
                            path,
                            line,
                            "Maps must be a collection of `new WorldEffectMap { Parameter = \"MaskTexture\", Asset = \"props/mask\" }`.");
                    }

                    maps = parsedMaps;
                    break;
                case "Params":
                    if (!WorldLiterals.TryReadParams(assignment.Right, out List<EffectParamBinding> parsedParams, out _))
                    {
                        throw Fail(
                            path,
                            line,
                            "Params must be a collection of `new WorldEffectParam { Name = \"TintColor\", Value = [1.15f, 0.95f, 0.75f] }`.");
                    }

                    parameters = parsedParams;
                    break;
                case "Target":
                    CaptureVectorType(assignment.Right, ref vectorTypeName);
                    if (!WorldLiterals.TryReadVector(assignment.Right, out cameraTarget))
                    {
                        throw Fail(path, line, "Target must be `new Vector3(x, y, z)` with numeric literals.");
                    }

                    hasCameraTarget = true;
                    break;
                case "FovDegrees":
                    if (!WorldLiterals.TryReadFloat(assignment.Right, out fovDegrees))
                    {
                        throw Fail(path, line, "FovDegrees must be a numeric literal.");
                    }

                    hasFov = true;
                    break;
                case "Main":
                    if (!WorldLiterals.TryReadBool(assignment.Right, out cameraMain))
                    {
                        throw Fail(path, line, "Main must be true or false.");
                    }

                    hasMain = true;
                    break;
                case "HasCamera":
                    if (!WorldLiterals.TryReadBool(assignment.Right, out bool hasCameraFlag))
                    {
                        throw Fail(path, line, "HasCamera must be true or false.");
                    }

                    hasHasCamera = hasCameraFlag;
                    break;
                case "CameraEnabled":
                    if (!WorldLiterals.TryReadBool(assignment.Right, out cameraEnabled))
                    {
                        throw Fail(path, line, "CameraEnabled must be true or false.");
                    }

                    break;
                case "HasLight":
                    if (!WorldLiterals.TryReadBool(assignment.Right, out bool hasLightFlag))
                    {
                        throw Fail(path, line, "HasLight must be true or false.");
                    }

                    hasHasLight = hasLightFlag;
                    break;
                case "LightEnabled":
                    if (!WorldLiterals.TryReadBool(assignment.Right, out lightEnabled))
                    {
                        throw Fail(path, line, "LightEnabled must be true or false.");
                    }

                    break;
                case "LightKind":
                    if (assignment.Right is MemberAccessExpressionSyntax lightKindMember)
                    {
                        lightKindEnumName = lightKindMember.Expression.ToString();
                    }

                    if (!WorldLiterals.TryReadLightKind(assignment.Right, out lightKind))
                    {
                        throw Fail(path, line, "LightKind must be an enum member such as WorldLightKind.Directional.");
                    }

                    hasLightKind = true;
                    break;
                case "Color":
                    CaptureVectorType(assignment.Right, ref vectorTypeName);
                    if (!WorldLiterals.TryReadVector(assignment.Right, out lightColor))
                    {
                        throw Fail(path, line, "Color must be `new Vector3(x, y, z)` with numeric literals.");
                    }

                    hasColor = true;
                    break;
                case "Intensity":
                    if (!WorldLiterals.TryReadFloat(assignment.Right, out intensity))
                    {
                        throw Fail(path, line, "Intensity must be a numeric literal.");
                    }

                    hasIntensity = true;
                    break;
                case "Range":
                    if (!WorldLiterals.TryReadFloat(assignment.Right, out range))
                    {
                        throw Fail(path, line, "Range must be a numeric literal.");
                    }

                    hasRange = true;
                    break;
                case "InnerConeDegrees":
                    if (!WorldLiterals.TryReadFloat(assignment.Right, out innerCone))
                    {
                        throw Fail(path, line, "InnerConeDegrees must be a numeric literal.");
                    }

                    hasInnerCone = true;
                    break;
                case "OuterConeDegrees":
                    if (!WorldLiterals.TryReadFloat(assignment.Right, out outerCone))
                    {
                        throw Fail(path, line, "OuterConeDegrees must be a numeric literal.");
                    }

                    hasOuterCone = true;
                    break;
                case "ShadowType":
                    if (assignment.Right is MemberAccessExpressionSyntax shadowTypeMember)
                    {
                        shadowTypeEnumName = shadowTypeMember.Expression.ToString();
                    }

                    if (!WorldLiterals.TryReadShadowType(assignment.Right, out shadowType))
                    {
                        throw Fail(path, line, "ShadowType must be an enum member such as WorldShadowType.Soft.");
                    }

                    hasShadowType = true;
                    break;
                case "ShadowColor":
                    CaptureVectorType(assignment.Right, ref vectorTypeName);
                    if (!WorldLiterals.TryReadVector(assignment.Right, out shadowColor))
                    {
                        throw Fail(path, line, "ShadowColor must be `new Vector3(x, y, z)` with numeric literals.");
                    }

                    hasShadowColor = true;
                    break;
                case "ShadowStrength":
                    if (!WorldLiterals.TryReadFloat(assignment.Right, out shadowStrength))
                    {
                        throw Fail(path, line, "ShadowStrength must be a numeric literal.");
                    }

                    hasShadowStrength = true;
                    break;
                case "ShadowResolution":
                    if (!WorldLiterals.TryReadInt(assignment.Right, out shadowResolution))
                    {
                        throw Fail(path, line, "ShadowResolution must be an integer literal.");
                    }

                    hasShadowResolution = true;
                    break;
                case "ShadowBias":
                    if (!WorldLiterals.TryReadFloat(assignment.Right, out shadowBias))
                    {
                        throw Fail(path, line, "ShadowBias must be a numeric literal.");
                    }

                    hasShadowBias = true;
                    break;
                case "ShadowNormalBias":
                    if (!WorldLiterals.TryReadFloat(assignment.Right, out shadowNormalBias))
                    {
                        throw Fail(path, line, "ShadowNormalBias must be a numeric literal.");
                    }

                    hasShadowNormalBias = true;
                    break;
                case "ShadowNearPlane":
                    if (!WorldLiterals.TryReadFloat(assignment.Right, out shadowNearPlane))
                    {
                        throw Fail(path, line, "ShadowNearPlane must be a numeric literal.");
                    }

                    hasShadowNearPlane = true;
                    break;
                case "HasCollider":
                    if (!WorldLiterals.TryReadBool(assignment.Right, out bool hasColliderFlag))
                    {
                        throw Fail(path, line, "HasCollider must be true or false.");
                    }

                    hasHasCollider = hasColliderFlag;
                    break;
                case "ColliderEnabled":
                    if (!WorldLiterals.TryReadBool(assignment.Right, out colliderEnabled))
                    {
                        throw Fail(path, line, "ColliderEnabled must be true or false.");
                    }

                    break;
                case "ColliderKind":
                    if (!WorldLiterals.TryReadColliderKind(assignment.Right, out colliderKind))
                    {
                        throw Fail(path, line, "ColliderKind must be an enum member such as WorldColliderKind.Box.");
                    }

                    if (assignment.Right is MemberAccessExpressionSyntax colliderKindMember)
                    {
                        colliderKindEnumName = colliderKindMember.Expression.ToString();
                    }

                    hasColliderKind = true;
                    break;
                case "ColliderCenter":
                    if (!WorldLiterals.TryReadVector(assignment.Right, out colliderCenter))
                    {
                        throw Fail(path, line, "ColliderCenter must be `new Vector3(x, y, z)` with numeric literals.");
                    }

                    CaptureVectorType(assignment.Right, ref vectorTypeName);
                    hasColliderCenter = true;
                    break;
                case "ColliderSize":
                    if (!WorldLiterals.TryReadVector(assignment.Right, out colliderSize))
                    {
                        throw Fail(path, line, "ColliderSize must be `new Vector3(x, y, z)` with numeric literals.");
                    }

                    CaptureVectorType(assignment.Right, ref vectorTypeName);
                    hasColliderSize = true;
                    break;
                case "ColliderRadius":
                    if (!WorldLiterals.TryReadFloat(assignment.Right, out colliderRadius))
                    {
                        throw Fail(path, line, "ColliderRadius must be a numeric literal.");
                    }

                    hasColliderRadius = true;
                    break;
                case "ColliderIsTrigger":
                    if (!WorldLiterals.TryReadBool(assignment.Right, out colliderIsTrigger))
                    {
                        throw Fail(path, line, "ColliderIsTrigger must be true or false.");
                    }

                    hasColliderIsTrigger = true;
                    break;
                case "HasCollider2D":
                    if (!WorldLiterals.TryReadBool(assignment.Right, out bool hasCollider2DFlag))
                    {
                        throw Fail(path, line, "HasCollider2D must be true or false.");
                    }

                    hasHasCollider2D = hasCollider2DFlag;
                    break;
                case "Collider2DEnabled":
                    if (!WorldLiterals.TryReadBool(assignment.Right, out collider2DEnabled))
                    {
                        throw Fail(path, line, "Collider2DEnabled must be true or false.");
                    }

                    break;
                case "Collider2DKind":
                    if (!WorldLiterals.TryReadCollider2DKind(assignment.Right, out collider2DKind))
                    {
                        throw Fail(path, line, "Collider2DKind must be an enum member such as WorldCollider2DKind.Box.");
                    }

                    if (assignment.Right is MemberAccessExpressionSyntax collider2DKindMember)
                    {
                        collider2DKindEnumName = collider2DKindMember.Expression.ToString();
                    }

                    hasCollider2DKind = true;
                    break;
                case "Collider2DCenter":
                    if (!WorldLiterals.TryReadVector(assignment.Right, out collider2DCenter))
                    {
                        throw Fail(path, line, "Collider2DCenter must be `new Vector3(x, y, z)` with numeric literals.");
                    }

                    CaptureVectorType(assignment.Right, ref vectorTypeName);
                    hasCollider2DCenter = true;
                    break;
                case "Collider2DSize":
                    if (!WorldLiterals.TryReadVector(assignment.Right, out collider2DSize))
                    {
                        throw Fail(path, line, "Collider2DSize must be `new Vector3(x, y, z)` with numeric literals.");
                    }

                    CaptureVectorType(assignment.Right, ref vectorTypeName);
                    hasCollider2DSize = true;
                    break;
                case "Collider2DRadius":
                    if (!WorldLiterals.TryReadFloat(assignment.Right, out collider2DRadius))
                    {
                        throw Fail(path, line, "Collider2DRadius must be a numeric literal.");
                    }

                    hasCollider2DRadius = true;
                    break;
                case "Collider2DIsTrigger":
                    if (!WorldLiterals.TryReadBool(assignment.Right, out collider2DIsTrigger))
                    {
                        throw Fail(path, line, "Collider2DIsTrigger must be true or false.");
                    }

                    hasCollider2DIsTrigger = true;
                    break;
                case "Tags":
                    if (!WorldLiterals.TryReadStringArray(assignment.Right, out tags))
                    {
                        throw Fail(path, line, "Tags must be a collection of string literals, e.g. [\"solid\"].");
                    }

                    break;
                default:
                    // Extra properties are preserved on save; they are not editable.
                    break;
            }
        }

        if (!hasId)
        {
            throw Fail(path, LineOf(creation), "Object is missing Id.");
        }

        if (!hasPosition)
        {
            throw Fail(path, LineOf(creation), $"Object '{id}' is missing Position.");
        }

        CameraData? camera = null;
        if (kind == SceneObjectKind.Camera || hasCameraTarget || hasFov || hasMain || hasHasCamera)
        {
            camera = new CameraData
            {
                Enabled = cameraEnabled,
                Main = cameraMain,
                FovDegrees = fovDegrees
            };
            if (!hasRotation)
            {
                rotation = SceneCameras.LookRotation(position, cameraTarget);
            }
        }

        LightData? light = null;
        if (kind == SceneObjectKind.Light || hasHasLight || hasLightKind || hasColor || hasIntensity || hasRange || hasInnerCone || hasOuterCone
            || hasShadowType || hasShadowColor || hasShadowStrength || hasShadowResolution || hasShadowBias || hasShadowNormalBias || hasShadowNearPlane)
        {
            light = new LightData
            {
                Enabled = lightEnabled,
                Kind = lightKind,
                Color = lightColor,
                Intensity = intensity,
                Range = range,
                InnerConeDegrees = innerCone,
                OuterConeDegrees = outerCone,
                ShadowType = shadowType,
                ShadowColor = shadowColor,
                ShadowStrength = shadowStrength,
                ShadowResolution = shadowResolution,
                ShadowBias = shadowBias,
                ShadowNormalBias = shadowNormalBias,
                ShadowNearPlane = shadowNearPlane
            };
        }

        ColliderData? collider = null;
        if (hasHasCollider || hasColliderKind || hasColliderCenter || hasColliderSize || hasColliderRadius || hasColliderIsTrigger)
        {
            collider = new ColliderData
            {
                Enabled = colliderEnabled,
                Kind = colliderKind,
                Center = colliderCenter,
                Size = colliderSize,
                Radius = colliderRadius,
                IsTrigger = colliderIsTrigger
            };
        }

        Collider2DData? collider2D = null;
        if (hasHasCollider2D || hasCollider2DKind || hasCollider2DCenter || hasCollider2DSize || hasCollider2DRadius || hasCollider2DIsTrigger)
        {
            collider2D = new Collider2DData
            {
                Enabled = collider2DEnabled,
                Kind = collider2DKind,
                Center = collider2DCenter,
                Size = collider2DSize,
                Radius = collider2DRadius,
                IsTrigger = collider2DIsTrigger
            };
        }

        return new SceneObject
        {
            Id = id,
            Kind = kind,
            Shape = shape,
            Asset = asset,
            Parent = parent,
            Transform = new TransformData { Position = position, Rotation = rotation, Scale = scale },
            Render = new RenderData
            {
                Layer = layer,
                Visible = visible,
                Enabled = rendererEnabled,
                Billboard = billboard,
                Filter = filter,
                Effect = effect,
                Maps = maps,
                Params = parameters
            },
            Mesh = kind == SceneObjectKind.Mesh || hasHasMesh
                ? new MeshData { Enabled = rendererEnabled }
                : null,
            Sprite = kind == SceneObjectKind.Sprite || hasHasSprite
                ? new SpriteData { Enabled = rendererEnabled }
                : null,
            Camera = camera,
            Light = light,
            Collider = collider,
            Collider2D = collider2D,
            Tags = [.. tags]
        };
    }

    private static void CaptureVectorType(ExpressionSyntax expression, ref string vectorTypeName)
    {
        if (expression is ObjectCreationExpressionSyntax creation)
        {
            vectorTypeName = creation.Type.ToString();
        }
    }

    private static void CaptureVectorTypeFromCamera(ExpressionSyntax expression, ref string vectorTypeName)
    {
        InitializerExpressionSyntax? initializer = expression switch
        {
            ObjectCreationExpressionSyntax creation => creation.Initializer,
            ImplicitObjectCreationExpressionSyntax implicitCreation => implicitCreation.Initializer,
            _ => null
        };

        if (initializer is null)
        {
            return;
        }

        foreach (ExpressionSyntax entry in initializer.Expressions)
        {
            if (entry is AssignmentExpressionSyntax assignment
                && assignment.Left is IdentifierNameSyntax name
                && (name.Identifier.Text is "Position" or "Target"))
            {
                CaptureVectorType(assignment.Right, ref vectorTypeName);
            }
        }
    }

    /// <summary>
    /// True when the file has a class with an <c>Objects</c> property (used only as a glob fallback).
    /// </summary>
    public static bool LooksLikeWorldFile(string path)
    {
        try
        {
            string text = File.ReadAllText(path);
            SyntaxTree tree = CSharpSyntaxTree.ParseText(text, path: path);
            return TryFindWorldClass(tree.GetRoot()) is not null;
        }
        catch (IOException)
        {
            return false;
        }
    }

    private static ClassDeclarationSyntax FindWorldClass(SyntaxNode root, string path) =>
        TryFindWorldClass(root)
        ?? throw Fail(path, 1, $"No class with an `{WorldFileLayout.ObjectsMemberName}` property was found.");

    private static ClassDeclarationSyntax? TryFindWorldClass(SyntaxNode root)
    {
        foreach (ClassDeclarationSyntax declaration in root.DescendantNodes().OfType<ClassDeclarationSyntax>())
        {
            if (declaration.Members.OfType<PropertyDeclarationSyntax>()
                .Any(property => property.Identifier.Text == WorldFileLayout.ObjectsMemberName))
            {
                return declaration;
            }
        }

        return null;
    }

    private static PropertyDeclarationSyntax FindProperty(ClassDeclarationSyntax worldClass, string name, string path)
    {
        PropertyDeclarationSyntax? property = worldClass.Members
            .OfType<PropertyDeclarationSyntax>()
            .FirstOrDefault(candidate => candidate.Identifier.Text == name);

        if (property is null)
        {
            throw Fail(path, LineOf(worldClass), $"Missing `{name}` property.");
        }

        return property;
    }

    private static InitializerExpressionSyntax RequireObjectInitializer(
        PropertyDeclarationSyntax property,
        string name,
        string path)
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
            throw Fail(
                path,
                LineOf(property),
                $"`{name}` must be assigned an object initializer (`new TypeName {{ ... }}` or `new() {{ ... }}`).");
        }

        return initializer;
    }

    private static CollectionExpressionSyntax RequireCollection(PropertyDeclarationSyntax property, string path)
    {
        if (property.Initializer?.Value is CollectionExpressionSyntax collection)
        {
            return collection;
        }

        throw Fail(
            path,
            LineOf(property),
            "`Objects` must be a collection expression of object initializers (`= [ ... ];`).");
    }

    private static string NamespaceOf(ClassDeclarationSyntax declaration)
    {
        return declaration.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().FirstOrDefault()?.Name.ToString()
               ?? string.Empty;
    }

    private static string? TypeNameOf(TypeSyntax type) => type.ToString();

    private static string? ArrayElementTypeName(TypeSyntax type) => type switch
    {
        ArrayTypeSyntax array => array.ElementType.ToString(),
        _ => null
    };

    private static int LineOf(SyntaxNode node) =>
        node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;

    private static int LineOf(Location location) =>
        location.GetLineSpan().StartLinePosition.Line + 1;

    private static WorldCodeFormatException Fail(string path, int line, string reason) =>
        new(path, line, reason);
}
