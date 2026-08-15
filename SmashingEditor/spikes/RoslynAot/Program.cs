using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

// Spike: can an AOT-published editor read and rewrite a C# world file without losing anything a
// developer wrote by hand? Round-trip fidelity is the decisive question, not whether parsing works.

const string DeclarativeWorld = """
    // Hand-written note that must survive an editor rewrite.
    namespace SuperSmasher.World;

    public static class DemoWorld
    {
        public static readonly WorldObject[] Objects =
        [
            // The crate the player spawns behind.
            new WorldObject("crate_01", new Vector3(2f, 0f, -3f)),
            new WorldObject("barrel_01", new Vector3(-1.5f, 0f, 4.25f)),
        ];
    }
    """;

// The same world expressed the way a developer naturally would once code is allowed.
const string ProceduralWorld = """
    namespace SuperSmasher.World;

    public static class RingWorld
    {
        private const float Radius = 6f;

        public static List<WorldObject> Build()
        {
            List<WorldObject> objects = [];

            for (int i = 0; i < 8; i++)
            {
                float angle = MathF.Tau * i / 8f;
                objects.Add(new WorldObject($"crate_{i:00}", new Vector3(MathF.Cos(angle) * Radius, 0f, MathF.Sin(angle) * Radius)));
            }

            return objects;
        }
    }
    """;

int failures = 0;

void Check(bool passed, string label)
{
    Console.WriteLine($"  {(passed ? "ok  " : "FAIL")}  {label}");

    if (!passed)
    {
        failures++;
    }
}

static IReadOnlyList<ObjectCreationExpressionSyntax> FindVectors(SyntaxNode root) =>
    [.. root.DescendantNodes()
        .OfType<ObjectCreationExpressionSyntax>()
        .Where(creation => creation.Type.ToString() == "Vector3")];

static bool TryReadLiteralVector(ObjectCreationExpressionSyntax creation, out float[] values)
{
    values = [];

    if (creation.ArgumentList is null || creation.ArgumentList.Arguments.Count != 3)
    {
        return false;
    }

    float[] parsed = new float[3];

    for (int i = 0; i < 3; i++)
    {
        ExpressionSyntax expression = creation.ArgumentList.Arguments[i].Expression;
        float sign = 1f;

        // A negative number is not a literal in C# syntax; it is unary minus applied to one.
        if (expression is PrefixUnaryExpressionSyntax unary && unary.IsKind(SyntaxKind.UnaryMinusExpression))
        {
            sign = -1f;
            expression = unary.Operand;
        }

        // Anything that is not a plain number — a constant, an expression, a method call — cannot be
        // represented as an editable position, which is the whole constraint of this approach.
        if (expression is not LiteralExpressionSyntax literal || !literal.IsKind(SyntaxKind.NumericLiteralExpression))
        {
            return false;
        }

        parsed[i] = sign * Convert.ToSingle(literal.Token.Value, CultureInfo.InvariantCulture);
    }

    values = parsed;
    return true;
}

// Not a runtime probe: PublishAot flips this switch in the JIT build's runtimeconfig too.
Console.WriteLine($"IsDynamicCodeCompiled={RuntimeFeature.IsDynamicCodeCompiled}");
Console.WriteLine();

Stopwatch stopwatch = Stopwatch.StartNew();
SyntaxTree tree = CSharpSyntaxTree.ParseText(DeclarativeWorld);
SyntaxNode root = tree.GetRoot();
long parseMicroseconds = stopwatch.ElapsedTicks * 1_000_000 / Stopwatch.Frequency;

Console.WriteLine("reading a declarative world file");
Check(tree.GetDiagnostics().All(d => d.Severity != DiagnosticSeverity.Error), "parses without errors");

IReadOnlyList<ObjectCreationExpressionSyntax> vectors = FindVectors(root);
Check(vectors.Count == 2, $"found {vectors.Count} positions (expected 2)");

Check(TryReadLiteralVector(vectors[0], out float[] first) && first is [2f, 0f, -3f], "first position reads as (2, 0, -3)");
Check(TryReadLiteralVector(vectors[1], out float[] second) && second is [-1.5f, 0f, 4.25f], "second position reads as (-1.5, 0, 4.25)");

Console.WriteLine();
Console.WriteLine("rewriting one position");

