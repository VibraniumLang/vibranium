using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace Vibranium.Tests;

// The ordinary large programs behind the table of supported sizes: the background program and rows 1-13, one source per
// variant. Each variant checks the counts it advertises on its own syntax tree before any compiler sees it. A row is a
// minimum for ordinary code of that shape, not a cap. Do not shrink or reshape a variant to make a compiler pass.
//
// Counting: a statement is every non-block statement except a local function declaration; a local is every declared
// variable or pattern variable (not a parameter); a branch point is every if, loop, conditional operator, && or ||,
// case or default label, switch-expression arm and when guard.
internal static class Round12LimitProfiles
{
    internal sealed record Profile(Func<string> Generate, Func<CompilationUnitSyntax, string> Census, string Expected);

    private static readonly Dictionary<string, Profile> All = new(StringComparer.Ordinal)
    {
        ["background"] = new(Background, BackgroundCensus, "701\n"),
        ["row1-blocks-64"] = new(Blocks, BlocksCensus, "2\n"),
        ["row1-calls-64"] = new(Calls, CallsCensus, "1\n"),
        ["row1-guarded-switches-64"] = new(GuardedSwitches, GuardedSwitchesCensus, "True\n"),
        ["row1-ifs-64"] = new(Ifs, IfsCensus, "65\n"),
        ["row2-else-if-100"] = new(ElseIf, ElseIfCensus, "100\n"),
        ["row3-sum-500"] = new(Sum, root => FlatCensus(root, SyntaxKind.AddExpression), "500\n"),
        ["row3-and-500"] = new(Conjunction, ConjunctionCensus, "1\n"),
        ["row4-switch-statement-1000"] = new(SwitchStatement, SwitchStatementCensus, "1\n"),
        ["row4-switch-expression-1000"] = new(SwitchExpression, SwitchExpressionCensus, "1\n"),
        ["row5-statements-10000"] = new(() => Statements("x += 1;"), root => StatementsCensus(root, operators: false), "10000\n"),
        ["row5-operator-statements-10000"] = new(() => Statements("x += (x ^ 5) * 4 + 1;"), root => StatementsCensus(root, operators: true), OperatorStatementsOutput()),
        ["row6-locals-10000"] = new(Locals, LocalsCensus, "1\n"),
        ["row7-repoints-2-owners"] = new(TwoOwnerRepoints, root => RepointCensus(root, statements: 2004, locals: 3, owners: 2), "1000\n"),
        ["row7-repoints-90-owners"] = new(ManyOwnerRepoints, root => RepointCensus(root, statements: 2092, locals: 91, owners: 90), "1000\n"),
        ["row8-ref-locals-100"] = new(RefLocals, root => BorrowCensus(root, refs: 100, views: 0), "100\n"),
        ["row8-view-locals-100"] = new(ViewLocals, root => BorrowCensus(root, refs: 0, views: 100), "300\n"),
        ["row9-parameters-255-positional"] = new(() => Parameters(named: false), root => ParametersCensus(root, named: false), WeightedSumOutput()),
        ["row9-parameters-255-named"] = new(() => Parameters(named: true), root => ParametersCensus(root, named: true), WeightedSumOutput()),
        ["row10-consts-10000"] = new(() => Members(methods: false), root => MembersCensus(root, methods: false), "9999\n"),
        ["row10-methods-10000"] = new(() => Members(methods: true), root => MembersCensus(root, methods: true), "9999\n"),
        ["row11-generic-16"] = new(() => TaggedGeneric(16), root => GenericCensus(root, 16), Lines(100, Enumerable.Range(1, 16))),
        // One level past row 11: every compiler must reject it, so it has no expected output.
        ["row11-generic-17"] = new(() => Generic(17), root => GenericCensus(root, 17), ""),
        ["row12-struct-depth-64"] = new(DeepStruct, root => StructCensus(root, "S63", depth: 64, leaves: 64), Lines(100, Enumerable.Range(1, 63).Reverse())),
        ["row12-leaf-fields-1000-flat"] = new(WideStruct, root => StructCensus(root, "Wide", depth: 1, leaves: 1000), "500500\n"),
        ["row12-leaf-fields-10x100"] = new(TenByHundred, root => StructCensus(root, "Outer", depth: 2, leaves: 1000), "500500\n"),
        ["row13-local-functions-100"] = new(LocalFunctions, LocalFunctionsCensus, "101\n"),
    };

