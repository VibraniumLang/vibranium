using System;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Vibranium.Analyzer;
using Vibranium.Cli;
using Vibranium.Frontend.Roslyn;
using Xunit;

namespace Vibranium.Tests;

// Small differences between vib-self and Stage-0: cut C18 inside more expression forms, writes to a captured
// primary-constructor parameter from a field initializer, IsEmpty on a borrowed Option wrapper, and a reference
// to a Core wrapper's payload.
public sealed class Round12SelfSmallParityTests
{
    private const string At = "/*at*/";
    private const string SwitchDeclaration = Round11AuditAssertions.SwitchDeclarationMessage;
    private const string Reassign = "Cannot reassign captured primary-constructor parameter; declare an explicit mutable field instead.";

    private static string Section(string statement) =>
        "WriteLine(0);\n" +
        "class P\n{\n" +
        "    static int G(out int y) { y = 3; return 1; }\n" +
        "    static Cell C(out int y) { y = 3; return new Cell(); }\n" +
        "    static int H(ReadOnlySpan<int> v) => v.Length;\n" +
        "    public static int F(int x)\n    {\n" +
        "        ReadOnlySpan<int> s = [1, 2, 3, 4];\n" +
        "        switch (x)\n        {\n" +
        "            case 0:\n" +
        "                /*at*/" + statement + "\n" +
        "                return s.Length;\n" +
        "            default:\n" +
        "                return 1;\n" +
        "        }\n    }\n}\n" +
        "sealed class Cell { public int V = 1; public int M(int a) => a + V; public int this[int i] => i + V; }\n";

    [Theory]
    [InlineData("if (C(out var y).V > y) return 1;")]
    [InlineData("C(out var y).M(y);")]
    [InlineData("_ = C(out var y)[y];")]
    [InlineData("_ = G(out var y) switch { 1 => y, _ => 0 };")]
    [InlineData("_ = H([G(out var y), y]);")]
    [InlineData("_ = H(s[G(out var y)..]);")]
    [InlineData("_ = H(s[..G(out var y)]);")]
    [InlineData("_ = s[^G(out var y)];")]
    [InlineData("if (G(out var y) is 1) return y;")]
    public async Task AnExpressionVariableAnywhereInASectionStatementIsCut18(string statement)
    {
        var (stage0, analyzer, self, position, line, column) = await CheckAsync(Section(statement));
        Assert.All(stage0, d => Assert.Equal("VIB000", d.Id));
        Assert.All(analyzer, d => Assert.Equal("VIB000", d.Id));
        Assert.Equal(position, Assert.Single(stage0, d => d.Message == SwitchDeclaration).Start);
        Assert.Equal(position, Assert.Single(analyzer, d => d.Message == SwitchDeclaration).Start);
        AssertSelfLine(self, line, column, "VIB000", SwitchDeclaration);
    }

    // Controls: a switch-expression arm, a loop condition and an embedded statement keep their variables.
    [Theory]
    [InlineData("_ = x switch { var v when v == 0 => G(out var y) + y + v, _ => 0 };")]
    [InlineData("while (G(out var y) > y) { }")]
    [InlineData("if (x == 0) _ = G(out var y);")]
    public Task AVariableScopedInsideTheStatementIsNotCut18(string statement) => Round12RuleWitness.AcceptAsync(
        "WriteLine(P.F(0));\nWriteLine(P.F(1));\nclass P\n{\n" +
        "    static int G(out int y) { y = 3; return 1; }\n" +
        "    public static int F(int x)\n    {\n" +
        "        switch (x)\n        {\n" +
        "            case 0:\n" +
        "                " + statement + "\n" +
        "                return 2;\n" +
        "            default:\n" +
        "                return 1;\n" +
        "        }\n    }\n}\n",
        "2\n1\n");

    private static string Primary(string kind, string initializer) =>
        "var c = new C(1);\nWriteLine(c.Read());\n" +
        kind + " C(int x)\n{\n" +
        "    public int A = " + initializer + ";\n" +
        "    public " + (kind == "struct" ? "readonly " : "") + "int Read() => x;\n" +
        "    static int Set(ref int v) { v = 2; return v; }\n" +
        "    static int Fill(out int v) { v = 2; return v; }\n" +
        "}\n" +
        "static class E { public static int Bump(this ref int v) => ++v; }\n";