stopwatch.Restart();
SyntaxNode rewritten = root.ReplaceNode(
    vectors[0],
    SyntaxFactory.ParseExpression("new Vector3(10f, 0f, 10f)").WithTriviaFrom(vectors[0]));
string output = rewritten.ToFullString();
long rewriteMicroseconds = stopwatch.ElapsedTicks * 1_000_000 / Stopwatch.Frequency;

Check(output.Contains("new Vector3(10f, 0f, 10f)", StringComparison.Ordinal), "new value written");
Check(output.Contains("new Vector3(-1.5f, 0f, 4.25f)", StringComparison.Ordinal), "untouched object preserved verbatim");
Check(output.Contains("// Hand-written note that must survive an editor rewrite.", StringComparison.Ordinal), "file-level comment preserved");
Check(output.Contains("// The crate the player spawns behind.", StringComparison.Ordinal), "inline comment preserved");

string[] before = DeclarativeWorld.ReplaceLineEndings("\n").Split('\n');
string[] after = output.ReplaceLineEndings("\n").Split('\n');
int changedLines = before.Length == after.Length
    ? before.Where((line, i) => line != after[i]).Count()
    : -1;

Check(changedLines == 1, $"exactly one line differs (changed: {changedLines})");

Console.WriteLine();
Console.WriteLine("inserting a new object, as 'place mesh' would");

CollectionExpressionSyntax list = root.DescendantNodes().OfType<CollectionExpressionSyntax>().First();

// A synthesized node carries no whitespace, so it lands at column 0. Copying the last sibling's
// leading trivia is what puts it on its own line at the right indent. Whole-file
// NormalizeWhitespace() would also fix it, at the cost of reformatting code we do not own.
SyntaxTriviaList siblingLayout = list.Elements[^1].GetLeadingTrivia();

ExpressionElementSyntax added = SyntaxFactory
    .ExpressionElement(SyntaxFactory.ParseExpression("""new WorldObject("crate_02", new Vector3(4f, 0f, 4f))"""))
    .WithLeadingTrivia(siblingLayout);

string inserted = root
    .ReplaceNode(list, list.WithElements(list.Elements.Add(added)))
    .ToFullString();

Check(
    CSharpSyntaxTree.ParseText(inserted).GetDiagnostics().All(d => d.Severity != DiagnosticSeverity.Error),
    "result is still valid C#");
Check(inserted.Contains("crate_02", StringComparison.Ordinal), "new object present");
Check(
    inserted.Contains("new WorldObject(\"barrel_01\", new Vector3(-1.5f, 0f, 4.25f)),", StringComparison.Ordinal),
    "existing entries untouched");

string[] insertedLines = inserted.ReplaceLineEndings("\n").Split('\n');
string newLine = insertedLines.First(line => line.Contains("crate_02", StringComparison.Ordinal));
string neighbourLine = insertedLines.First(line => line.Contains("barrel_01", StringComparison.Ordinal));

string Indent(string line) => line[..(line.Length - line.TrimStart().Length)];

bool indentMatches = Indent(newLine) == Indent(neighbourLine);
bool onOwnLine = newLine.Trim().StartsWith("new WorldObject", StringComparison.Ordinal);

Check(onOwnLine, "new entry lands on its own line");
Check(indentMatches, $"new entry is indented like its neighbours (indent: {Indent(newLine).Length} vs {Indent(neighbourLine).Length} spaces)");

Console.WriteLine();
Console.WriteLine("reading a world file that contains real code");

SyntaxNode proceduralRoot = CSharpSyntaxTree.ParseText(ProceduralWorld).GetRoot();
IReadOnlyList<ObjectCreationExpressionSyntax> proceduralVectors = FindVectors(proceduralRoot);

Check(proceduralVectors.Count == 1, "finds the one Vector3 construction");
Check(!TryReadLiteralVector(proceduralVectors[0], out _), "positions are computed, so they are not editable");
Console.WriteLine("        (an editor could not render or rewrite this file; it would have to refuse it)");

Console.WriteLine();
Console.WriteLine($"parse:   {parseMicroseconds} us");
Console.WriteLine($"rewrite: {rewriteMicroseconds} us");
Console.WriteLine();

if (failures == 0)
{
    Console.WriteLine("PASS: Roslyn parsed and rewrote C# losslessly in this runtime.");
    return 0;
}

Console.WriteLine($"FAIL: {failures} check(s) failed.");
return 1;