    // Generates the variant and checks its advertised counts; `Counts` is what the syntax walk actually found.
    internal static (string Source, string Counts, string Expected) Create(string name)
    {
        var profile = All[name];
        string source = profile.Generate();
        var tree = CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp15));
        Assert.DoesNotContain(tree.GetDiagnostics(), d => d.Severity == DiagnosticSeverity.Error);
        string counts = profile.Census((CompilationUnitSyntax)tree.GetRoot());
        return (source, counts, profile.Expected);
    }

    // ---- background: at most 1,000 statements, 100 locals (10 ref), 100 branch points, nesting 10 -----------------

    private static string Background()
    {
        var sb = new StringBuilder("WriteLine(F(1));\nstatic int F(int seed)\n{\n");
        sb.AppendLine("int a0 = seed;");
        for (int i = 1; i < 90; i++) sb.AppendLine($"int a{i} = a{i - 1};");
        for (int i = 0; i < 10; i++) sb.AppendLine($"ref readonly int r{i} = ref a{i};");
        for (int i = 0; i < 100; i++) sb.AppendLine($"if (seed == {i}) a89 += 1;");
        for (int i = 0; i < 698; i++) sb.AppendLine($"a89 += r{i % 10};");
        sb.Append('{', 10).Append($" a89 += r{698 % 10}; ").Append('}', 10).AppendLine();
        sb.AppendLine("return a89;\n}");
        return sb.ToString();
    }

    private static string BackgroundCensus(CompilationUnitSyntax root)
    {
        var body = Function(root, "F");
        var actual = (Statements: CountStatements(body), Locals: CountLocals(body), Refs: CountRefLocals(body),
            Branches: CountBranches(body), Blocks: Depth(body, n => n is BlockSyntax));
        Assert.Equal((1000, 100, 10, 100, 10), actual);
        return actual.ToString();
    }

    // ---- row 1: nesting 64 -----------------------------------------------------------------------------------------

    private static string Blocks()
    {
        var sb = new StringBuilder("int x = 1;\n");
        for (int i = 0; i < 64; i++) sb.AppendLine("{");
        sb.AppendLine("x += 1;");
        for (int i = 0; i < 64; i++) sb.AppendLine("}");
        sb.AppendLine("WriteLine(x);");
        return sb.ToString();
    }

    private static string BlocksCensus(CompilationUnitSyntax root)
    {
        int depth = Depth(root, n => n is BlockSyntax);
        Assert.Equal((64, 64), (depth, Count<BlockSyntax>(root)));
        return $"nested blocks = {depth}";
    }

    private static string Calls()
    {
        var sb = new StringBuilder("WriteLine(F(1));\nstatic int F(int x) => ");
        for (int i = 0; i < 64; i++) sb.Append("Id(");
        sb.Append('x').Append(')', 64).AppendLine(";");
        sb.AppendLine("static int Id(int x) => x;");
        return sb.ToString();
    }

    private static string CallsCensus(CompilationUnitSyntax root)
    {
        static bool IsId(SyntaxNode n) => n is InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "Id" } };
        int depth = Depth(root, IsId);
        Assert.Equal((64, 64), (depth, root.DescendantNodes().Count(IsId)));
        return $"nested calls = {depth}";
    }

    // The `option-bare` shape of Round12SelfNaturalBranchTypeTests: each switch is the guard of the one around it.
    private static string GuardedSwitches()
    {
        var sb = new StringBuilder("Option<int> o = Some(1);\nint k = 1;\nbool r = ");
        for (int i = 63; i >= 0; i--) sb.Append($"o switch {{ Some<int>(var x{i}) when ");
        sb.Append("k > 0");
        for (int i = 0; i < 64; i++) sb.Append(" => true, _ => false }");
        sb.AppendLine(";");
        sb.AppendLine("WriteLine(r);");
        return sb.ToString();
    }

    private static string GuardedSwitchesCensus(CompilationUnitSyntax root)
    {
        var actual = (Depth: Depth(root, n => n is SwitchExpressionSyntax), Switches: Count<SwitchExpressionSyntax>(root),
            Arms: Count<SwitchExpressionArmSyntax>(root), Guards: Count<WhenClauseSyntax>(root),
            Bindings: Count<SingleVariableDesignationSyntax>(root));
        Assert.Equal((64, 64, 128, 64, 64), actual);
        return actual.ToString();
    }

    // Each condition holds only if every `if` around it has run its increment.
    private static string Ifs()
    {
        var sb = new StringBuilder("WriteLine(F(1));\nstatic int F(int x)\n{\n");
        for (int i = 0; i < 64; i++) sb.AppendLine($"if (x > {i})\n{{\nx += 1;");
        for (int i = 0; i < 64; i++) sb.AppendLine("}");
        sb.AppendLine("return x;\n}");
        return sb.ToString();
    }

    private static string IfsCensus(CompilationUnitSyntax root)
    {
        var body = Function(root, "F");
        var actual = (Depth: Depth(body, n => n is IfStatementSyntax), Ifs: Count<IfStatementSyntax>(body));
        Assert.Equal((64, 64), actual);
        return actual.ToString();
    }

    // ---- row 2: 100 `else if` links --------------------------------------------------------------------------------

    private static string ElseIf()
    {
        var sb = new StringBuilder("WriteLine(F(100));\nstatic int F(int x)\n{\n");
        sb.AppendLine("if (x == 0) return 0;");
        for (int i = 1; i <= 100; i++) sb.AppendLine($"else if (x == {i}) return {i};");
        sb.AppendLine("else return -1;\n}");
        return sb.ToString();
    }

    private static string ElseIfCensus(CompilationUnitSyntax root)
    {
        var body = Function(root, "F");
        var actual = (Links: body.DescendantNodes().OfType<ElseClauseSyntax>().Count(e => e.Statement is IfStatementSyntax),
            Tests: Count<IfStatementSyntax>(body));
        Assert.Equal((100, 101), actual);
        return actual.ToString();
    }

    // ---- row 3: 500 operands in one flat expression ----------------------------------------------------------------

    private static string Sum() =>
        $"WriteLine(F(1));\nstatic int F(int x) => {string.Join(" + ", Enumerable.Repeat("x", 500))};\n";

    // F is true for none of 0..499 and true for 500, so dropping any one operand makes the count 2.
    private static string Conjunction() =>
        "int count = 0;\nfor (int i = 0; i <= 500; i++)\n{\nif (F(i)) count += 1;\n}\nWriteLine(count);\n"
        + $"static bool F(int x) => {string.Join(" && ", Enumerable.Range(0, 500).Select(i => $"x != {i}"))};\n";

    private static string ConjunctionCensus(CompilationUnitSyntax root)
    {
        string flat = FlatCensus(root, SyntaxKind.LogicalAndExpression);
        int distinct = Function(root, "F").DescendantNodes().Where(n => n.IsKind(SyntaxKind.NotEqualsExpression))
            .Select(n => n.ToString()).Distinct().Count();
        Assert.Equal(500, distinct);
        return $"{flat}, distinct comparisons = {distinct}";
    }

    private static string FlatCensus(CompilationUnitSyntax root, SyntaxKind kind)
    {
        var body = Function(root, "F");
        var actual = (Operands: body.DescendantNodes().OfType<IdentifierNameSyntax>().Count(n => n.Identifier.ValueText == "x"),
            Operators: body.DescendantNodes().Count(n => n.IsKind(kind)));
        Assert.Equal((500, 499), actual);
        return actual.ToString();
    }

    // ---- row 4: 1,000 switch labels or expression arms -------------------------------------------------------------

    private static string SwitchStatement()
    {
        var sb = new StringBuilder("WriteLine(F(1));\nstatic int F(int x)\n{\nswitch (x)\n{\n");
        for (int i = 0; i < 999; i++) sb.AppendLine($"case {i}: return {i};");
        sb.AppendLine("default: return -1;\n}\n}");
        return sb.ToString();
    }

    private static string SwitchStatementCensus(CompilationUnitSyntax root)
    {
        var body = Function(root, "F");
        var actual = (Cases: Count<CaseSwitchLabelSyntax>(body), Defaults: Count<DefaultSwitchLabelSyntax>(body),
            Statements: CountStatements(body));
        Assert.Equal((999, 1, 1001), actual);
        return actual.ToString();
    }

    private static string SwitchExpression()
    {
        var sb = new StringBuilder("WriteLine(F(1));\nstatic int F(int x) => x switch\n{\n");
        for (int i = 0; i < 999; i++) sb.AppendLine($"{i} => {i},");
        sb.AppendLine("_ => -1,\n};");
        return sb.ToString();
    }

    private static string SwitchExpressionCensus(CompilationUnitSyntax root)
    {
        int arms = Count<SwitchExpressionArmSyntax>(Function(root, "F"));
        Assert.Equal(1000, arms);
        return $"arms = {arms}";
    }

    // ---- rows 5 and 6: 10,000 statements, 10,000 locals in one function --------------------------------------------

    private static string Statements(string statement)
    {
        var sb = new StringBuilder("WriteLine(F(1));\nstatic int F(int x)\n{\n");
        for (int i = 0; i < 9999; i++) sb.AppendLine(statement);
        sb.AppendLine("return x;\n}");
        return sb.ToString();
    }

    private static string OperatorStatementsOutput()
    {
        // Every statement must change x to a new value, or a dropped one would go unnoticed.
        int x = 1;
        var seen = new HashSet<int> { x };
        for (int i = 0; i < 9999; i++)
        {
            x = unchecked(x + ((x ^ 5) * 4 + 1));
            Assert.True(seen.Add(x));
        }
        return $"{x}\n";
    }

    private static string StatementsCensus(CompilationUnitSyntax root, bool operators)
    {
        var body = Function(root, "F");
        var actual = (Statements: CountStatements(body), Locals: CountLocals(body),
            Xors: body.DescendantNodes().Count(n => n.IsKind(SyntaxKind.ExclusiveOrExpression)),
            Products: body.DescendantNodes().Count(n => n.IsKind(SyntaxKind.MultiplyExpression)));
        int each = operators ? 9999 : 0;
        Assert.Equal((10000, 0, each, each), actual);
        return actual.ToString();
    }

    private static string Locals()
    {
        var sb = new StringBuilder("WriteLine(F(1));\nstatic int F(int seed)\n{\n");
        sb.AppendLine("int x0 = seed;");
        for (int i = 1; i < 10000; i++) sb.AppendLine($"int x{i} = x{i - 1};");
        sb.AppendLine("return x9999;\n}");
        return sb.ToString();
    }

    private static string LocalsCensus(CompilationUnitSyntax root)
    {
        var body = Function(root, "F");
        var actual = (Statements: CountStatements(body), Locals: CountLocals(body));
        Assert.Equal((10001, 10000), actual);
        return actual.ToString();
    }

    // ---- row 7: 1,000 branch points with a ref re-point at each ----------------------------------------------------

    private static string TwoOwnerRepoints()
    {
        var sb = new StringBuilder("WriteLine(F(999));\nstatic int F(int seed)\n{\n");
        sb.AppendLine("int a = seed;\nint b = seed + 1;\nref readonly int r = ref a;");
        for (int i = 0; i < 1000; i++) sb.AppendLine($"if (seed == {i}) r = ref {(i % 2 == 0 ? "a" : "b")};");
        sb.AppendLine("return r;\n}");
        return sb.ToString();
    }

    private static string ManyOwnerRepoints()
    {
        var sb = new StringBuilder("WriteLine(F(995));\nstatic int F(int seed)\n{\n");
        for (int i = 0; i < 90; i++) sb.AppendLine($"int a{i} = seed + {i};");
        sb.AppendLine("ref readonly int r = ref a0;");
        for (int i = 0; i < 1000; i++) sb.AppendLine($"if (seed == {i}) r = ref a{i % 90};");
        sb.AppendLine("return r;\n}");
        return sb.ToString();
    }

    private static string RepointCensus(CompilationUnitSyntax root, int statements, int locals, int owners)
    {
        var body = Function(root, "F");
        var repoints = body.DescendantNodes().OfType<AssignmentExpressionSyntax>().Where(a => a.Right is RefExpressionSyntax).ToArray();
        var actual = (Statements: CountStatements(body), Locals: CountLocals(body), Refs: CountRefLocals(body),
            Branches: CountBranches(body), Repoints: repoints.Length,
            Owners: repoints.Select(a => ((RefExpressionSyntax)a.Right).Expression.ToString()).Distinct().Count());
        Assert.Equal((statements, locals, 1, 1000, 1000, owners), actual);
        return actual.ToString();
    }

    // ---- row 8: 100 ref or view locals -----------------------------------------------------------------------------

    private static string RefLocals()
    {
        var sb = new StringBuilder("WriteLine(F(1));\nstatic int F(int seed)\n{\nint x = seed;\nint sum = 0;\n");
        for (int i = 0; i < 100; i++) sb.AppendLine($"ref readonly int r{i} = ref x;");
        for (int i = 0; i < 100; i++) sb.AppendLine($"sum += r{i};");
        sb.AppendLine("return sum;\n}");
        return sb.ToString();
    }

    private static string ViewLocals()
    {
        var sb = new StringBuilder("WriteLine(F(1));\nstatic int F(int seed)\n{\nVec<int> v = [seed, 2, 3];\nint sum = 0;\n");
        for (int i = 0; i < 100; i++) sb.AppendLine($"ReadOnlySpan<int> s{i} = v.AsReadOnlySpan();");
        for (int i = 0; i < 100; i++) sb.AppendLine($"sum += s{i}.Length;");
        sb.AppendLine("return sum;\n}");
        return sb.ToString();
    }

    private static string BorrowCensus(CompilationUnitSyntax root, int refs, int views)
    {
        var body = Function(root, "F");
        var declarations = body.DescendantNodes().OfType<VariableDeclarationSyntax>().ToArray();
        var actual = (Locals: CountLocals(body), Refs: CountRefLocals(body),
            Views: declarations.Where(d => d.Type is GenericNameSyntax { Identifier.ValueText: "ReadOnlySpan" }).Sum(d => d.Variables.Count));
        Assert.Equal((102, refs, views), actual);
        // Every borrow is declared before the first read.
        Assert.True(declarations.Max(d => d.SpanStart) < body.DescendantNodes().OfType<AssignmentExpressionSyntax>().Min(a => a.SpanStart));
        return actual.ToString();
    }

    // ---- row 9: 255 parameters and arguments -----------------------------------------------------------------------

    private static string Parameters(bool named)
    {
        string arguments = string.Join(", ", Enumerable.Range(0, 255).Select(i => named ? $"p{i}: {i + 1}" : $"{i + 1}"));
        string parameters = string.Join(", ", Enumerable.Range(0, 255).Select(i => $"int p{i}"));
        string weighted = string.Join(" + ", Enumerable.Range(0, 255).Select(i => $"p{i} * {i + 1}"));
        return $"WriteLine(F({arguments}));\nstatic int F({parameters}) => {weighted};\n";
    }

    // Each argument i + 1 times its weight i + 1.
    private static string WeightedSumOutput() => $"{Enumerable.Range(1, 255).Sum(i => i * i)}\n";

    private static string ParametersCensus(CompilationUnitSyntax root, bool named)
    {
        var function = root.DescendantNodes().OfType<LocalFunctionStatementSyntax>().Single();
        var call = root.DescendantNodes().OfType<InvocationExpressionSyntax>()
            .Single(i => i.Expression is IdentifierNameSyntax { Identifier.ValueText: "F" });
        var arguments = call.ArgumentList.Arguments;
        var actual = (Parameters: function.ParameterList.Parameters.Count, Arguments: arguments.Count,
            Named: arguments.Count(a => a.NameColon is not null),
            Used: function.ExpressionBody!.DescendantNodes().OfType<IdentifierNameSyntax>().Select(n => n.Identifier.ValueText).Distinct().Count());
        Assert.Equal((255, 255, named ? 255 : 0, 255), actual);
        if (named)
        {
            Assert.Equal(function.ParameterList.Parameters.Select(p => p.Identifier.ValueText),
                arguments.Select(a => a.NameColon!.Name.Identifier.ValueText));
        }
        return actual.ToString();
    }

    // ---- row 10: 10,000 members on a type --------------------------------------------------------------------------

    private static string Members(bool methods)
    {
        var sb = new StringBuilder(methods ? "WriteLine(Big.M9999());\n" : "WriteLine(Big.M9999);\n");
        sb.AppendLine("static class Big\n{");
        for (int i = 0; i < 10000; i++)
        {
            sb.AppendLine(methods ? $"public static int M{i}() => {i};" : $"public const int M{i} = {i};");
        }
        sb.AppendLine("}");
        return sb.ToString();
    }

    private static string MembersCensus(CompilationUnitSyntax root, bool methods)
    {
        var type = root.DescendantNodes().OfType<ClassDeclarationSyntax>().Single();
        var actual = (Members: type.Members.Count, Methods: type.Members.OfType<MethodDeclarationSyntax>().Count(),
            Consts: type.Members.OfType<FieldDeclarationSyntax>().Count(f => f.Modifiers.Any(SyntaxKind.ConstKeyword)));
        Assert.Equal((10000, methods ? 10000 : 0, methods ? 0 : 10000), actual);
        return actual.ToString();
    }

    // ---- row 11: generic nesting 16 --------------------------------------------------------------------------------

    private static string Generic(int depth)
    {
        string path = Repeat(".Value", depth);
        return $"{Boxed(depth)} b = default;\nWriteLine(b{path});\npublic struct Box<T> {{ public T Value; }}\n";
    }

    // A tag at every level and the innermost value, all distinct and none zero.
    private static string TaggedGeneric(int depth)
    {
        var sb = new StringBuilder($"{Boxed(depth)} b = default;\n");
        for (int i = 0; i < depth; i++) sb.AppendLine($"b{Repeat(".Value", i)}.Tag = {i + 1};");
        string leaf = "b" + Repeat(".Value", depth);
        sb.AppendLine($"{leaf} = 100;\nWriteLine({leaf});");
        for (int i = 0; i < depth; i++) sb.AppendLine($"WriteLine(b{Repeat(".Value", i)}.Tag);");
        sb.AppendLine("public struct Box<T> { public int Tag; public T Value; }");
        return sb.ToString();
    }

    private static string Boxed(int depth)
    {
        string type = "int";
        for (int i = 0; i < depth; i++) type = $"Box<{type}>";
        return type;
    }

    private static string Repeat(string text, int count) => string.Concat(Enumerable.Repeat(text, count));

    private static string Lines(int first, IEnumerable<int> rest) => string.Concat(rest.Prepend(first).Select(n => $"{n}\n"));

    private static string GenericCensus(CompilationUnitSyntax root, int depth)
    {
        var actual = (Depth: Depth(root, n => n is GenericNameSyntax), Reads: Depth(root, n => n is MemberAccessExpressionSyntax));
        Assert.Equal((depth, depth), actual);
        return actual.ToString();
    }

    // ---- row 12: struct depth 64; 1,000 flattened leaf fields ------------------------------------------------------

    // S0 holds V; every level above it holds a Tag and the level below.
    private static string DeepStruct()
    {
        var sb = new StringBuilder("S63 s = default;\n");
        for (int i = 0; i < 63; i++) sb.AppendLine($"s{Repeat(".Inner", i)}.Tag = {63 - i};");
        string leaf = "s" + Repeat(".Inner", 63) + ".V";
        sb.AppendLine($"{leaf} = 100;\nWriteLine({leaf});");
        for (int i = 0; i < 63; i++) sb.AppendLine($"WriteLine(s{Repeat(".Inner", i)}.Tag);");
        sb.AppendLine("public struct S0 { public int V; }");
        for (int i = 1; i < 64; i++) sb.AppendLine($"public struct S{i} {{ public int Tag; public S{i - 1} Inner; }}");
        return sb.ToString();
    }

    private static string WideStruct()
    {
        var sb = LeafSum("Wide", Enumerable.Range(0, 1000).Select(i => $"s.F{i}"));
        sb.AppendLine("public struct Wide\n{");
        for (int i = 0; i < 1000; i++) sb.AppendLine($"public int F{i};");
        sb.AppendLine("}");
        return sb.ToString();
    }

    private static string TenByHundred()
    {
        var sb = LeafSum("Outer", Enumerable.Range(0, 1000).Select(i => $"s.G{i / 100}.F{i % 100}"));
        sb.AppendLine("public struct Inner\n{");
        for (int i = 0; i < 100; i++) sb.AppendLine($"public int F{i};");
        sb.AppendLine("}\npublic struct Outer\n{");
        for (int i = 0; i < 10; i++) sb.AppendLine($"public Inner G{i};");
        sb.AppendLine("}");
        return sb.ToString();
    }

    // Writes 1..1000 to the leaves and then adds them up, one statement each, so two leaves that share storage show.
    private static StringBuilder LeafSum(string type, IEnumerable<string> leaves)
    {
        var sb = new StringBuilder($"{type} s = default;\n");
        int value = 0;
        foreach (string leaf in leaves) sb.AppendLine($"{leaf} = {++value};");
        sb.AppendLine("int sum = 0;");
        foreach (string leaf in leaves) sb.AppendLine($"sum += {leaf};");
        sb.AppendLine("WriteLine(sum);");
        return sb;
    }

    // Walks the by-value layout of `name` with an explicit stack: struct levels on the deepest path and leaf occurrences.
    private static string StructCensus(CompilationUnitSyntax root, string name, int depth, int leaves)
    {
        var structs = root.DescendantNodes().OfType<StructDeclarationSyntax>().ToDictionary(
            s => s.Identifier.ValueText,
            s => s.Members.OfType<FieldDeclarationSyntax>()
                .SelectMany(f => f.Declaration.Variables.Select(_ => f.Declaration.Type.ToString())).ToArray(),
            StringComparer.Ordinal);
        int deepest = 0;
        int leafCount = 0;
        var stack = new Stack<(string Type, int Level)>();
        stack.Push((name, 0));
        while (stack.Count > 0)
        {
            var (type, level) = stack.Pop();
            if (!structs.TryGetValue(type, out var fields))
            {
                leafCount++;
                continue;
            }
            deepest = Math.Max(deepest, level + 1);
            foreach (string field in fields) stack.Push((field, level + 1));
        }
        Assert.Equal((depth, leaves), (deepest, leafCount));
        return $"struct levels = {deepest}, leaf fields = {leafCount}";
    }

    // ---- row 13: 100 local functions per member --------------------------------------------------------------------

    private static string LocalFunctions()
    {
        var sb = new StringBuilder("WriteLine(P.F(1));\nstatic class P\n{\npublic static int F(int x)\n{\n");
        for (int i = 0; i < 100; i++) sb.AppendLine($"static int L{i}(int y) => y + 1;");
        for (int i = 0; i < 100; i++) sb.AppendLine($"x = L{i}(x);");
        sb.AppendLine("return x;\n}\n}");
        return sb.ToString();
    }

    private static string LocalFunctionsCensus(CompilationUnitSyntax root)
    {
        var member = root.DescendantNodes().OfType<MethodDeclarationSyntax>().Single();
        var declared = member.Body!.Statements.OfType<LocalFunctionStatementSyntax>().Select(f => f.Identifier.ValueText).ToArray();
        var called = member.DescendantNodes().OfType<InvocationExpressionSyntax>().Select(i => i.Expression.ToString()).ToArray();
        Assert.Equal((100, 100), (declared.Length, called.Length));
        Assert.Equal(declared, called);
        return $"local functions = {declared.Length}, calls = {called.Length}";
    }

    // ---- counting --------------------------------------------------------------------------------------------------

    private static SyntaxNode Function(CompilationUnitSyntax root, string name)
    {
        var function = root.DescendantNodes().OfType<LocalFunctionStatementSyntax>().Single(f => f.Identifier.ValueText == name);
        return (SyntaxNode?)function.Body ?? function.ExpressionBody!;
    }

    // DescendantNodes and ChildNodes do not recurse, so deep trees cost the test process no stack.
    private static int Count<T>(SyntaxNode node) where T : SyntaxNode => node.DescendantNodes().OfType<T>().Count();

    private static int CountStatements(SyntaxNode body) =>
        body.DescendantNodes().Count(n => n is StatementSyntax and not BlockSyntax and not LocalFunctionStatementSyntax);

    private static int CountLocals(SyntaxNode body) =>
        Count<VariableDeclaratorSyntax>(body) + Count<SingleVariableDesignationSyntax>(body) + Count<ForEachStatementSyntax>(body);

    private static int CountRefLocals(SyntaxNode body) =>
        body.DescendantNodes().OfType<VariableDeclarationSyntax>().Where(d => d.Type is RefTypeSyntax).Sum(d => d.Variables.Count);

    private static int CountBranches(SyntaxNode body) => body.DescendantNodes().Count(n =>
        n is IfStatementSyntax or ForStatementSyntax or ForEachStatementSyntax or WhileStatementSyntax or DoStatementSyntax
            or ConditionalExpressionSyntax or SwitchLabelSyntax or SwitchExpressionArmSyntax or WhenClauseSyntax
        || n.IsKind(SyntaxKind.LogicalAndExpression) || n.IsKind(SyntaxKind.LogicalOrExpression));

    // The most `level` nodes on any path below `root`.
    private static int Depth(SyntaxNode root, Func<SyntaxNode, bool> level)
    {
        int deepest = 0;
        var stack = new Stack<(SyntaxNode Node, int Depth)>();
        stack.Push((root, 0));
        while (stack.Count > 0)
        {
            var (node, depth) = stack.Pop();
            foreach (var child in node.ChildNodes())
            {
                int next = level(child) ? depth + 1 : depth;
                deepest = Math.Max(deepest, next);
                stack.Push((child, next));
            }
        }
        return deepest;
    }
}
