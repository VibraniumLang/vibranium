using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Xunit;

namespace Vibranium.Tests;

// Self-hosted twin of N105 (self-fix-refcycle): managed vib-self (and vib-stage2 when VIBRANIUM_TEST_STAGE2 is set, as the
// release parity gate does) reports exactly Stage-0's ID set on every row of Round12RefCycleTests.
internal static class SelfRefCycleParity
{
    private static string Src => Path.Combine(Round11AuditAssertions.RepoRoot, "src");

    internal static void AssertSelfIds(string shape, string source, string ids)
    {
        string dir = Path.Combine(Path.GetTempPath(), $"vibranium-self-refcycle-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            string path = Path.Combine(dir, "Program.cs");
            File.WriteAllText(path, source, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            string[] expected = ids.Length == 0 ? [] : ids.Split(',');
            AssertIds(shape, "vib-self", Round12RuleWitness.Run(Round11AuditAssertions.DotnetExe, null,
                Round11AuditAssertions.SelfCompiler, "check", path, "--sysroot", Src), expected);
            if (Environment.GetEnvironmentVariable("VIBRANIUM_TEST_STAGE2") is string stage2 && stage2.Length > 0)
                AssertIds(shape, "vib-stage2", Round12RuleWitness.Run(stage2, null, "check", path, "--sysroot", Src), expected);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private static void AssertIds(string shape, string who, (int Exit, string Out, string Err) run, string[] expected)
    {
        string output = run.Out + run.Err;
        string[] actual = Regex.Matches(output, @"VIB\d{3}").Select(m => m.Value).Distinct().Order(StringComparer.Ordinal).ToArray();
        Assert.True((run.Exit != 0) == (actual.Length > 0), $"{shape}: {who} exit {run.Exit} disagrees with its diagnostics:\n{output}");
        Assert.True(actual.SequenceEqual(expected), $"{shape}: {who} reported [{string.Join(",", actual)}], expected [{string.Join(",", expected)}]\n{output}");
    }
}

public sealed class Round12SelfRefCycleUafTests
{
    [Theory]
    [MemberData(nameof(Round12RefCycleTests.UseAfterFreeRows), MemberType = typeof(Round12RefCycleTests))]
    public void SelfRejectsUseAfterFreeRow_ExactlyVib003(string shape, string source) =>
        SelfRefCycleParity.AssertSelfIds(shape, source, "VIB003");
}

public sealed class Round12SelfRefCycleConservativeTests
{
    [Theory]
    [MemberData(nameof(Round12RefCycleTests.ConservativeRows), MemberType = typeof(Round12RefCycleTests))]
    public void SelfRejectsConservativeRow_ExactlyVib003(string shape, string source) =>
        SelfRefCycleParity.AssertSelfIds(shape, source, "VIB003");
}

public sealed class Round12SelfRefCycleControlTests
{
    [Theory]
    [MemberData(nameof(Round12RefCycleTests.ControlRows), MemberType = typeof(Round12RefCycleTests))]
    public void SelfControlRow_HasStage0Ids(string shape, string source, string ids) =>
        SelfRefCycleParity.AssertSelfIds(shape, source, ids);

    // e47 (RP §3): not in Round12RefCycleTests; a cursor by `ref` is VIB000 at the parameter, and the call is VIB003.
    private const string E47 = """
        Option<Node> a = Some(new Node(1, Some(new Node(2, None))));
        ref Option<Node> rx = ref a;
        var m = rx.AsMut();
        if (m is Some<Node>(var k)) rx = ref k.Next;
        CutRef(ref m);
        rx = Some(new Node(7, None));
        WriteLine(a.IsSome);
        static void CutRef(ref OptionMut<Node> c) { c.Set(None); }
        public sealed class Node(int v, Option<Node> next) { public int V = v; public Option<Node> Next = next; }
        """;

    [Fact]
    public async Task E47CursorRefArg_AllFrontendsReportVib000AndVib003()
    {
        await Round12SwitchGuardBorrowTests.AssertRoslynIdsAsync("e47-cursor-ref-arg", E47, "VIB000,VIB003");
        SelfRefCycleParity.AssertSelfIds("e47-cursor-ref-arg", E47, "VIB000,VIB003");
    }
}

// N141: a store, element store or push whose right-hand side re-points a shared ancestor (`ro`, which an `in` argument made a
// shared-only ancestor of the receiver's ref) into the receiver's payload. The target's two-phase reservation keeps the receiver's
// exclusive loans reserved while the right-hand side runs, so the re-point itself is accepted, and activation (the store or push)
// is where it must be rejected: a shared-only ancestor is never suspended against an exclusive target loan, only an exclusive
// ancestor is (its loans on the carrier are the carrier's own), so every loan `ro` now holds conflicts with the target's
// exclusive loans. A-C: the target is behind a ref-returning call or UnwrapMut() temp; D1/D2: an element store or push through
// a call temp's reserved receiver; E1/E2: the same through a named ref local, with no call temp at all. Sound, and pinned in
// Round12RefCycleTests.AcceptedRows: a right-hand side that only reads the receiver (p2-* rows), and a shared `in` loan that stays
// shared through a ref-returning call (mh04) or beside a mutable origin (mh05).
public sealed class Round12SelfRefCycleTargetTests
{
    // A: control flow after the target makes Stage-0 capture the call itself, so Stage-0 and the Analyzer reject, by reading.
    private const string WitnessA = """
        using System.Diagnostics.CodeAnalysis;
        Run();
        static void Run()
        {
            var p0 = new Pair(None, 0);
            var p = new Pair(Some(new Box(new Pair(None, 2))), 1);
            ref readonly Pair ro = ref p0;
            ref Pair r2 = ref ChooseP(ref p, in ro);
            r2.XRef(1) = (r2.X.AsRef() is Some<Box>(var bx) && (ro = ref bx.P).V == 2) ? None : None;
            WriteLine(ro.V);
            WriteLine(p.V);
        }
        [return: LifetimeOf("s", "r")]
        static ref Pair ChooseP(ref Pair s, in Pair r) => ref s;
        public struct Pair(Option<Box> x, int v)
        {
            public Option<Box> X = x;
            public int V = v;
            [Mut] [UnscopedRef] public ref Option<Box> XRef(int d) => ref X;
        }
        public sealed class Box(Pair p) { public Pair P = p; }
        """;

    // B: a field of UnwrapMut(). Stage-0 snapshots the field place with a two-phase BindRef, so it appears to accept (N141).
    private const string WitnessB = """
        Run();
        static void Run()
        {
            Option<Node> a = None;
            Option<Node> b = Some(new Node(1, Some(new Node(2, Some(new Node(3, None))))));
            ref readonly Option<Node> ro = ref a;
            ref Option<Node> r2 = ref Choose(ref b, in ro);
            r2.UnwrapMut().Next = (r2.AsRef() is Some<Node>(var k) && k.Next.AsRef() is Some<Node>(var k2) && (ro = ref k2.Next).IsSome) ? None : None;
            WriteLine(ro.IsSome);
            WriteLine(b.IsSome);
        }
        [return: LifetimeOf("s", "r")]
        static ref Option<Node> Choose(ref Option<Node> s, in Option<Node> r) => ref s;
        public sealed class Node(int v, Option<Node> next) { public int V = v; public Option<Node> Next = next; }
        """;

    // C: a ref-returning static call as the target, no control flow. Stage-0 appears to accept (N141).
    private const string WitnessC = """
        Run();
        static void Run()
        {
            int a = 0;
            Vec<int> v = [10, 20, 30];
            ref readonly int ro = ref a;
            ref Vec<int> r2 = ref ChooseV(ref v, in ro);
            Same(ref r2) = Mk((ro = ref r2[0]) + 1);
            WriteLine(ro);
        }
        [return: LifetimeOf("s", "r")]
        static ref Vec<int> ChooseV(ref Vec<int> s, in int r) => ref s;
        static ref Vec<int> Same(ref Vec<int> s) => ref s;
        static Vec<int> Mk(int x) { Vec<int> t = [x, x]; return t; }
        """;

    // D1: an element store through a ref-returning call temp. The receiver reservation and the element reference are two-phase and
    // the old element's buffer, which `ro` now points into, is freed by the store. Stage-0 probably accepts (N141).
    private const string WitnessD1 = """
        Run();
        static void Run()
        {
            int a = 0;
            Vec<Vec<int>> v = [];
            v.Add(Mk(10));
            v.Add(Mk(30));
            ref readonly int ro = ref a;
            ref Vec<Vec<int>> r2 = ref ChooseV(ref v, in ro);
            Same(ref r2)[0] = Mk((ro = ref r2[0][0]) + 1);
            WriteLine(ro);
        }
        [return: LifetimeOf("s", "r")]
        static ref Vec<Vec<int>> ChooseV(ref Vec<Vec<int>> s, in int r) => ref s;
        static ref Vec<Vec<int>> Same(ref Vec<Vec<int>> s) => ref s;
        static Vec<int> Mk(int x) { Vec<int> t = [x, x]; return t; }
        """;

    // D2: a push through a ref-returning call temp, the same conflict with the receiver of a mutating method.
    private const string WitnessD2 = """
        Run();
        static void Run()
        {
            int a = 0;
            Vec<Vec<int>> v = [];
            v.Add(Mk(10));
            v.Add(Mk(30));
            ref readonly int ro = ref a;
            ref Vec<Vec<int>> r2 = ref ChooseV(ref v, in ro);
            Same(ref r2).Push(Mk((ro = ref r2[0][0]) + 1));
            WriteLine(ro);
        }
        [return: LifetimeOf("s", "r")]
        static ref Vec<Vec<int>> ChooseV(ref Vec<Vec<int>> s, in int r) => ref s;
        static ref Vec<Vec<int>> Same(ref Vec<Vec<int>> s) => ref s;
        static Vec<int> Mk(int x) { Vec<int> t = [x, x]; return t; }
        """;

    // E1: an element store through a named ref local, with no call temp. The local dies before the right-hand side, and its
    // two-phase reservation is all that stands between `ro` and the receiver.
    private const string WitnessE1 = """
        Run();
        static void Run()
        {
            int a = 0;
            Vec<Vec<int>> v = [];
            v.Add(Mk(10));
            v.Add(Mk(30));
            ref readonly int ro = ref a;
            ref Vec<Vec<int>> r2 = ref ChooseV(ref v, in ro);
            r2[0] = Mk((ro = ref v[0][0]) + 1);
            WriteLine(ro);
        }
        [return: LifetimeOf("s", "r")]
        static ref Vec<Vec<int>> ChooseV(ref Vec<Vec<int>> s, in int r) => ref s;
        static Vec<int> Mk(int x) { Vec<int> t = [x, x]; return t; }
        """;

    // E2: a push through a named ref local.
    private const string WitnessE2 = """
        Run();
        static void Run()
        {
            int a = 0;
            Vec<Vec<int>> v = [];
            v.Add(Mk(10));
            v.Add(Mk(30));
            ref readonly int ro = ref a;
            ref Vec<Vec<int>> r2 = ref ChooseV(ref v, in ro);
            r2.Push(Mk((ro = ref v[0][0]) + 1));
            WriteLine(ro);
        }
        [return: LifetimeOf("s", "r")]
        static ref Vec<Vec<int>> ChooseV(ref Vec<Vec<int>> s, in int r) => ref s;
        static Vec<int> Mk(int x) { Vec<int> t = [x, x]; return t; }
        """;

    [Fact]
    public async Task RefMethodTargetWithConditionalRhsRepoint_RejectsExactlyVib003()
    {
        var result = await Round12RuleWitness.CheckAllAsync(WitnessA);
        string[] expected = ["VIB003"];
        Assert.True(result.Stage0.SequenceEqual(expected), $"Stage-0 reported [{string.Join(",", result.Stage0)}], expected [VIB003]");
        Assert.True(result.Analyzer.SequenceEqual(expected), $"Analyzer reported [{string.Join(",", result.Analyzer)}], expected [VIB003]");
        Assert.True(result.Self.SequenceEqual(expected), $"vib-self reported [{string.Join(",", result.Self)}], expected [VIB003]\n{result.SelfOutput}");
    }

    [Fact]
    public Task UnwrapMutTargetWithRhsRepoint_SelfRejectsExactlyVib003() => AssertSelfRejectsAsync("b-unwrapmut-rhs-repoint", WitnessB);

    [Fact]
    public Task RefCallTargetWithRhsRepoint_SelfRejectsExactlyVib003() => AssertSelfRejectsAsync("c-refcall-rhs-repoint", WitnessC);

    [Fact]
    public Task RefCallElementStoreWithRhsRepoint_SelfRejectsExactlyVib003() => AssertSelfRejectsAsync("d1-refcall-index-rhs-repoint", WitnessD1);

    [Fact]
    public Task RefCallPushWithRhsRepoint_SelfRejectsExactlyVib003() => AssertSelfRejectsAsync("d2-refcall-push-rhs-repoint", WitnessD2);

    [Fact]
    public Task NamedRefElementStoreWithRhsRepoint_SelfRejectsExactlyVib003() => AssertSelfRejectsAsync("e1-named-ref-index-rhs-repoint", WitnessE1);

    [Fact]
    public Task NamedRefPushWithRhsRepoint_SelfRejectsExactlyVib003() => AssertSelfRejectsAsync("e2-named-ref-push-rhs-repoint", WitnessE2);

    // The shape is C#-valid. Only vib-self is pinned: Stage-0 and the Analyzer must agree with each other, and their verdict is
    // part of the failure message (N141 tracks the Roslyn side where it differs).
    private static async Task AssertSelfRejectsAsync(string shape, string source)
    {
        var result = await Round12RuleWitness.CheckAllAsync(source);
        Assert.True(result.Stage0.SequenceEqual(result.Analyzer),
            $"{shape}: Stage-0 [{string.Join(",", result.Stage0)}] and the Analyzer [{string.Join(",", result.Analyzer)}] disagree");
        string[] expected = ["VIB003"];
        Assert.True(result.Self.SequenceEqual(expected),
            $"{shape}: vib-self reported [{string.Join(",", result.Self)}], expected [VIB003] (Stage-0 reported [{string.Join(",", result.Stage0)}])\n{result.SelfOutput}");
    }
}
