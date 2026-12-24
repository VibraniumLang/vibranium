using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Vibranium.Self;
using Xunit;

namespace Vibranium.Tests;

// vib-self's own cut-offs (recursion depths, hop counters, score bonuses) never turn a "yes" into a "no", and small
// sources do not make it hang. A row marked "control" also passed before the cut-offs were removed.
public sealed class Round12LimitCutoffTests
{
    private const string ConstantCondition = Round11AuditAssertions.ConstantConditionMessage;
    private const string NativeInteger = Round11AuditAssertions.NativeIntegerMessage;

    [Fact]
    public Task ASumOf130TermsIsAConstantCondition() =>
        AssertCutAsync($"if (/*move*/{string.Join(" + ", Enumerable.Repeat("1", 130))} == 130) {{ }}\n", ConstantCondition);

    [Fact]
    public Task AChainOf130LocalConstantsIsAConstantCondition()
    {
        var source = new StringBuilder("const int K0 = 1;\n");
        for (int i = 1; i < 130; i++) source.Append($"const int K{i} = K{i - 1} + 1;\n");
        source.Append("if (/*move*/K129 == 130) { }\n");
        return AssertCutAsync(source.ToString(), ConstantCondition);
    }

    [Fact]
    public Task AChainOf130ConstantFieldsIsAConstantCondition()
    {
        var source = new StringBuilder("static class P\n{\n    const int K0 = 1;\n");
        for (int i = 1; i < 130; i++) source.Append($"    const int K{i} = K{i - 1} + 1;\n");
        source.Append("    static void Main() { if (/*move*/K129 == 130) { } }\n}\n");
        return AssertCutAsync(source.ToString(), ConstantCondition);
    }

    // Each constant uses the one before twice: 2^40 evaluations unless each expression is answered once. This row and
    // the next run only in vib-self's time-limited children, not in the testhost.
    [Fact]
    public void FortyDoublingConstantsAreEvaluatedOnce() =>
        AssertSelfCut(Doubled(40) + "if (/*move*/K40 == 0) { }\n", ConstantCondition);

    // A native-sized cast asks for its operand's number and for its own constancy, which doubled the work per cast.
    [Fact]
    public void FortyNativeCastsReportBothCuts()
    {
        string condition = string.Concat(Enumerable.Repeat("(nint)", 40)) + "1 == 1";
        AssertSelfCut($"if (/*move*/{condition}) {{ }}\n", ConstantCondition);
        AssertSelfCut($"if ((/*move*/nint){condition["(nint)".Length..]}) {{ }}\n", NativeInteger);
    }

    // Each of a circular pair uses the other twice. An expression still being evaluated answers "no", so the checker
    // ends without a cut, and the binder rejects the circle.
    [Fact]
    public void ACircularDoublingPairOfConstantsIsRejectedWithoutACut()
    {
        const string source = "static class P { const int A = B + B; const int B = A + A; static void Main() { if (A == 0) { } } }\n";
        foreach (var (driver, exit, output) in CheckSelf(source))
        {
            Assert.True(exit == 1, $"{driver}:\n{output}");
            Assert.Contains("error VIB000", output, StringComparison.Ordinal);
            Assert.DoesNotContain(ConstantCondition, output, StringComparison.Ordinal);
            Assert.DoesNotContain("panic:", output, StringComparison.Ordinal);
        }
    }

    // All control: shared operands, and enum members with and without a written value, stay constant.
    [Theory]
    [InlineData("const bool A = true;\nconst bool B = true;\nif (/*move*/A && B) { }\n")]
    [InlineData("const bool A = true;\nconst bool B = true;\nif (/*move*/B && A) { }\n")]
    [InlineData("const bool A = true;\nconst bool B = A && true;\nconst bool C = A || false;\nif (/*move*/B && C) { }\n")]
    [InlineData("if (/*move*/E.X == E.X) { }\nenum E { X }\n")]
    [InlineData("if (/*move*/E.X == E.X) { }\nenum E { X = 7 }\n")]
    [InlineData("using static E;\nif (/*move*/X == X) { }\nenum E { X }\n")]
    public Task SharedOperandsAndEnumMembersStayConstant(string source) => AssertCutAsync(source, ConstantCondition);

    // The walk from an alias to its type stopped after 32 hops.
    [Theory]
    [InlineData("int", "default(A34) == 0", "")]
    [InlineData("global::E", "default(A34) == E.X", "enum E { X }\n")]
    public Task AConstantBehind34AliasesIsStillConstant(string root, string condition, string types) => AssertCutAsync(
        AliasChain(34, root, "", $"static class P {{ static void Main() {{ if (/*move*/{condition}) {{ }} }} }}") + types,
        ConstantCondition);

