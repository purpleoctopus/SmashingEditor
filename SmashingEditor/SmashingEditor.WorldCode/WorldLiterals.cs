using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using SmashingEditor.Core.Scenes;

namespace SmashingEditor.WorldCode;

internal static class WorldLiterals
{
    public static bool TryReadString(ExpressionSyntax expression, out string value)
    {
        if (expression is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.StringLiteralExpression))
        {
            value = literal.Token.ValueText;
            return true;
        }

        value = string.Empty;
        return false;
    }

    public static bool TryReadBool(ExpressionSyntax expression, out bool value)
    {
        if (expression.IsKind(SyntaxKind.TrueLiteralExpression))
        {
            value = true;
            return true;
        }

        if (expression.IsKind(SyntaxKind.FalseLiteralExpression))
        {
            value = false;
            return true;
        }

        value = false;
        return false;
    }

    public static bool TryReadInt(ExpressionSyntax expression, out int value)
    {
        if (!TryReadSignedNumber(expression, out float number) || number != MathF.Truncate(number))
        {
            value = 0;
            return false;
        }

        value = (int)number;
        return true;
    }

    public static bool TryReadFloat(ExpressionSyntax expression, out float value) =>
        TryReadSignedNumber(expression, out value);

    public static bool TryReadKind(ExpressionSyntax expression, out SceneObjectKind kind)
    {
        kind = default;
        if (expression is not MemberAccessExpressionSyntax member)
        {
            return false;
        }

        return Enum.TryParse(member.Name.Identifier.Text, ignoreCase: false, out kind)
               && Enum.IsDefined(kind);
    }

    public static bool TryReadMeshShape(ExpressionSyntax expression, out MeshShape shape)
    {
        shape = default;
        if (expression is not MemberAccessExpressionSyntax member)
        {
            return false;
        }

        return Enum.TryParse(member.Name.Identifier.Text, ignoreCase: false, out shape)
               && Enum.IsDefined(shape);
    }

    public static bool TryReadTextureFilter(ExpressionSyntax expression, out SpriteFilter filter)
    {
        filter = default;
        if (expression is not MemberAccessExpressionSyntax member)
        {
            return false;
        }

        return Enum.TryParse(member.Name.Identifier.Text, ignoreCase: false, out filter)
               && Enum.IsDefined(filter);
    }

    public static bool TryReadVector(ExpressionSyntax expression, out Vector3Data vector)
    {
        vector = default;
        if (expression is not ObjectCreationExpressionSyntax creation
            || creation.ArgumentList is null
            || creation.ArgumentList.Arguments.Count != 3)
        {
            return false;
        }

        if (!TryReadFloat(creation.ArgumentList.Arguments[0].Expression, out float x)
            || !TryReadFloat(creation.ArgumentList.Arguments[1].Expression, out float y)
            || !TryReadFloat(creation.ArgumentList.Arguments[2].Expression, out float z))
        {
            return false;
        }

        vector = new Vector3Data(x, y, z);
        return true;
    }

    public static bool TryReadStringArray(ExpressionSyntax expression, out string[] values)
    {
        if (expression is not CollectionExpressionSyntax collection)
        {
            values = [];
            return false;
        }

        string[] parsed = new string[collection.Elements.Count];
        for (int i = 0; i < collection.Elements.Count; i++)
        {
            if (collection.Elements[i] is not ExpressionElementSyntax element
                || !TryReadString(element.Expression, out string item))
            {
                values = [];
                return false;
            }

            parsed[i] = item;
        }

        values = parsed;
        return true;
    }

    public static bool TryReadCamera(ExpressionSyntax expression, out CameraSettings camera, out string typeName)
    {
        camera = new CameraSettings();
        typeName = WorldFileLayout.DefaultCameraTypeName;

        InitializerExpressionSyntax? initializer;
        if (expression is ObjectCreationExpressionSyntax creation)
        {
            typeName = creation.Type.ToString();
            initializer = creation.Initializer;
        }
        else if (expression is ImplicitObjectCreationExpressionSyntax implicitCreation)
        {
            initializer = implicitCreation.Initializer;
        }
        else
        {
            return false;
        }

        if (initializer is null)
        {
            return true;
        }

        foreach (ExpressionSyntax entry in initializer.Expressions)
        {
            if (entry is not AssignmentExpressionSyntax assignment
                || assignment.Left is not IdentifierNameSyntax name)
            {
                return false;
            }

            switch (name.Identifier.Text)
            {
                case "Position":
                    if (!TryReadVector(assignment.Right, out Vector3Data position))
                    {
                        return false;
                    }

                    camera.Position = position;
                    break;
                case "Target":
                    if (!TryReadVector(assignment.Right, out Vector3Data target))
                    {
                        return false;
                    }

                    camera.Target = target;
                    break;
                case "FovDegrees":
                    if (!TryReadFloat(assignment.Right, out float fov))
                    {
                        return false;
                    }

                    camera.FovDegrees = fov;
                    break;
            }
        }

        return true;
    }

    public static bool TryReadLightKind(ExpressionSyntax expression, out SceneLightKind kind)
    {
        kind = default;
        if (expression is not MemberAccessExpressionSyntax member)
        {
            return false;
        }

        return Enum.TryParse(member.Name.Identifier.Text, ignoreCase: false, out kind)
               && Enum.IsDefined(kind);
    }

    public static bool TryReadShadowType(ExpressionSyntax expression, out LightShadowType type)
    {
        type = default;
        if (expression is not MemberAccessExpressionSyntax member)
        {
            return false;
        }

        return Enum.TryParse(member.Name.Identifier.Text, ignoreCase: false, out type)
               && Enum.IsDefined(type);
    }

    public static bool TryReadLights(ExpressionSyntax expression, out List<SceneLight> lights, out string typeName, out string kindEnumName)
    {
        lights = [];
        typeName = WorldFileLayout.DefaultLightTypeName;
        kindEnumName = WorldFileLayout.DefaultLightKindEnumName;
        if (expression is not CollectionExpressionSyntax collection)
        {
            return false;
        }

        for (int i = 0; i < collection.Elements.Count; i++)
        {
            if (collection.Elements[i] is not ExpressionElementSyntax element
                || !TryReadLight(element.Expression, out SceneLight light, out string parsedType, out string parsedKind))
            {
                lights = [];
                return false;
            }

            typeName = parsedType;
            kindEnumName = parsedKind;
            lights.Add(light);
        }

        return true;
    }

    public static bool TryReadLight(ExpressionSyntax expression, out SceneLight light, out string typeName, out string kindEnumName)
    {
        light = new SceneLight();
        typeName = WorldFileLayout.DefaultLightTypeName;
        kindEnumName = WorldFileLayout.DefaultLightKindEnumName;

        InitializerExpressionSyntax? initializer;
        if (expression is ObjectCreationExpressionSyntax creation)
        {
            typeName = creation.Type.ToString();
            initializer = creation.Initializer;
        }
        else if (expression is ImplicitObjectCreationExpressionSyntax implicitCreation)
        {
            initializer = implicitCreation.Initializer;
        }
        else
        {
            return false;
        }

        if (initializer is null)
        {
            return false;
        }

        bool hasId = false;
        foreach (ExpressionSyntax entry in initializer.Expressions)
        {
            if (entry is not AssignmentExpressionSyntax assignment
                || assignment.Left is not IdentifierNameSyntax name)
            {
                return false;
            }

            switch (name.Identifier.Text)
            {
                case "Id":
                    if (!TryReadString(assignment.Right, out string id))
                    {
                        return false;
                    }

                    light.Id = id;
                    hasId = true;
                    break;
                case "Kind":
                    if (assignment.Right is MemberAccessExpressionSyntax member)
                    {
                        kindEnumName = member.Expression.ToString();
                    }

                    if (!TryReadLightKind(assignment.Right, out SceneLightKind kind))
                    {
                        return false;
                    }

                    light.Kind = kind;
                    break;
                case "Enabled":
                    if (!TryReadBool(assignment.Right, out bool enabled))
                    {
                        return false;
                    }

                    light.Enabled = enabled;
                    break;
                case "Color":
                    if (!TryReadVector(assignment.Right, out Vector3Data color))
                    {
                        return false;
                    }

                    light.Color = color;
                    break;
                case "Intensity":
                    if (!TryReadFloat(assignment.Right, out float intensity))
                    {
                        return false;
                    }

                    light.Intensity = intensity;
                    break;
                case "Direction":
                    if (!TryReadVector(assignment.Right, out Vector3Data direction))
                    {
                        return false;
                    }

                    light.Direction = direction;
                    break;
                case "Position":
                    if (!TryReadVector(assignment.Right, out Vector3Data position))
                    {
                        return false;
                    }

                    light.Position = position;
                    break;
                case "Range":
                    if (!TryReadFloat(assignment.Right, out float range))
                    {
                        return false;
                    }

                    light.Range = range;
                    break;
                case "InnerConeDegrees":
                    if (!TryReadFloat(assignment.Right, out float inner))
                    {
                        return false;
                    }

                    light.InnerConeDegrees = inner;
                    break;
                case "OuterConeDegrees":
                    if (!TryReadFloat(assignment.Right, out float outer))
                    {
                        return false;
                    }

                    light.OuterConeDegrees = outer;
                    break;
                default:
                    break;
            }
        }

        return hasId;
    }

    public static bool TryReadMaps(ExpressionSyntax expression, out List<EffectMapBinding> maps, out string typeName)
    {
        maps = [];
        typeName = WorldFileLayout.DefaultEffectMapTypeName;
        if (expression is not CollectionExpressionSyntax collection)
        {
            return false;
        }

        for (int i = 0; i < collection.Elements.Count; i++)
        {
            if (collection.Elements[i] is not ExpressionElementSyntax element
                || !TryReadMap(element.Expression, out EffectMapBinding map, out string parsedType))
            {
                maps = [];
                return false;
            }

            typeName = parsedType;
            maps.Add(map);
        }

        return true;
    }

    public static bool TryReadMap(ExpressionSyntax expression, out EffectMapBinding map, out string typeName)
    {
        map = new EffectMapBinding();
        typeName = WorldFileLayout.DefaultEffectMapTypeName;
        if (expression is not ObjectCreationExpressionSyntax creation || creation.Initializer is null)
        {
            return false;
        }

        typeName = creation.Type.ToString();
        foreach (ExpressionSyntax entry in creation.Initializer.Expressions)
        {
            if (entry is not AssignmentExpressionSyntax assignment
                || assignment.Left is not IdentifierNameSyntax name)
            {
                return false;
            }

            if (name.Identifier.Text == "Parameter")
            {
                if (!TryReadString(assignment.Right, out string parameter))
                {
                    return false;
                }

                map.Parameter = parameter;
            }
            else if (name.Identifier.Text == "Asset")
            {
                if (!TryReadString(assignment.Right, out string asset))
                {
                    return false;
                }

                map.Asset = asset;
            }
        }

        return map.Parameter.Length > 0;
    }

    public static ExpressionSyntax LightsExpression(
        string lightTypeName,
        string lightKindEnumName,
        string vectorTypeName,
        IReadOnlyList<SceneLight> lights)
    {
        string inner = string.Join(
            ", ",
            lights.Select(light => LightExpression(lightTypeName, lightKindEnumName, vectorTypeName, light).ToFullString()));
        return SyntaxFactory.ParseExpression($"[{inner}]");
    }

    public static ExpressionSyntax LightExpression(
        string lightTypeName,
        string lightKindEnumName,
        string vectorTypeName,
        SceneLight light)
    {
        List<string> parts =
        [
            $"Id = {StringExpression(light.Id).ToFullString()}",
            $"Kind = {lightKindEnumName}.{light.Kind}"
        ];
        if (!light.Enabled)
        {
            parts.Add("Enabled = false");
        }

        if (!IsWhite(light.Color))
        {
            parts.Add($"Color = {VectorExpression(vectorTypeName, light.Color).ToFullString()}");
        }

        if (MathF.Abs(light.Intensity - 1f) > 1e-5f)
        {
            parts.Add($"Intensity = {FormatFloat(light.Intensity)}");
        }

        if (light.Kind != SceneLightKind.Point && !IsDown(light.Direction))
        {
            parts.Add($"Direction = {VectorExpression(vectorTypeName, light.Direction).ToFullString()}");
        }

        if (light.Kind != SceneLightKind.Directional && !IsZeroVector(light.Position))
        {
            parts.Add($"Position = {VectorExpression(vectorTypeName, light.Position).ToFullString()}");
        }

        if (light.Kind != SceneLightKind.Directional && MathF.Abs(light.Range - 10f) > 1e-5f)
        {
            parts.Add($"Range = {FormatFloat(light.Range)}");
        }

        if (light.Kind == SceneLightKind.Spot)
        {
            if (MathF.Abs(light.InnerConeDegrees - 20f) > 1e-5f)
            {
                parts.Add($"InnerConeDegrees = {FormatFloat(light.InnerConeDegrees)}");
            }

            if (MathF.Abs(light.OuterConeDegrees - 30f) > 1e-5f)
            {
                parts.Add($"OuterConeDegrees = {FormatFloat(light.OuterConeDegrees)}");
            }
        }

        return SyntaxFactory.ParseExpression($"new {lightTypeName} {{ {string.Join(", ", parts)} }}");
    }

    public static ExpressionSyntax MapsExpression(string mapTypeName, IReadOnlyList<EffectMapBinding> maps)
    {
        string inner = string.Join(
            ", ",
            maps.Select(map =>
                $"new {mapTypeName} {{ Parameter = {StringExpression(map.Parameter).ToFullString()}, Asset = {StringExpression(map.Asset).ToFullString()} }}"));
        return SyntaxFactory.ParseExpression($"[{inner}]");
    }

    public static bool TryReadParams(ExpressionSyntax expression, out List<EffectParamBinding> parameters, out string typeName)
    {
        parameters = [];
        typeName = WorldFileLayout.DefaultEffectParamTypeName;
        if (expression is not CollectionExpressionSyntax collection)
        {
            return false;
        }

        for (int i = 0; i < collection.Elements.Count; i++)
        {
            if (collection.Elements[i] is not ExpressionElementSyntax element
                || !TryReadParam(element.Expression, out EffectParamBinding parameter, out string parsedType))
            {
                parameters = [];
                return false;
            }

            typeName = parsedType;
            parameters.Add(parameter);
        }

        return true;
    }

    public static bool TryReadParam(ExpressionSyntax expression, out EffectParamBinding parameter, out string typeName)
    {
        parameter = new EffectParamBinding();
        typeName = WorldFileLayout.DefaultEffectParamTypeName;
        if (expression is not ObjectCreationExpressionSyntax creation || creation.Initializer is null)
        {
            return false;
        }

        typeName = creation.Type.ToString();
        foreach (ExpressionSyntax entry in creation.Initializer.Expressions)
        {
            if (entry is not AssignmentExpressionSyntax assignment
                || assignment.Left is not IdentifierNameSyntax name)
            {
                return false;
            }

            if (name.Identifier.Text == "Name")
            {
                if (!TryReadString(assignment.Right, out string paramName))
                {
                    return false;
                }

                parameter.Name = paramName;
            }
            else if (name.Identifier.Text == "Value")
            {
                if (!TryReadFloatArray(assignment.Right, out float[] values))
                {
                    return false;
                }

                parameter.Value = values;
            }
        }

        return parameter.Name.Length > 0;
    }

    public static bool TryReadFloatArray(ExpressionSyntax expression, out float[] values)
    {
        values = [];
        if (expression is not CollectionExpressionSyntax collection)
        {
            return false;
        }

        List<float> list = [];
        for (int i = 0; i < collection.Elements.Count; i++)
        {
            if (collection.Elements[i] is not ExpressionElementSyntax element
                || !TryReadFloat(element.Expression, out float value))
            {
                return false;
            }

            list.Add(value);
        }

        values = [.. list];
        return true;
    }

    public static ExpressionSyntax ParamsExpression(string paramTypeName, IReadOnlyList<EffectParamBinding> parameters)
    {
        string inner = string.Join(
            ", ",
            parameters.Select(parameter =>
                $"new {paramTypeName} {{ Name = {StringExpression(parameter.Name).ToFullString()}, Value = [{string.Join(", ", parameter.Value.Select(FormatFloat))}] }}"));
        return SyntaxFactory.ParseExpression($"[{inner}]");
    }

    private static bool IsWhite(Vector3Data color) =>
        MathF.Abs(color.X - 1f) <= 1e-5f && MathF.Abs(color.Y - 1f) <= 1e-5f && MathF.Abs(color.Z - 1f) <= 1e-5f;

    private static bool IsDown(Vector3Data direction) =>
        MathF.Abs(direction.X) <= 1e-5f && MathF.Abs(direction.Y + 1f) <= 1e-5f && MathF.Abs(direction.Z) <= 1e-5f;

    private static bool IsZeroVector(Vector3Data vector) =>
        MathF.Abs(vector.X) <= 1e-5f && MathF.Abs(vector.Y) <= 1e-5f && MathF.Abs(vector.Z) <= 1e-5f;

    public static ExpressionSyntax CameraExpression(string cameraTypeName, string vectorTypeName, CameraSettings camera)
    {
        return SyntaxFactory.ParseExpression(
            $"new {cameraTypeName} {{ Position = {VectorExpression(vectorTypeName, camera.Position).ToFullString()}, Target = {VectorExpression(vectorTypeName, camera.Target).ToFullString()}, FovDegrees = {FormatFloat(camera.FovDegrees)} }}");
    }

    public static string FormatFloat(float value)
    {
        if (value == 0f)
        {
            return "0f";
        }

        if (value == 1f)
        {
            return "1f";
        }

        if (value == -1f)
        {
            return "-1f";
        }

        string formatted = value.ToString("0.########", CultureInfo.InvariantCulture);
        return formatted + "f";
    }

    public static ExpressionSyntax VectorExpression(string vectorTypeName, Vector3Data vector) =>
        SyntaxFactory.ParseExpression(
            $"new {vectorTypeName}({FormatFloat(vector.X)}, {FormatFloat(vector.Y)}, {FormatFloat(vector.Z)})");

    public static ExpressionSyntax StringExpression(string value) =>
        SyntaxFactory.LiteralExpression(SyntaxKind.StringLiteralExpression, SyntaxFactory.Literal(value));

    public static ExpressionSyntax IntExpression(int value) =>
        SyntaxFactory.LiteralExpression(
            SyntaxKind.NumericLiteralExpression,
            SyntaxFactory.Literal(value));

    public static ExpressionSyntax BoolExpression(bool value) =>
        SyntaxFactory.LiteralExpression(
            value ? SyntaxKind.TrueLiteralExpression : SyntaxKind.FalseLiteralExpression);

    public static ExpressionSyntax LightKindExpression(string lightKindEnumName, SceneLightKind kind) =>
        SyntaxFactory.ParseExpression($"{lightKindEnumName}.{kind}");

    public static ExpressionSyntax ShadowTypeExpression(string shadowTypeEnumName, LightShadowType type) =>
        SyntaxFactory.ParseExpression($"{shadowTypeEnumName}.{type}");

    public static ExpressionSyntax KindExpression(string kindEnumName, SceneObjectKind kind) =>
        SyntaxFactory.ParseExpression($"{kindEnumName}.{kind}");

    public static ExpressionSyntax MeshShapeExpression(string shapeEnumName, MeshShape shape) =>
        SyntaxFactory.ParseExpression($"{shapeEnumName}.{shape}");

    public static ExpressionSyntax TextureFilterExpression(string filterEnumName, SpriteFilter filter) =>
        SyntaxFactory.ParseExpression($"{filterEnumName}.{filter}");

    public static ExpressionSyntax ColliderKindExpression(string enumName, SceneColliderKind kind) =>
        SyntaxFactory.ParseExpression($"{enumName}.{kind}");

    public static ExpressionSyntax Collider2DKindExpression(string enumName, SceneCollider2DKind kind) =>
        SyntaxFactory.ParseExpression($"{enumName}.{kind}");

    public static bool TryReadColliderKind(ExpressionSyntax expression, out SceneColliderKind kind)
    {
        kind = default;
        if (expression is not MemberAccessExpressionSyntax member)
        {
            return false;
        }

        return Enum.TryParse(member.Name.Identifier.Text, ignoreCase: false, out kind)
               && Enum.IsDefined(kind);
    }

    public static bool TryReadCollider2DKind(ExpressionSyntax expression, out SceneCollider2DKind kind)
    {
        kind = default;
        if (expression is not MemberAccessExpressionSyntax member)
        {
            return false;
        }

        return Enum.TryParse(member.Name.Identifier.Text, ignoreCase: false, out kind)
               && Enum.IsDefined(kind);
    }

    public static ExpressionSyntax TagsExpression(IReadOnlyList<string> tags)
    {
        string inner = string.Join(", ", tags.Select(tag => SymbolDisplay.FormatLiteral(tag, quote: true)));
        return SyntaxFactory.ParseExpression($"[{inner}]");
    }

    private static bool TryReadSignedNumber(ExpressionSyntax expression, out float value)
    {
        float sign = 1f;
        if (expression is PrefixUnaryExpressionSyntax unary)
        {
            if (unary.IsKind(SyntaxKind.UnaryMinusExpression))
            {
                sign = -1f;
                expression = unary.Operand;
            }
            else if (unary.IsKind(SyntaxKind.UnaryPlusExpression))
            {
                expression = unary.Operand;
            }
            else
            {
                value = 0f;
                return false;
            }
        }

        if (expression is not LiteralExpressionSyntax literal
            || !literal.IsKind(SyntaxKind.NumericLiteralExpression)
            || literal.Token.Value is null)
        {
            value = 0f;
            return false;
        }

        try
        {
            value = sign * Convert.ToSingle(literal.Token.Value, CultureInfo.InvariantCulture);
            return true;
        }
        catch (Exception)
        {
            value = 0f;
            return false;
        }
    }
}
