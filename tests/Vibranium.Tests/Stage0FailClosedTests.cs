using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
using Vibranium.Analysis;
using Vibranium.Analyzer;
using Vibranium.Cli;
using Vibranium.Compiler.Core;
using Vibranium.Frontend.Roslyn;
using Xunit;

namespace Vibranium.Tests;

// Neither driver may accept a program because an internal bound was hit or the checker crashed.
public sealed class Stage0FailClosedTests
{
    private const string BrokenChain = "Invalid compiler-ref chain.";

    private static readonly CSharpCompilation Probe =
        CSharpCompilation.Create("Probe", [CSharpSyntaxTree.ParseText("class P { }", path: "P.cs")]);

    [Theory]
    [InlineData(31)]
    [InlineData(32)]
    [InlineData(33)]
    [InlineData(40)]
    public void CompilerRefChaseReachesTheRealRoot(int edges)
    {
        int[] next = Enumerable.Range(1, edges).Append(-1).ToArray();
        Assert.Equal(edges, BorrowAndMoveAnalyzer.ResolveCompilerRefRoot(next, 0));
        Assert.Equal(edges, BorrowAndMoveAnalyzer.ResolveCompilerRefRoot(next, edges));
        Assert.Equal(1, BorrowAndMoveAnalyzer.ResolveCompilerRefRoot([2, -1, 1], 0));

        // The store records that root. The extra slot is the temp being bound.
        int[] bound = [.. next, -1];
        BorrowAndMoveAnalyzer.StoreCompilerRefRoot(bound, edges + 1, 0);
        Assert.Equal(edges, bound[edges + 1]);

        // Rebinding a temp through itself is fine when the chain already ends elsewhere.
        BorrowAndMoveAnalyzer.StoreCompilerRefRoot(bound, 0, 0);
        Assert.Equal(edges, bound[0]);
    }

    [Theory]
    [InlineData(new[] { 0 }, 0)]
    [InlineData(new[] { 1, 0 }, 0)]
    [InlineData(new[] { 1, 2, 1 }, 0)]
    [InlineData(new[] { -2 }, 0)]
    [InlineData(new[] { 5 }, 0)]
    [InlineData(new[] { -1 }, 1)]
    [InlineData(new[] { -1 }, -1)]
    public void CompilerRefChaseRejectsCyclesAndBadLinks(int[] next, int start)
    {
        var error = Assert.Throws<InvalidOperationException>(() => BorrowAndMoveAnalyzer.ResolveCompilerRefRoot(next, start));
        Assert.Equal(BrokenChain, error.Message);
    }

    [Theory]
    [InlineData(new[] { -1 }, 0, 0)]
    [InlineData(new[] { 1, -1 }, 1, 0)]
    [InlineData(new[] { 1, 0, -1 }, 2, 0)]
    [InlineData(new[] { -1 }, 0, 1)]
    public void CompilerRefStoreRejectsWithoutWriting(int[] next, int temp, int target)
    {
        int[] before = [.. next];
        var error = Assert.Throws<InvalidOperationException>(() => BorrowAndMoveAnalyzer.StoreCompilerRefRoot(next, temp, target));
        Assert.Equal(BrokenChain, error.Message);
        Assert.Equal(before, next);
    }

    [Fact]
    public void CompilerRefSelfBindStopsTheAnalysis()
    {
        var span = new VibraniumSpan("self-bind", 0, 1, 1, 1);
        var temp = new MirLocal(0, "temp", new MirType.RefType(MirType.Int32, true), IsParam: false, MirPassKind.ByValue,
            IsScoped: false, IsUsingVar: false, IsRefLocal: true, IsRefMutable: true, IsPatternBinding: false,
            IsCompilerTemp: true, span);
        var block = new MirBasicBlock(0, [new MirStatement.BindRef(0, true, MirPlace.Local(0), span)],
            new MirTerminator.Return(null, null, span));
        var signature = new MirFunctionSignature("F", "F", [], MirType.Void, ReturnsByRef: false, ReturnRefIsMutable: false);
        var function = new MirFunction(signature, false, [temp], [block], span);

        var error = Assert.Throws<InvalidOperationException>(() => BorrowAndMoveAnalyzer.AnalyzeFunction(new MirModule(), function));
        Assert.Equal(BrokenChain, error.Message);
    }

    // Each iteration binds new temps, one through another, to a cursor that was re-pointed from what it borrowed.
    // Every chain ends at the cursor, a user local, so no rebinding can close a cycle.
    [Fact]
    public Task RefTempsReboundInALoopStayAccepted() => Round12SwitchGuardBorrowTests.AssertRoslynIdsAsync("loop-rebind", """
        bool flag = true;
        Option<Node> a = Some(new Node(1, Some(new Node(2, Some(new Node(3, None))))));
        ref Option<Node> cur = ref a;
        while (cur.AsMut() is Some<Node>(var n))
        {
            n.V += flag ? 1 : 2;
            cur = ref n.Next;
            Touch(ref cur, flag ? 1 : 0);
        }
        WriteLine(a.IsSome);
        static void Touch(ref Option<Node> o, int depth) { }
        public sealed class Node(int v, Option<Node> next) { public int V = v; public Option<Node> Next = next; }
        """, "");

