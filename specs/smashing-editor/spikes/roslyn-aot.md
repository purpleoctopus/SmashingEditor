# Spike — Roslyn under Native AOT

**Question:** could an AOT-published SmashingEditor read a C# "world" file, render it, and write edits back without damaging code a developer wrote by hand?

**Answer:** yes, technically. The blockers are product decisions, not platform limits.

**Harness:** `SmashingEditor/spikes/RoslynAot/` — deliberately outside `SmashingEditor.sln`, inheriting the same `Directory.Build.props` baseline (`net10.0`, `IsAotCompatible`, `TreatWarningsAsErrors`, `InvariantGlobalization`) so results transfer directly to the editor.

## Results (linux-x64, .NET 10.0.110, `Microsoft.CodeAnalysis.CSharp` 4.14.0)

| Measure | Result |
|---------|--------|
| AOT publish | Succeeds; **zero** `IL2xxx`/`IL3xxx` warnings, with warnings-as-errors in force |
| Published size | **11.5 MB** (the editor is 4.6 MB today) |
| Parse a small world file | ~0.9 ms native (~60 ms first call under JIT, all warm-up) |
| Rewrite and emit | ~0.4 ms native |
| Total process runtime | ~4 ms |

Only the **syntax** APIs were exercised: `CSharpSyntaxTree.ParseText`, syntax walking, `SyntaxFactory`, `ReplaceNode`, `ToFullString`. Compilation, semantic models, MSBuild workspaces, and analyzers were not tested and are far more reflection-dependent — do not assume they behave the same.

## What works

- **Editing a value in place is lossless.** Rewriting one position changed exactly one line; file-level comments, inline comments, blank lines, and formatting elsewhere survived byte-for-byte.
- **Insertion produces valid C#**, verified by re-parsing the output.
- **The editor can detect files it must refuse.** A world built with a `for` loop parses fine, but its positions are computed expressions rather than literals, so the harness correctly reports them as not editable instead of silently corrupting them.

## What costs work

- **Synthesized nodes carry no whitespace**, so an inserted object lands at column 0. Fix is to copy a sibling's leading trivia (about three lines per construct). The alternative, whole-file `NormalizeWhitespace()`, reformats code the editor does not own and is therefore unacceptable.
- **Negative numbers are not literals.** `-3f` is unary minus applied to `3f`, so naive literal reading misses every negative coordinate — the spike hit this immediately. Number handling needs deliberate care (signs, exponent form, `f`/`d` suffixes, `const` references).
- **Only a declarative subset is editable.** Literal object initializers work; loops, constants, computed values, and helper methods do not. The editor would have to define that subset, enforce it, and refuse anything outside it with a clear message.

## Implications for the design

The strongest argument for source-of-truth-in-C# survives the spike: a game would reference **nothing at all** — no `SmashingEditor.Core`, no JSON parsing, no runtime file IO — because its world is plain compiled C# inside its own project, checked by the compiler.

The strongest argument against also survives: a file the editor can read and write is by definition a data file that happens to use C# syntax. Allowing real code in it either breaks the editor or forces the editor to preserve constructs it cannot understand.

The measurable costs are the 11.5 MB size increase and the loss of editor genericity, since the editor must then hold opinions about the world file's types and shape.

## Status

Spike complete; the harness is kept until the direction is chosen, then deleted.
