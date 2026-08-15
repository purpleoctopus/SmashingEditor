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

    public static ExpressionSyntax KindExpression(string kindEnumName, SceneObjectKind kind) =>
        SyntaxFactory.ParseExpression($"{kindEnumName}.{kind}");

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