    [Fact]
    public async Task ANativeDefaultBehind34AliasesReportsBothCuts()
    {
        const string body = "static class P { static void Main() { if (/*move*/default(A34) == 0) { } } }";
        await AssertCutAsync(AliasChain(34, "nint", "", body), ConstantCondition);
        // Control: the alias at the root reports the native type by itself.
        await AssertCutAsync(AliasChain(34, "/*move*/nint", "", body.Replace("/*move*/", "", StringComparison.Ordinal)), NativeInteger);
    }

    // Every link of a chain reports cut 17 before the use does, so only the walk itself shows that the use resolves.
    [Fact]
    public void AUseBehind34AliasesResolvesToTheNativeType()
    {
        var front = LimitBounds.Load(AliasChain(34, "nint", "", "static class P { static void Main() { var x = default(A34); } }"));
        Lexer.LexAll(ref front.Sources, ref front.Names, ref front.Tokens, ref front.Diags);
        Parser.ParseAll(in front.Sources, in front.Tokens, ref front.Names, ref front.Ast, ref front.Diags);
        var uses = new List<int>();
        for (int i = 0; i < front.Ast.Nodes.Count; i++)
        {
            if (front.Ast.Nodes[i].Kind == AstKind.TypeNamed && front.Names.Text(front.Ast.Nodes[i].A).SequenceEqual("A34"u8)) uses.Add(i);
        }
        int target = Parser.FollowTypeAliases(Assert.Single(uses), in front.Ast, in front.Names, out int hiding);
        AstNode reached = front.Ast.Nodes[target];
        Assert.Equal((AstKind.TypePrim, (int)TokKind.KwNInt, -1), (reached.Kind, reached.A, hiding));
    }

    // The walks took the first alias of the name in the using list, not the nearest meaning of the name.
    [Theory]
    [InlineData("using A = global::S;\nnamespace N\n{\n    using A = int;\n    static class P { static void Main() { if (/*move*/default(A) == 0) { } } }\n}\nstruct S { }\n")]
    [InlineData("using A = global::S;\nnamespace N\n{\n    enum A { X }\n    static class P { static void Main() { if (/*move*/default(A) == default(A)) { } } }\n}\nstruct S { }\n")]
    public Task TheNearestMeaningOfAnAliasNameDecides(string source) => AssertCutAsync(source, ConstantCondition);

    // Control.
    [Fact]
    public Task AnInnerNativeAliasHidesTheFileAlias() => AssertCutAsync(
        "using A = int;\nnamespace N\n{\n    using A = /*move*/nint;\n    static class P { static void Main() { A x = 0; } }\n}\n",
        NativeInteger);

    // The scan for a null name stopped 64 operators deep.
    [Fact]
    public Task ANullDefaultUnder66OperatorsIsStillReported() => AssertSameLifetimeVerdictsAsync(
        Lifetime(1, "default(string) + \"x\""),
        Lifetime(1, "default(string) + \"x\"" + string.Concat(Enumerable.Repeat(" + \"\"", 65))));

    // The walk to the type of a default stopped after 16 aliases.
    [Fact]
    public Task ANullDefaultBehind17AliasesIsStillReported() => AssertSameLifetimeVerdictsAsync(
        Lifetime(1, "\"x\" + default(A1)"),
        Lifetime(17, "\"x\" + default(A17)"));

    // The spelling String used to win over an alias of that name.
    [Fact]
    public void AnAliasNamedStringIsNotANullName()
    {
        const string source = "using String = int;\nWriteLine(5);\nstatic class K { [return: LifetimeOf(default(String))] public static ref int F(ref int x) => ref x; }\n";
        foreach (var (driver, exit, output) in CheckSelf(source))
        {
            Assert.True(exit == 1, $"{driver}:\n{output}");
            Assert.Equal(new[] { "VIB000" }, Ids(output));
        }
    }

    // Attribute names followed at most 64 aliases and imports.
    [Fact]
    public Task AMutAttributeBehind65AliasesIsRecognized() => Round12RuleWitness.AcceptAsync(
        AliasChain(65, "global::Vibranium.MutAttribute", "", """
            public struct S { public int X; [A65] public void Set(int v) { X = v; } }
            static class P { static void Main() { var s = new S(); s.Set(3); WriteLine(s.X); } }
            """), "3\n");

    [Fact]
    public Task AnImportedNamespaceBehind65AliasesResolvesItsAttribute() => Round12RuleWitness.AcceptAsync(
        AliasChain(65, "global::System.Diagnostics.CodeAnalysis", "", """
            namespace N66
            {
                using A65;
                static class P
                {
                    static void Main() { WriteLine(F(out int i)); }
                    static ref int F([UnscopedRef] out int x) { x = 42; return ref x; }
                }
            }
            """), "42\n");

