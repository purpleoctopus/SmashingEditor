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
            SceneObject parsed = ReadObject(creation, path, ref kindEnumName, ref meshShapeEnumName, ref filterEnumName, ref vectorTypeName);
            if (!ids.Add(parsed.Id))
            {
                throw Fail(path, LineOf(creation), $"Duplicate id '{parsed.Id}'.");
            }

            objects.Add(parsed);
        }

        float groundY = 0f;
        CameraSettings? camera = null;
        string cameraTypeName = WorldFileLayout.DefaultCameraTypeName;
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
        }

        SceneData scene = new()
        {
            Name = worldClass.Identifier.Text,
            Settings = new SceneSettings { GroundY = groundY, Camera = camera },
            Objects = objects
        };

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
        ref string vectorTypeName)
    {
        string id = string.Empty;
        SceneObjectKind kind = SceneObjectKind.Mesh;
        MeshShape shape = MeshShape.Cube;
        string asset = string.Empty;
        Vector3Data position = Vector3Data.Zero;
        Vector3Data rotation = Vector3Data.Zero;
        Vector3Data scale = Vector3Data.One;
        int layer = 0;
        bool visible = true;
        bool billboard = false;
        SpriteFilter filter = SpriteFilter.Point;
        string[] tags = [];
        bool hasId = false;
        bool hasKind = false;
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

                    hasKind = true;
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

        if (!hasKind)
        {
            throw Fail(path, LineOf(creation), $"Object '{id}' is missing Kind.");
        }

        if (!hasPosition)
        {
            throw Fail(path, LineOf(creation), $"Object '{id}' is missing Position.");
        }

        return new SceneObject
        {
            Id = id,
            Kind = kind,
            Shape = shape,
            Asset = asset,
            Transform = new TransformData { Position = position, Rotation = rotation, Scale = scale },
            Render = new RenderData { Layer = layer, Visible = visible, Billboard = billboard, Filter = filter },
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