    [Theory]
    [InlineData("sealed class", "(/*at*/x = 10)", Reassign, "Cannot reassign captured primary-constructor parameter 'x'; declare an explicit mutable field instead.")]
    [InlineData("sealed class", "(/*at*/x += 2)", Reassign, "Cannot reassign captured primary-constructor parameter 'x'; declare an explicit mutable field instead.")]
    [InlineData("sealed class", "/*at*/x++", Reassign, "Cannot mutate captured primary-constructor parameter 'x'; declare an explicit mutable field instead.")]
    [InlineData("struct", "/*at*/x++", Reassign, "Cannot mutate captured primary-constructor parameter 'x'; declare an explicit mutable field instead.")]
    [InlineData("sealed class", "Set(ref /*at*/x)", "Cannot pass captured primary-constructor parameter by 'ref'.", "Cannot pass captured primary-constructor parameter 'x' by 'ref'.")]
    [InlineData("sealed class", "Fill(out /*at*/x)", "Cannot pass captured primary-constructor parameter by 'out'.", "Cannot pass captured primary-constructor parameter 'x' by 'out'.")]
    [InlineData("sealed class", "/*at*/x.Bump()", "Cannot pass captured primary-constructor parameter by 'ref'.", "Cannot pass captured primary-constructor parameter 'x' by 'ref'.")]
    public async Task AFieldInitializerCannotWriteACapturedParameter(string kind, string initializer, string selfMessage, string roslynMessage)
    {
        var (stage0, analyzer, self, _, line, column) = await CheckAsync(Primary(kind, initializer));
        Assert.Equal(new[] { ("VIB004", roslynMessage) }, stage0.Select(d => (d.Id, d.Message)).Distinct());
        Assert.Equal(new[] { ("VIB004", roslynMessage) }, analyzer.Select(d => (d.Id, d.Message)).Distinct());
        AssertSelfLine(self, line, column, "VIB004", selfMessage);
    }

    // Controls: an uncaptured parameter, and the initializer's own variable that hides a captured one.
    [Theory]
    [InlineData("WriteLine(new C(1).A);\nsealed class C(int y) { public int A = (y = 5) + y; }\n", "10\n")]
    [InlineData("var c = new C(1);\nWriteLine(c.A);\nWriteLine(c.Read());\nsealed class C(int x)\n{\n    public int A = Fill(out var x) + (x = 5);\n    public int Read() => x;\n    static int Fill(out int v) { v = 1; return 2; }\n}\n", "7\n1\n")]
    public Task AFieldInitializerWritesItsOwnStorage(string source, string expected) =>
        Round12RuleWitness.AcceptAsync(source, expected);

    [Theory]
    [InlineData("Option<int> o = Some(1);\nvar r = o.AsRef();\nWriteLine(r/*at*/.IsEmpty);\n")]
    [InlineData("Option<int> o = Some(1);\nif (o.AsRef()/*at*/.IsEmpty) WriteLine(0);\n")]
    [InlineData("Option<Node> o = Some(new Node());\nvar m = o.AsMut();\nWriteLine(m/*at*/.IsEmpty);\nsealed class Node { public int V = 1; }\n")]
    public async Task ABorrowedOptionHasNoIsEmpty(string marked)
    {
        var (stage0, _, self, _, line, column) = await CheckAsync(marked, "CS1061");
        Assert.Empty(stage0);
        AssertSelfLine(self, line, column, "VIB000", "'OptionRef<T>' and 'OptionMut<T>' have no 'IsEmpty' member (CS1061); use IsSome.");
    }

    [Fact]
    public Task IsEmptyOnAnOptionAndIsSomeOnItsBorrowsStay() => Round12RuleWitness.AcceptAsync(
        "Option<Node> o = Some(new Node());\nWriteLine(o.IsEmpty);\nWriteLine(o.AsRef().IsSome);\nvar m = o.AsMut();\nWriteLine(m.IsSome);\nsealed class Node { public int V = 1; }\n",
        "False\nTrue\nTrue\n");