    // Forty constants that each use the one before twice, read by a LifetimeOf argument. One level is the control.
    [Theory]
    [InlineData(1)]
    [InlineData(40)]
    public void ADoublingChainInALifetimeArgumentIsEvaluatedOnce(int levels)
    {
        string source = Doubled(levels) +
            $"int value = 9;\nWriteLine(F(in value));\n[return: LifetimeOf(K{levels})] static ref readonly int F(in int x) => ref x;\n";
        foreach (var (driver, exit, output) in CheckSelf(source))
        {
            Assert.True(exit == 1, $"{driver}:\n{output}");
            Assert.Contains("error VIB000: LifetimeOf arguments must be string literals or constant string names", output, StringComparison.Ordinal);
            Assert.DoesNotContain("panic:", output, StringComparison.Ordinal);
        }
    }

    // Control.
    [Fact]
    public Task AChainOf40StringConstantsStillNamesTheParameter()
    {
        var source = new StringBuilder("const string K0 = \"x\";\n");
        for (int i = 1; i <= 40; i++) source.Append($"const string K{i} = K{i - 1};\n");
        source.Append("int value = 9;\nWriteLine(F(in value));\n[return: LifetimeOf(K40)] static ref readonly int F(in int x) => ref x;\n");
        return Round12RuleWitness.AcceptAsync(source.ToString(), "9\n");
    }

    // Controls: X is read unchecked and then checked, where the second read must not reuse the first value; and read
    // checked twice, where its overflow shows once (the diagnostic bag also drops an identical second report). The
    // binder runs alone here, as lowering reports the same overflow at X's own declaration.
    [Theory]
    [InlineData("unchecked(X) - X")]
    [InlineData("X + X")]
    public void AReusedConstantKeepsItsCheckingContext(string value)
    {
        var front = LimitBounds.Load($$"""
            const int X = int.MaxValue + 1;
            const int Y = {{value}};
            int value = 9;
            WriteLine(F(in value));
            [return: LifetimeOf(Y)] static ref readonly int F(in int x) => ref x;
            """);
        front.Bind();
        var messages = new List<string>();
        for (int i = 0; i < front.Diags.Items.Count; i++)
            messages.Add(Encoding.UTF8.GetString(front.Diags.MsgPool.Get(front.Diags.Items[i].Message)));
        Assert.Contains("(CS0220)", Assert.Single(messages), StringComparison.Ordinal);
    }

    // A local function hides the member of its name however many points the member's arguments score. It used to get
    // 1,000 points: at 334 int arguments the member's 1,336 beat the long local's 1,334. Two and 333 are controls.
    [Theory]
    [InlineData(2)]
    [InlineData(333)]
    [InlineData(334)]
    public Task ArgumentsOutOfTheLocalFunctionsOrderAreCut(int count) =>
        AssertCutAsync(HiddenMember(count, "/*move*/" + Arguments(count, i => i)), Round12CutSelfTests.CutMessage(13));

    // The other direction: arguments in the local function's order are out of the hidden member's. Two is a control.
    [Theory]
    [InlineData(2)]
    [InlineData(334)]
    public Task ArgumentsInTheLocalFunctionsOrderAreNotCut(int count) =>
        AssertNotCutAsync(HiddenMember(count, Arguments(count, Swapped)));

    // `P.F` names the member whatever local functions are in scope; the local's bonus used to take that call too.
    [Fact]
    public Task AQualifiedCallDoesNotSelectALocalFunction() => AssertNotCutAsync(
        HiddenMember(2, Arguments(2, Swapped)).Replace("return F(", "return P.F(p0: 1, p1: 1) + F(", StringComparison.Ordinal));

    private static async Task AssertNotCutAsync(string source)
    {
        var result = await Round12RuleWitness.CheckAllAsync(source);
        Assert.Empty(result.Stage0);
        Assert.Empty(result.Analyzer);
        foreach (var (driver, exit, output) in CheckSelf(source)) Assert.True(exit == 0, $"{driver}:\n{output}");
    }

    // The local function declares its first two parameters the other way round.
    private static int Swapped(int i) => i < 2 ? 1 - i : i;

    private static string Arguments(int count, Func<int, int> parameter) =>
        string.Join(", ", Enumerable.Range(0, count).Select(i => $"p{parameter(i)}: 1"));

    private static string HiddenMember(int count, string arguments)
    {
        string member = string.Join(", ", Enumerable.Range(0, count).Select(i => $"int p{i}"));
        string local = string.Join(", ", Enumerable.Range(0, count).Select(i => $"long p{Swapped(i)}"));
        return $"static class P\n{{\n    static int F({member}) => 1;\n    static int Main()\n    {{\n" +
            $"        static int F({local}) => 2;\n        return F({arguments});\n    }}\n}}\n";
    }