    [Fact]
    public void AnalyzerReplacesACrashedCheckWithOneMandatoryError()
    {
        var found = new VibraniumDiagnostic(VibraniumDiagnosticIds.UseAfterMove, "found", new VibraniumSpan("P.cs", 6, 1, 1, 7));
        var ordinary = Assert.Single(VibraniumDiagnosticAnalyzer.Analyze(
            Probe, _ => new VibraniumCheckResult(new MirModule(), [found]), CancellationToken.None));
        Assert.Equal(("VIB001", "found", new TextSpan(6, 1)), (ordinary.Id, ordinary.GetMessage(), ordinary.Location.SourceSpan));

        var crashed = Assert.Single(VibraniumDiagnosticAnalyzer.Analyze(
            Probe, _ => throw new InvalidOperationException("private detail"), CancellationToken.None));
        Assert.Equal("VIB000", crashed.Id);
        Assert.Equal(DiagnosticSeverity.Error, crashed.Severity);
        Assert.Equal(Location.None, crashed.Location);
        Assert.Contains(WellKnownDiagnosticTags.NotConfigurable, crashed.Descriptor.CustomTags);
        Assert.Contains(WellKnownDiagnosticTags.Compiler, crashed.Descriptor.CustomTags);
        Assert.Equal("Internal compiler error in the Vibranium analyzer: InvalidOperationException; please report it.",
            crashed.GetMessage());

        // Converting the second entry throws after the first was converted; the first must not be published.
        var partial = Assert.Single(VibraniumDiagnosticAnalyzer.Analyze(
            Probe, _ => new VibraniumCheckResult(new MirModule(), [found, null!]), CancellationToken.None));
        Assert.Equal("Internal compiler error in the Vibranium analyzer: NullReferenceException; please report it.",
            partial.GetMessage());
    }

    [Fact]
    public void AnalyzerPropagatesOnlyGenuineCancellation()
    {
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        Assert.Throws<OperationCanceledException>(() => VibraniumDiagnosticAnalyzer.Analyze(
            Probe, _ => throw new OperationCanceledException(cancelled.Token), cancelled.Token));

        var stray = Assert.Single(VibraniumDiagnosticAnalyzer.Analyze(
            Probe, _ => throw new OperationCanceledException(), CancellationToken.None));
        Assert.Equal("Internal compiler error in the Vibranium analyzer: OperationCanceledException; please report it.",
            stray.GetMessage());
    }

    [Fact]
    public void CliReportsAThrowingCompilerPhaseAsAnInternalError()
    {
        // The phase decides, not the exception type.
        foreach (Exception thrown in new Exception[] { new InvalidOperationException("private detail"), new IOException("private detail") })
        {
            var error = new StringWriter();
            Assert.False(VibraniumCompilerDriver.TryRunCompilerPhase<int>(() => throw thrown, error, out _));
            Assert.Equal($"error VIB000: Internal compiler error in the Vibranium compiler: {thrown.GetType().Name}; please report it.{Environment.NewLine}",
                error.ToString());
        }

        var quiet = new StringWriter();
        Assert.True(VibraniumCompilerDriver.TryRunCompilerPhase(() => 7, quiet, out int result));
        Assert.Equal((7, ""), (result, quiet.ToString()));
    }

    [Fact]
    public void CliKeepsItsOwnMessageForAManifestTypo()
    {
        string temp = Directory.CreateTempSubdirectory("vibranium-fail-closed-").FullName;
        try
        {
            string manifest = Path.Combine(temp, "vib.manifest");
            File.WriteAllText(manifest, "sauce Program.cs\n");
            var result = Round11AuditAssertions.Run(Round11AuditAssertions.DotnetExe,
                typeof(VibraniumCompilerDriver).Assembly.Location, "check", temp);
            Assert.Equal(1, result.Exit);
            Assert.Equal($"vib error: {manifest}(1,1): unknown manifest directive 'sauce'.{Environment.NewLine}", result.Err);
        }
        finally
        {
            Directory.Delete(temp, recursive: true);
        }
    }

    [Fact]
    public void CliKeepsItsOwnMessageForAMissingClang()
    {
        string temp = Directory.CreateTempSubdirectory("vibranium-fail-closed-").FullName;
        try
        {
            string source = Path.Combine(temp, "Program.cs");
            File.WriteAllText(source, "WriteLine(1);");
            string clang = Path.Combine(temp, "no-such-clang");
            string binary = Path.Combine(temp, "program");
            var result = Round11AuditAssertions.Run(Round11AuditAssertions.DotnetExe,
                typeof(VibraniumCompilerDriver).Assembly.Location, "build", source, "--cc", clang, "-o", binary,
                "--sysroot", Path.Combine(Round11AuditAssertions.RepoRoot, "src"));
            Assert.Equal(1, result.Exit);
            Assert.StartsWith("vib error: ", result.Err, StringComparison.Ordinal);
            Assert.Contains(clang, result.Err, StringComparison.Ordinal);
            Assert.False(File.Exists(binary));
        }
        finally
        {
            Directory.Delete(temp, recursive: true);
        }
    }
}
