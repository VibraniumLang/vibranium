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
// primary-constructor parameter from a field initializer, writes through a captured parameter from a method,
// IsEmpty on a borrowed Option wrapper, a reference to a Core wrapper's payload, the `class?` constraint,
// `foreach (ref ..)` over a member of a class receiver, and references to members of `this`.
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

    // Changing a captured parameter's contents is not reassigning it: the method's receiver decides.
    [Theory]
    [InlineData("var h = new Holder([1]);\nh.Add(2);\nWriteLine(h.Count());\nsealed class Holder(Vec<int> items)\n{\n    [Mut] public void Add(int x) { items += x; }\n    public int Count() => items.Count;\n}\n", "2\n")]
    [InlineData("var h = new Holder(new Tally(0));\nh.Add(2);\nh.Add(3);\nWriteLine(h.Total());\nsealed class Holder(Tally tally)\n{\n    [Mut] public void Add(int x) { tally += x; }\n    public int Total() => tally.Sum;\n}\npublic struct Tally(int s) { public int Sum = s; public void operator +=(int x) { Sum += x; } }\n", "5\n")]
    [InlineData("var h = new Holder(new Acc());\nh.Add(4);\nWriteLine(h.Total());\nsealed class Holder(Acc acc)\n{\n    [Mut] public void Add(long x) { acc += x; }\n    public long Total() => acc.Sum;\n}\nsealed class Acc { public long Sum; [Mut] public void operator +=(long v) { Sum += v; } }\n", "4\n")]
    [InlineData("var h = new Holder(new Grid(1));\nh.Set(6);\nWriteLine(h.Get());\nsealed class Holder(Grid g)\n{\n    [Mut] public void Set(int v) { g[0] = v; }\n    public int Get() => g[0];\n}\npublic struct Grid(int a) { public int A = a; public int this[int i] { readonly get => A + i; [Mut] set { A = value; } } }\n", "6\n")]
    public Task AMutMethodWritesThroughACapturedParameter(string source, string expected) =>
        Round12RuleWitness.AcceptAsync(source, expected);

    [Theory]
    [InlineData("var h = new Holder([1]);\nh.Add(2);\nsealed class Holder(Vec<int> items) { public void Add(int x) { items += x; } }\n")]
    [InlineData("var h = new Holder(new Tally(0));\nh.Add(2);\nsealed class Holder(Tally tally) { public void Add(int x) { tally += x; } }\npublic struct Tally(int s) { public int Sum = s; public void operator +=(int x) { Sum += x; } }\n")]
    [InlineData("var h = new Holder(new Acc());\nh.Add(4);\nsealed class Holder(Acc acc) { public void Add(long x) { acc += x; } }\nsealed class Acc { public long Sum; [Mut] public void operator +=(long v) { Sum += v; } }\n")]
    [InlineData("var h = new Holder(new Grid(1));\nh.Set(6);\nsealed class Holder(Grid g) { public void Set(int v) { g[0] = v; } }\npublic struct Grid(int a) { public int A = a; public int this[int i] { readonly get => A + i; [Mut] set { A = value; } } }\n")]
    public Task AnUnmarkedMethodCannotWriteThroughACapturedParameter(string source) =>
        Round12RuleWitness.RejectAsync(source, "VIB004", exact: true);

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
    [InlineData("var s = Some(5);\nref readonly int r = ref G(in s).Value;\nWriteLine(r);\nstatic ref readonly Some<int> G(in Some<int> w) => ref w;\n", "5\n")]
    [InlineData("var h = new H();\nref readonly int r = ref h.GetW().Value;\nWriteLine(r);\nWriteLine(h.Read());\nsealed class H\n{\n    private Some<int> _w = Some(4);\n    public ref readonly Some<int> W => ref _w;\n    public ref readonly Some<int> GetW() => ref _w;\n    public int Read() { ref readonly int x = ref W.Value; return x; }\n}\n", "4\n4\n")]
    [InlineData("Option<Some<int>> o = Some(Some(3));\nref readonly int r = ref o.UnwrapMut().Value;\nWriteLine(r);\n", "3\n")]
    [InlineData("var s = Some(6);\nWriteLine(Get(in s));\nstatic ref readonly T Get<T>(in Some<T> w) => ref w.Value;\n", "6\n")]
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

    // Controls: the reference borrows the whole wrapper, however it was reached, and it cannot outlive the
    // wrapper's owner. A mutable or temporary source is still refused.
    [Theory]
    [InlineData("VIB003", "var s = Some(5);\nref readonly int r = ref s.Value;\ns = Some(6);\nWriteLine(r);\n")]
    [InlineData("VIB003", "var s = Some(new Box(3));\nref readonly Box b = ref s.Value;\nEat(s);\nWriteLine(b.V);\nstatic void Eat(Some<Box> w) { }\nsealed class Box(int v) { public int V = v; }\n")]
    [InlineData("VIB003", "var s = Some(5);\nref readonly int r = ref s.Value;\nSet(ref s);\nWriteLine(r);\nstatic void Set(ref Some<int> w) => w = Some(6);\n")]
    [InlineData("VIB003", "var s = Some(5);\nref readonly int r = ref s.Value;\nInit(out s);\nWriteLine(r);\nstatic void Init(out Some<int> w) => w = Some(6);\n")]
    [InlineData("VIB003", "var h = new H();\nref readonly int r = ref h.W.Value;\nh.W = Some(9);\nWriteLine(r);\nsealed class H { public Some<int> W = Some(1); }\n")]
    [InlineData("VIB003", "Vec<Some<int>> v = [Some(1)];\nref readonly int r = ref v[0].Value;\nv.Push(Some(2));\nWriteLine(r);\n")]
    [InlineData("VIB003", "var s = Some(1);\nref Some<int> rs = ref s;\nref readonly int r = ref rs.Value;\nrs = Some(2);\nWriteLine(r);\n")]
    [InlineData("VIB003", "Option<Some<Box>> o = Some(Some(new Box(1)));\nif (o is Some<Some<Box>>(var sb))\n{\n    ref readonly Box b = ref sb.Value;\n    o = None;\n    WriteLine(b.V);\n}\nsealed class Box(int v) { public int V = v; }\n")]
    [InlineData("VIB003", "var s = Some(5);\nref readonly int r = ref G(in s).Value;\ns = Some(6);\nWriteLine(r);\nstatic ref readonly Some<int> G(in Some<int> w) => ref w;\n")]
    [InlineData("VIB003", "Option<Some<int>> o = Some(Some(3));\nref readonly int r = ref o.UnwrapMut().Value;\no = None;\nWriteLine(r);\n")]
    [InlineData("VIB007", "var h = new H();\nWriteLine(F(h));\nstatic ref readonly int F(H h) => ref h.W.Value;\nsealed class H { public Some<int> W = Some(1); }\n")]
    [InlineData("VIB007", "WriteLine(F(new H()));\nstatic ref int F(H h) => ref h.N;\nsealed class H { public int N; }\n")]
    [InlineData("VIB007", "ref readonly int r = ref F().W.Value;\nWriteLine(r);\nstatic H F() => new H();\nsealed class H { public Some<int> W = Some(1); }\n")]
    public Task APayloadReferenceKeepsItsWrapperBorrowed(string id, string source) =>
        Round12RuleWitness.RejectAsync(source, id, exact: true);

    // A payload inside a payload is copied to a temporary, so a reference into it cannot outlive the statement.
    [Theory]
    [InlineData("var s = Some(Some(5));\nref readonly int r = ref s.Value.Value;\nWriteLine(r);\n")]
    [InlineData("var s = Some(new P(7));\nref readonly int r = ref s.Value.X;\nWriteLine(r);\npublic readonly struct P(int x) { public readonly int X = x; }\n")]
    public Task AReferenceIntoACopiedPayloadEscapes(string source) =>
        Round12RuleWitness.RejectAsync(source, "VIB007", exact: true);

    [Theory]
    [InlineData("Option<Box> o = Some(new Box(1));\nvar m = o.AsMut();\nif (m is Some<Box>(var b))\n{\n    b = new Box(7);\n    WriteLine(b.V);\n}\nsealed class Box(int v) { public int V = v; }\n")]
    [InlineData("Option<Box> o = Some(new Box(1));\nif (o is Some<Box>(var b)) b = new Box(7);\nsealed class Box(int v) { public int V = v; }\n")]
    public Task ReassigningABorrowedBindingSaysSo(string source) =>
        Round12RuleWitness.RejectAsync(source, "VIB004", message: "Cannot reassign a pattern binding that borrows from its scrutinee.");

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

    [Theory]
    [InlineData("var b = Id(new Box());\nWriteLine(b.V);\nstatic T Id<T>(T x) where T : /*at*/class? => x;\nsealed class Box { public int V = 1; }\n", "VIB008", "Nullable constraint 'class?' is banned in Vibranium; use 'class'.")]
    [InlineData("WriteLine(new Cell<Box>().A);\nsealed class Box { public int V = 1; }\nsealed class Cell<T> where T : /*at*/class? { public int A = 1; }\n", "VIB008", "Nullable constraint 'class?' is banned in Vibranium; use 'class'.")]
    [InlineData("WriteLine(Id(5));\nstatic T Id<T>(T x) where T : /*at*/notnull => x;\n", "VIB000", "The 'notnull' constraint is not supported in Vibranium v0.2; Vibranium types are never null, so omit it.")]
    public async Task ARejectedConstraintIsReportedOnce(string marked, string id, string message)
    {
        var (_, _, self, _, line, column) = await CheckAsync(marked);
        AssertSelfLine(self, line, column, id, message);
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

    private static string Items(string body) =>
        "var p = new P();\np.Go();\nWriteLine(p.Items[0] * 100 + p.Items[1]);\n" +
        "sealed class P\n{\n    public Vec<int> Items = [1, 2];\n    [Mut] public void Go() { " + body + " }\n}\n";

    // A [Mut] member owns its receiver exclusively, with or without `this.`.
    [Theory]
    [InlineData("foreach (ref var e in this.Items) e += 1;", "203\n")]
    [InlineData("foreach (ref var e in Items) e += 1;", "203\n")]
    [InlineData("foreach (ref var e in Items.AsSpan()) e += 1;", "203\n")]
    [InlineData("ref var r = ref this.Items[0]; r += 10;", "1102\n")]
    [InlineData("Span<int> s = this.Items.AsSpan(); s[0] += 10;", "1102\n")]
    public Task AMutMethodWritesItsOwnItems(string body, string expected) => Round12RuleWitness.AcceptAsync(Items(body), expected);

    [Theory]
    [InlineData("var p = new P();\np.Go();\nWriteLine(p.Held.Items[0] * 100 + p.Held.Items[1]);\nsealed class Q { public Vec<int> Items = [1, 2]; }\nsealed class P\n{\n    public Q Held = new Q();\n    [Mut] public void Go() { foreach (ref var e in this.Held.Items) e += 1; }\n}\n")]
    [InlineData("var p = new P();\np.Go();\nWriteLine(p.Held.Items[0] * 100 + p.Held.Items[1]);\nstruct Q(Vec<int> items) { public Vec<int> Items = items; }\nsealed class P\n{\n    public Q Held = new Q([1, 2]);\n    [Mut] public void Go() { foreach (ref var e in Held.Items) e += 1; }\n}\n")]
    [InlineData("var p = new P([1, 2]);\np.Go();\nWriteLine(p.Items[0] * 100 + p.Items[1]);\nstruct P(Vec<int> items)\n{\n    public Vec<int> Items = items;\n    public void Go() { foreach (ref var e in this.Items) e += 1; }\n}\n")]
    [InlineData("var p = new P();\np.Go();\nWriteLine(p.Held.Items[0] * 100 + p.Held.Items[1]);\nsealed class Q { public Vec<int> Items = [1, 2]; }\nsealed class P\n{\n    public readonly Q Held = new Q();\n    [Mut] public void Go() { foreach (ref var e in this.Held.Items) e += 1; }\n}\n")]
    [InlineData("var p = new P();\nforeach (ref var e in p.Held.Items) e += 1;\nWriteLine(p.Held.Items[0] * 100 + p.Held.Items[1]);\nsealed class Q { public Vec<int> Items = [1, 2]; }\nsealed class P { public readonly Q Held = new Q(); }\n")]
    [InlineData("var p = new P();\nforeach (ref var e in p.Held.Obj.Items) e += 1;\nWriteLine(p.Held.Obj.Items[0] * 100 + p.Held.Obj.Items[1]);\nstruct S(Q obj) { public Q Obj = obj; }\nsealed class Q { public Vec<int> Items = [1, 2]; }\nsealed class P { public readonly S Held = new S(new Q()); }\n")]
    public Task AnOwnedReceiverWritesNestedItems(string source) => Round12RuleWitness.AcceptAsync(source, "203\n");

    // Known difference: Stage-0 builds the fields of a new object in temporaries, so it refuses to keep a view of one.
    [Theory]
    [InlineData("foreach (ref var e in this.Items) e += 1;")]
    [InlineData("Span<int> s = Items.AsSpan(); s[0] = 5;")]
    [InlineData("ref int r = ref Items[0]; r = 9;")]
    public async Task AConstructorKeepsAViewOfItsOwnFieldOnlyInSelf(string body)
    {
        var check = await Round12RuleWitness.CheckAllAsync(
            "var p = new P();\nWriteLine(p.Items[0] * 100 + p.Items[1]);\n" +
            "sealed class P\n{\n    public Vec<int> Items = [1, 2];\n    public P() { " + body + " }\n}\n");
        Assert.Equal(new[] { "VIB007" }, check.Stage0);
        Assert.Equal(new[] { "VIB007" }, check.Analyzer);
        Assert.True(check.Self.Length == 0, check.SelfOutput);
    }

    // A branching argument makes Stage-0 capture the receiver first.
    [Fact]
    public Task AReadonlyClassFieldBehindARefCallTakesAMutCall() => Round12RuleWitness.AcceptAsync(
        "var h = new Holder(new Counter(1));\nbool big = h.N.V > 3;\nSame(ref h).N.Add(big ? 10 : 5);\nWriteLine(h.N.V);\nstatic ref Holder Same(ref Holder x) => ref x;\npublic sealed class Holder(Counter n) { public readonly Counter N = n; }\npublic sealed class Counter(int v) { public int V = v; [Mut] public void Add(int d) { V += d; } }\n",
        "6\n");

    // A `readonly` field that holds a class fixes the reference, not the object.
    [Fact]
    public Task AReadonlyClassFieldTakesMutCalls() => Round12RuleWitness.AcceptAsync(
        "var h = new Holder(new Counter(1));\nh.N.Bump();\nh.N.Add(5);\nWriteLine(h.N.V);\npublic sealed class Holder(Counter n) { public readonly Counter N = n; }\npublic sealed class Counter(int v)\n{\n    public int V = v;\n    [Mut] public void Bump() { V += 1; }\n    [Mut] public void Add(int d) { V += d; }\n}\n",
        "7\n");

    [Theory]
    [InlineData("h.Go();\nsealed class Holder\n{\n    public readonly Counter N = new Counter();\n    public void Go() { N.Bump(); }\n}\n")]
    [InlineData("F(in h);\nstatic void F(in Holder o) => o.N.Bump();\nsealed class Holder { public readonly Counter N = new Counter(); }\n")]
    public Task ASharedPathStillRefusesAMutCall(string rest) => Round12RuleWitness.RejectAsync(
        "var h = new Holder();\n" + rest + "sealed class Counter { public int V; [Mut] public void Bump() { V += 1; } }\n",
        "VIB004", exact: true);

    [Theory]
    [InlineData("public void Go() { foreach (ref var e in this.Items) e += 1; }", "p.Go();")]
    [InlineData("public void Go() { foreach (ref var e in Items) e += 1; }", "p.Go();")]
    [InlineData("public Q Held = new Q(); public void Go() { foreach (ref var e in this.Held.Items) e += 1; }", "p.Go();")]
    [InlineData("public readonly Vec<int> Kept = [1]; [Mut] public void Go() { foreach (ref var e in this.Kept) e += 1; }", "p.Go();")]
    [InlineData("[Mut] public void Go(in Q other) { foreach (ref var e in other.Items) e += 1; }", "p.Go(new Q());")]
    [InlineData("public readonly Q Held = new Q(); public void Go() { foreach (ref var e in this.Held.Items) e += 1; }", "p.Go();")]
    public Task ASharedPathStillRefusesARefForeach(string members, string call) => Round12RuleWitness.RejectAsync(
        "var p = new P();\n" + call + "\nsealed class Q { public Vec<int> Items = [1, 2]; }\nsealed class P\n{\n    public Vec<int> Items = [1, 2];\n    " + members + "\n}\n",
        "VIB004", exact: true);

    [Fact]
    public Task ARefForeachOverOwnItemsStillHoldsItsLoan() => Round12RuleWitness.RejectAsync(
        "var p = new P();\np.Go();\nsealed class P\n{\n    public Vec<int> Items = [1, 2];\n    [Mut] public void Go() { foreach (ref var e in Items) Items.Add(1); }\n}\n",
        "VIB003", exact: true);

    private static string Member(string kind, string body) =>
        "var p = new P();\np.Go();\nWriteLine(p.N);\n" +
        kind + " P\n{\n    public int N;\n    " + body + "\n" +
        "    static void Inc(ref int a) => a += 1;\n    static void Set(out int a) => a = 9;\n}\n";

    // `ref this.N` and `out this.N` reach a member; only `ref this` and `out this` hand out the receiver.
    [Theory]
    [InlineData("ref var r = ref this.N; r = 3;", "3\n")]
    [InlineData("ref var r = ref (this).N; r = 3;", "3\n")]
    [InlineData("ref var r = ref this.N; r += 2; this.N += 2; this.N++;", "5\n")]
    [InlineData("Inc(ref this.N);", "1\n")]
    [InlineData("Set(out this.N);", "9\n")]
    [InlineData("this.N = 4; ref readonly var r = ref this.N; WriteLine(r);", "4\n4\n")]
    public async Task AReferenceToAMemberOfThisIsAccepted(string body, string expected)
    {
        await Round12RuleWitness.AcceptAsync(Member("sealed class", "[Mut] public void Go() { " + body + " }"), expected);
        await Round12RuleWitness.AcceptAsync(Member("struct", "public void Go() { " + body + " }"), expected);
    }

    [Theory]
    [InlineData("ref var r = ref this.N; r = 3;")]
    [InlineData("Inc(ref this.N);")]
    [InlineData("Set(out this.N);")]
    public Task AnUnmarkedMethodCannotReferenceAMemberForWriting(string body) => Round12RuleWitness.RejectAsync(
        Member("sealed class", "public void Go() { " + body + " }"), "VIB004", exact: true);

    [Theory]
    [InlineData("ref P r = ref this; r.N = 3;")]
    [InlineData("ref P r = ref (this); r.N = 3;")]
    [InlineData("Take(ref (this));")]
    public Task HandingOutThisForWritingIsStillCut(string body) => Round12RuleWitness.RejectAsync(
        "var p = new P();\np.Go();\nstruct P\n{\n    public int N;\n    public void Go() { " + body + " }\n    static void Take(ref P other) => other.N = 1;\n}\n",
        "VIB000", "Assigning to this is not supported in Vibranium v0.2; assign the fields individually.", banned: true);
}