    // `const int K0 = 0;`, then `levels` constants that each add the one before to itself.
    private static string Doubled(int levels)
    {
        var source = new StringBuilder("const int K0 = 0;\n");
        for (int i = 1; i <= levels; i++) source.Append($"const int K{i} = K{i - 1} + K{i - 1};\n");
        return source.ToString();
    }

    // `using A1 = root;`, then `using Ai = A(i-1);` in each of count-1 nested namespaces around `body`.
    private static string AliasChain(int count, string root, string statements, string body)
    {
        var source = new StringBuilder($"using A1 = {root};\n{statements}");
        for (int i = 2; i <= count; i++) source.Append($"namespace N{i} {{ using A{i} = A{i - 1};\n");
        return source.Append(body).Append('\n').Append('}', count - 1).Append('\n').ToString();
    }

    private static string Lifetime(int aliases, string argument) => AliasChain(aliases, "string", "WriteLine(5);\n",
        $"static class K {{ [return: LifetimeOf({argument})] public static ref int F(ref int x) => ref x; }}");

    // The deep form gets the shallow one's verdicts from every frontend, and vib-self reports the null name in both.
    private static async Task AssertSameLifetimeVerdictsAsync(string shallow, string deep)
    {
        var expected = await Round12RuleWitness.CheckAllAsync(shallow);
        var actual = await Round12RuleWitness.CheckAllAsync(deep);
        Assert.Equal(new[] { "VIB000", "VIB008" }, expected.Self);
        Assert.Equal(expected.Stage0, actual.Stage0);
        Assert.Equal(expected.Analyzer, actual.Analyzer);
        Assert.Equal(actual.Stage0, actual.Analyzer);
        foreach (var (driver, exit, output) in CheckSelf(deep))
        {
            Assert.True(exit == 1, $"{driver}:\n{output}");
            Assert.Equal(expected.Self, Ids(output));
        }
    }

    // The three frontends report the cut at the marked token; vib-self's drivers go first, as they are time-limited.
    private static async Task AssertCutAsync(string markedSource, string message)
    {
        AssertSelfCut(markedSource, message);
        await Round11AuditAssertions.AssertCutRejected(markedSource, message);
    }

    // Each of vib-self's drivers reports the cut once, at the marked token.
    private static void AssertSelfCut(string markedSource, string message)
    {
        const string marker = "/*move*/";
        int start = markedSource.IndexOf(marker, StringComparison.Ordinal);
        string source = markedSource.Replace(marker, "", StringComparison.Ordinal);
        int line = 1 + source[..start].Count(c => c == '\n');
        int column = start - source.LastIndexOf('\n', start);
        foreach (var (driver, exit, output) in CheckSelf(source))
        {
            Assert.True(exit == 1, $"{driver}:\n{output}");
            Assert.Single(Regex.Matches(output, Regex.Escape(message)));
            Assert.Contains($"({line},{column}): error VIB000: {message}", output, StringComparison.Ordinal);
        }
    }

    private static string[] Ids(string output) =>
        Regex.Matches(output, @"error (VIB\d{3}):").Select(match => match.Groups[1].Value).Distinct().Order(StringComparer.Ordinal).ToArray();

    // `check` with each of vib-self's drivers. A driver that needs more than 30 seconds for these small sources hangs.
    private static List<(string Driver, int Exit, string Output)> CheckSelf(string source)
    {
        string temp = Directory.CreateTempSubdirectory("vibranium-limit-cutoff-").FullName;
        try
        {
            string path = Path.Combine(temp, "Program.cs");
            File.WriteAllText(path, source);
            var results = new List<(string Driver, int Exit, string Output)>();
            foreach (var (name, command, prefix) in LimitBounds.Drivers())
            {
                var start = new ProcessStartInfo(command) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
                string[] arguments = [.. prefix, "check", path, "--sysroot", LimitBounds.Src];
                foreach (string argument in arguments) start.ArgumentList.Add(argument);
                using var process = Process.Start(start)!;
                var stdout = process.StandardOutput.ReadToEndAsync();
                var stderr = process.StandardError.ReadToEndAsync();
                if (!process.WaitForExit(30_000))
                {
                    process.Kill(entireProcessTree: true);
                    process.WaitForExit();
                    Assert.Fail($"{name} did not finish within 30 seconds.");
                }
                results.Add((name, process.ExitCode, stdout.GetAwaiter().GetResult() + stderr.GetAwaiter().GetResult()));
            }
            return results;
        }
        finally
        {
            Directory.Delete(temp, recursive: true);
        }
    }
}