    // `ref s.Value` names the wrapper's own storage. Stage-0's natives are pinned with its emitter; here the managed
    // run and vib-self's sanitized natives must agree.
    [Theory]
    [InlineData("var s = Some(5);\nref readonly int r = ref s.Value;\nWriteLine(r);\n", "5\n")]
    [InlineData("var o = Ok(6);\nref readonly int a = ref o.Value;\nvar e = Err(7);\nref readonly int b = ref e.Error;\nWriteLine(a + b);\n", "13\n")]
    [InlineData("var x = Some(1);\nvar y = Some(2);\nref readonly int r = ref x.Value;\nWriteLine(r);\nr = ref y.Value;\nWriteLine(r);\n", "1\n2\n")]
    [InlineData("var s = Some(8);\nWriteLine(F(in s));\nstatic ref readonly int F(in Some<int> w) => ref w.Value;\n", "8\n")]
    [InlineData("var h = new H();\nref readonly int r = ref h.W.Value;\nWriteLine(r);\nsealed class H { public Some<int> W = Some(4); }\n", "4\n")]
    [InlineData("var s = Some(new P(7));\nref readonly P r = ref s.Value;\nWriteLine(r.X);\npublic readonly struct P(int x) { public readonly int X = x; }\n", "7\n")]
    [InlineData("var s = Some(new Box(3));\nref readonly Box b = ref s.Value;\nWriteLine(b.V);\nsealed class Box(int v) { public int V = v; }\n", "3\n")]
    public async Task AReferenceToAWrapperPayloadReadsTheWrapper(string source, string expected)
    {
        var (stage0, analyzer, self, _, _, _) = await CheckAsync(At + source);
        Assert.Empty(stage0);
        Assert.Empty(analyzer);
        Assert.True(self.Exit == 0, self.Err);

        string temp = Path.Combine(Path.GetTempPath(), $"vibranium-r12-small-parity-{Guid.NewGuid():N}");
        Directory.CreateDirectory(temp);
        try
        {
            string src = Path.Combine(Round11AuditAssertions.RepoRoot, "src");
            string path = Path.Combine(temp, "Program.cs");
            File.WriteAllText(path, source);
            var compilation = VibraniumCompilerDriver.CreateCompilationFromPath(path, "Round12SmallParityManaged", includeStd: true);
            string dll = Path.Combine(temp, "Round12SmallParityManaged.dll");
            ManagedTestApp.EmitWithStd(compilation, src, dll);
            var managed = Round12RuleWitness.Run(Round11AuditAssertions.DotnetExe, null, dll);
            Assert.Equal((0, expected, ""), managed);

            string ir = Path.Combine(temp, "self.ll");
            var emit = Round12RuleWitness.Run(Round11AuditAssertions.DotnetExe, null, Round11AuditAssertions.SelfCompiler,
                "emit-ll", path, "--sysroot", src, "--asan", "-o", ir);
            Assert.True(emit.Exit == 0, emit.Out + emit.Err);
            var verify = Round12RuleWitness.Run("opt-18", null, "-passes=verify", "-disable-output", ir);
            Assert.True(verify.Exit == 0, verify.Err);
            foreach (string optimization in new[] { "-O0", "-O3" })
            {
                string native = Path.Combine(temp, $"native{optimization}");
                var build = Round12RuleWitness.Run("clang-18", null, optimization, ir, "-o", native, "-fsanitize=address,leak");
                Assert.True(build.Exit == 0, build.Err);
                Assert.Equal(managed, Round12RuleWitness.Run(native, null));
            }
        }
        finally
        {
            Directory.Delete(temp, recursive: true);
        }
    }

    // Controls: the reference borrows the wrapper, and a mutable or temporary source is still refused.
    [Fact]
    public Task AWrapperBorrowedThroughItsPayloadCannotBeOverwritten() => Round12RuleWitness.RejectAsync(
        "var s = Some(5);\nref readonly int r = ref s.Value;\ns = Some(6);\nWriteLine(r);\n", "VIB003", exact: true);

    [Theory]
    [InlineData("ref readonly int r = ref F().Value;\nWriteLine(r);\nstatic Some<int> F() => Some(1);\n")]
    [InlineData("var s = Some(5);\nref int r = ref s.Value;\nWriteLine(r);\n")]
    public async Task ATemporaryOrMutablePayloadReferenceStaysRejected(string source)
    {
        string temp = Path.Combine(Path.GetTempPath(), $"vibranium-r12-small-parity-{Guid.NewGuid():N}");
        Directory.CreateDirectory(temp);
        try
        {
            string path = Path.Combine(temp, "Program.cs");
            await File.WriteAllTextAsync(path, source);
            var compilation = VibraniumCompilerDriver.CreateCompilationFromPath(path, "Round12SmallParity", includeStd: true);
            Assert.Contains(compilation.GetDiagnostics(), d => d.Severity == DiagnosticSeverity.Error);
            var self = Round11AuditAssertions.Run(Round11AuditAssertions.DotnetExe, Round11AuditAssertions.SelfCompiler,
                "check", path, "--sysroot", Path.Combine(Round11AuditAssertions.RepoRoot, "src"));
            Assert.Equal(1, self.Exit);
            Assert.Contains(": error VIB", self.Err, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(temp, recursive: true);
        }
    }

    private static void AssertSelfLine((int Exit, string Out, string Err) self, int line, int column, string id, string message)
    {
        Assert.Equal(1, self.Exit);
        Assert.Empty(self.Out);
        Assert.EndsWith($"Program.cs({line},{column}): error {id}: {message}\n", self.Err, StringComparison.Ordinal);
        Assert.Equal(1, self.Err.Count(character => character == '\n'));
    }

    // With `csharpError`, the program is C#-invalid: the SDK reports that error, the Vibranium frontends are not asked,
    // and vib-self must reject it on its own.
    private static async Task<((string Id, string Message, int Start)[] Stage0, (string Id, string Message, int Start)[] Analyzer,
        (int Exit, string Out, string Err) Self, int Position, int Line, int Column)> CheckAsync(string marked, string? csharpError = null)
    {
        int position = marked.IndexOf(At, StringComparison.Ordinal);
        Assert.True(position >= 0);
        string source = marked.Remove(position, At.Length);
        int line = 1 + source[..position].Count(character => character == '\n');
        int column = position - source.LastIndexOf('\n', position);
        string temp = Path.Combine(Path.GetTempPath(), $"vibranium-r12-small-parity-{Guid.NewGuid():N}");
        Directory.CreateDirectory(temp);
        try
        {
            string path = Path.Combine(temp, "Program.cs");
            File.WriteAllText(path, source);
            var compilation = VibraniumCompilerDriver.CreateCompilationFromPath(path, "Round12SmallParity", includeStd: true);
            var errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.Id).Distinct().ToArray();
            var stage0 = Array.Empty<(string, string, int)>();
            var analyzer = Array.Empty<(string, string, int)>();
            if (csharpError is null)
            {
                Assert.Empty(errors);
                stage0 = VibraniumFrontend.CompileAndCheck(compilation).Diagnostics.Select(d => (d.Id, d.Message, d.Span.Start)).ToArray();
                analyzer = (await compilation.WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new VibraniumDiagnosticAnalyzer())).GetAnalyzerDiagnosticsAsync())
                    .Select(d => (d.Id, d.GetMessage(), d.Location.SourceSpan.Start)).ToArray();
            }
            else Assert.Equal(new[] { csharpError }, errors);
            var self = Round11AuditAssertions.Run(Round11AuditAssertions.DotnetExe, Round11AuditAssertions.SelfCompiler,
                "check", path, "--sysroot", Path.Combine(Round11AuditAssertions.RepoRoot, "src"));
            return (stage0, analyzer, self, position, line, column);
        }
        finally
        {
            Directory.Delete(temp, recursive: true);
        }
    }
}
