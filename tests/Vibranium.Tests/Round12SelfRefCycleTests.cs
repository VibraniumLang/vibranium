using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Vibranium.Self;
using Interner = Vibranium.Std.Interner;
using Xunit;

namespace Vibranium.Tests;

// Self-hosted twin of N105 (self-fix-refcycle): managed vib-self (and vib-stage2 when VIBRANIUM_TEST_STAGE2 is set, as the
// release parity gate does) reports Stage-0's ID sets, except for explicitly named known differences.
internal static class SelfRefCycleParity
{
    private static string Src => Path.Combine(Round11AuditAssertions.RepoRoot, "src");

    internal static void AssertSelfIds(string shape, string source, string ids, int[]? vib003Lines = null, string? expectedStdout = null)
    {
        string dir = Path.Combine(Path.GetTempPath(), $"vibranium-self-refcycle-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            string path = Path.Combine(dir, "Program.cs");
            File.WriteAllText(path, source, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            string[] expected = ids.Length == 0 ? [] : ids.Split(',');
            int writeLine = shape == Round12RefCycleTests.SweepRow
                ? 1 + source[..source.IndexOf(Round12RefCycleTests.SweepWrite, StringComparison.Ordinal)].Count(c => c == '\n')
                : 0;
            Check("vib-self", Round11AuditAssertions.DotnetExe, [Round11AuditAssertions.SelfCompiler]);
            if (Environment.GetEnvironmentVariable("VIBRANIUM_TEST_STAGE2") is string stage2 && stage2.Length > 0)
                Check("vib-stage2", stage2, []);

            void Check(string who, string executable, string[] prefix)
            {
                var check = Round12RuleWitness.Run(executable, null, [.. prefix, "check", path, "--sysroot", Src]);
                AssertIds(shape, who, check, expected, writeLine, vib003Lines);
                if (expectedStdout is not null)
                {
                    var run = Round12RuleWitness.Run(executable, null, [.. prefix, "run", path, "--sysroot", Src, "--cc", "clang-18"]);
                    Assert.Equal((0, expectedStdout, ""), run);
                }
            }
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    // vib-self's front half in process, for tests that read its MIR or check one function alone.
    internal static void Lower(byte[] source, out TokenArena tokens, out AstArena ast, out Interner names,
        out TypeTable types, out MirModuleArena mir)
    {
        var sources = new SourceTable(1);
        sources.AddFile("Program.cs"u8, source, UnitKinds.App);
        names = new Interner(64);
        tokens = new TokenArena(128);
        ast = new AstArena(128);
        var lowering = new DiagnosticBag(8);
        Lexer.LexAll(ref sources, ref names, ref tokens, ref lowering);
        Parser.ParseAll(in sources, in tokens, ref names, ref ast, ref lowering);
        var binder = new BinderCtx(ref names, compilingStdItself: false, hasStdUnit: false);
        types = new TypeTable(64);
        mir = new MirModuleArena(64);
        DeclBinder.BindDeclarations(ref ast, in tokens, ref names, ref binder, ref types, ref mir, ref lowering);
        Assert.False(lowering.HasErrors);
        FuncLowerer.LowerAllReachable(in ast, in tokens, ref names, ref binder, ref types, ref mir, ref lowering);
    }

    private static void AssertIds(string shape, string who, (int Exit, string Out, string Err) run, string[] expected, int writeLine, int[]? vib003Lines)
    {
        string output = run.Out + run.Err;
        string[] actual = Regex.Matches(output, @"VIB\d{3}").Select(m => m.Value).Distinct().Order(StringComparer.Ordinal).ToArray();
        Assert.True((run.Exit != 0) == (actual.Length > 0), $"{shape}: {who} exit {run.Exit} disagrees with its diagnostics:\n{output}");
        Assert.True(actual.SequenceEqual(expected), $"{shape}: {who} reported [{string.Join(",", actual)}], expected [{string.Join(",", expected)}]\n{output}");
        if (writeLine != 0)
            Assert.Equal([$"Program.cs({writeLine},7): error VIB003:"],
                Regex.Matches(output, @"Program\.cs\(\d+,\d+\): error VIB003:").Select(m => m.Value).ToArray());
        if (vib003Lines is { Length: > 0 })
            Assert.Equal(vib003Lines, Regex.Matches(output, @"Program\.cs\((\d+),\d+\): error VIB003:")
                .Select(m => int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)).Distinct().Order().ToArray());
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

    [Theory]
    [InlineData("known: two-field loan paths", "Right", "")]
    [InlineData("overlapping nested field", "Left", "VIB003")]
    public async Task NestedFieldWrite_HasExactFrontendIds(string shape, string field, string roslynIds)
    {
        // The disjoint Right write is sound and prints 1. Self conservatively overlaps both paths at r.A.B.
        string source = $$"""
            Run();
            static void Run()
            {
                int seed = 0;
                var value = new Outer(new Middle(new Pair(1, 2)));
                ref readonly int ro = ref seed;
                ref Outer r = ref Choose(ref value, in ro);
                ro = ref r.A.B.Left;
                r.A.B.{{field}} = 7;
                WriteLine(ro);
            }
            [return: LifetimeOf("s", "other")]
            static ref Outer Choose(ref Outer s, in int other) => ref s;
            public struct Pair(int left, int right) { public int Left = left; public int Right = right; }
            public struct Middle(Pair b) { public Pair B = b; }
            public struct Outer(Middle a) { public Middle A = a; }
            """;
        await Round12SwitchGuardBorrowTests.AssertRoslynIdsAsync(shape, source, roslynIds);
        SelfRefCycleParity.AssertSelfIds(shape, source, "VIB003");
    }

    [Fact]
    public async Task StructThisThirdFieldIndirection_HasExactFrontendIds()
    {
        // This escape walk intentionally still sees only the first two fields.
        const string shape = "fp-struct-this-depth3";
        const string source = """
            var b = new Box3(7);
            WriteLine(b.First());
            struct Box3 { public Mid M; public Box3(int v) { M = new Mid(new Inner(new Holder(v))); } public ref int First() => ref M.In.H.Items[0]; }
            struct Mid(Inner inner) { public Inner In = inner; }
            struct Inner(Holder h) { public Holder H = h; }
            sealed class Holder(int v) { public Vec<int> Items = [v, v + 1]; }
            """;
        await Round12SwitchGuardBorrowTests.AssertRoslynIdsAsync(shape, source, "");
        SelfRefCycleParity.AssertSelfIds(shape, source, "VIB007");
    }

    [Fact]
    public async Task StackAllocationIdCollision_DoesNotSuspendRefRepointSnapshot()
    {
        // r is local 1. The second Span literal is stack allocation 1, not a borrow through r.
        // Re-derive the program if the collision assertion below fails.
        // The outer re-point retains r's old exclusive loan while Pick's first argument reads the view.
        const string source = """
            Run();
            static void Run()
            {
                int seed = 0;
                scoped ref int r = ref seed;
                Span<int> padding = [0];
                WriteLine(padding.Length);
                Span<int> view = [7];
                r = ref view[0];
                r = ref Pick(view.Length, ref (r = ref seed));
                WriteLine(r);
            }
            static ref int Pick(int value, ref int result) => ref result;
            """;
        SelfRefCycleParity.Lower(Encoding.UTF8.GetBytes(source), out _, out var ast, out var names, out _, out var mir);
        int run = names.Intern("Run"u8);
        var body = Assert.Single(mir.Funcs.AsReadOnlySpan().ToArray(),
            fn => ast.Funcs[mir.FuncInstances[fn.FuncInstId].FuncDeclId].NameId == run);
        int r = names.Intern("r"u8);
        int local = Assert.Single(Enumerable.Range(0, body.LocalCount), i => mir.Locals[body.LocalStart + i].NameId == r);
        // Only Run allocates: 0 is `padding`, and `view`'s allocation must share r's number.
        Assert.Equal(new[] { 0, local }, mir.Insts.AsReadOnlySpan().ToArray()
            .Where(i => i.Op == MirOp.StackSpan).Select(i => i.C).Order().ToArray());
        await Round12SwitchGuardBorrowTests.AssertRoslynIdsAsync("stack-allocation-id-collision", source, "VIB003");
        SelfRefCycleParity.AssertSelfIds("stack-allocation-id-collision", source, "VIB003");
    }
}

public sealed class Round12SelfRefCycleControlTests
{
    [Theory]
    [MemberData(nameof(Round12RefCycleTests.ControlRows), MemberType = typeof(Round12RefCycleTests))]
    public void SelfControlRow_HasStage0Ids(string shape, string source, string ids) =>
        SelfRefCycleParity.AssertSelfIds(shape, source,
            shape == Round12RefCycleTests.OpenGenericIdentityRow ? "VIB003" : ids,
            // vib-self's own rejection of that row is at `r2.V = 5;`.
            shape == Round12RefCycleTests.OpenGenericIdentityRow ? [9] : Round12RefCycleTests.ControlVib003Lines(shape));

    [Fact]
    public async Task UnwrapMutSiblingFields_PinKnownIntrinsicPathDifference()
    {
        const string shape = "known: intrinsic payload paths are projection-relative on self; Stage-0 treats intrinsic results as prefixes (pre-existing, sound)";
        const string source = """
            Option<Pair> o = Some(new Pair(1, 2));
            ref Pair r = ref o.UnwrapMut();
            ref readonly int left = ref r.Left;
            r.Right = 5;
            WriteLine(left);
            public struct Pair(int l, int r) { public int Left = l; public int Right = r; }
            """;
        await Round12SwitchGuardBorrowTests.AssertRoslynIdsAsync(shape, source, "VIB003", 4);
        SelfRefCycleParity.AssertSelfIds(shape, source, "", expectedStdout: "1\n");
    }

    [Fact]
    public void FirstRejectionOfSharedMoveOperandResweepsEarlierBlocks()
    {
        // Checker-only: ordinary source lowering gives each syntactic move its own operand ID.
        var ast = new AstArena(1);
        ast.Funcs.Push(new FuncDecl { Flags = DeclFlags.Static, ParamCount = 1 });
        var tokens = new TokenArena(3);
        for (int i = 0; i < 3; i++) tokens.Tokens.Push(new Token(TokKind.Ident, 0, i, 1, -1, 0));
        var names = new Interner(1);
        var types = new TypeTable(32);
        int vec = types.MakeVec(TypeIds.I32);
        int span = types.MakeSpan(TypeIds.I32, isReadOnly: false);
        var mir = new MirModuleArena(8);
        mir.ParamSigs.Push(new MirParamSig(-1, vec, PassMode.ByValue, 0));
        mir.FuncInstances.Push(new FuncInstance(0, -1, 0, 0, 0, 1, TypeIds.Void, 0, -1));
        const int v = 0, s = 1, d = 2, r = 3;
        mir.Locals.Push(new MirLocal(-1, vec, PassMode.ByValue, MirLocalFlags.IsParam, 0));
        mir.Locals.Push(new MirLocal(-1, span, PassMode.ByValue, 0, 0));
        mir.Locals.Push(new MirLocal(-1, span, PassMode.ByValue, 0, 0));
        mir.Locals.Push(new MirLocal(-1, span, PassMode.ByValue, MirLocalFlags.IsRefLocal, 0));
        int owner = mir.AddPlaceLocal(v, vec);
        int source = mir.AddPlaceLocal(s, span);
        int dest = mir.AddPlaceLocal(d, span);
        int move = mir.AddOperand(new MirOperand(MirOpKinds.CopyOrMove, source, 0, span, 2));
        int replacement = mir.AddOperand(new MirOperand(MirOpKinds.ZeroDefault, -1, 0, vec, 0));
        int condition = mir.AddOperand(new MirOperand(MirOpKinds.BoolConst, -1, 1, TypeIds.Bool, 0));
        int receiver = mir.PushIdList([owner]);
        var moveSpan = new MirInst(MirOp.AssignUse, dest, -1, 0, span, move, 0, 0, 0, 2);
        var ret = new MirTerm(MirTermKind.Return, -1, -1, 0, 0, 0, 0, 0);

        // B0 branches to B2 or B4. Sweep 1 reaches B1 and B3 after their turns.
        AddBlock(new MirTerm(MirTermKind.Branch, condition, 2, 4, 0, 0, 0, 0),
            new MirInst(MirOp.Intrinsic, source, -1, 0, span, (int)MirIntrinsic.VecAsSpan, 0, 0, (1 << 20) | receiver, 0));
        // B1 sees the owner loan only after B2 is revisited with the shared move rejected.
        AddBlock(ret, new MirInst(MirOp.AssignUse, owner, -1, 0, vec, replacement, 0, 0, 0, 1), KeepAlive(s));
        AddBlock(new MirTerm(MirTermKind.Goto, 1, 0, 0, 0, 0, 0, 0), moveSpan);
        // Sweep 2 first rejects the move in B3, which returns without joining any new loans.
        AddBlock(ret, moveSpan, KeepAlive(r));
        AddBlock(new MirTerm(MirTermKind.Goto, 3, 0, 0, 0, 0, 0, 0),
            new MirInst(MirOp.BindRef, -1, r, 0, span, r, source, 0, 0, 0));

        var function = new MirFunc(0, 0, mir.Locals.Count, 0, mir.Blocks.Count, 0, 0);
        var diagnostics = new DiagnosticBag(2);
        OwnershipChecker.CheckFunction(in function, in ast, in tokens, in names, in types, in mir, ref diagnostics);
        Assert.Equal([(VibCodes.ConflictActiveBorrow, 1), (VibCodes.ConflictActiveBorrow, 2)],
            diagnostics.Items.AsReadOnlySpan().ToArray().Select(diagnostic => (diagnostic.Code, diagnostic.ByteOffset)).ToArray());

        static MirInst KeepAlive(int carrier) => new(MirOp.KeepBorrowAlive, -1, -1, 0, TypeIds.Void, carrier, 0, 0, 0, 0);

        void AddBlock(MirTerm term, params MirInst[] instructions)
        {
            mir.Blocks.Push(new MirBlock(mir.Insts.Count, instructions.Length, term));
            mir.Insts.Extend(instructions);
        }
    }

    [Fact]
    public void RejectedSpanMoveRetainsOwnerLoanIntoSuccessor()
    {
        // Source analogue of the shared-operand MIR witness. Each source move has its own operand ID.
        // At the owner write the borrow has ended and the move result is discarded; only s can still hold the loan on v.
        const string source = """
            Run(true, true);
            static void Run(bool first, bool inspect)
            {
                Vec<int> v = [1];
                Span<int> s = v.AsSpan();
                if (first)
                {
                    Span<int> moved = s;
                    WriteLine(moved.Length);
                    return;
                }
                ref readonly int r = ref s[0];
                _ = s;
                WriteLine(r);
                if (inspect)
                {
                    v = [9];
                    WriteLine(s.Length);
                }
            }
            """;
        SelfRefCycleParity.AssertSelfIds("fp-rejected-span-move-retains-loan", source, "VIB003", [13, 17]);
    }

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

    // B: a field of UnwrapMut().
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

    // C: a ref-returning static call as the target, no control flow.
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

    // D1: an element store through a ref-returning call temp. The receiver reservation and the element reference are two-phase,
    // so the re-point of `ro` is accepted where it happens and only the store can reject it. The int store frees nothing, so
    // the rejection is the conflict itself (a live shared borrow of `v[0]` against a mutable store through `v`).
    private const string WitnessD1 = """
        Run();
        static void Run()
        {
            int a = 0;
            Vec<int> v = [10, 20];
            ref readonly int ro = ref a;
            ref Vec<int> r2 = ref ChooseV(ref v, in ro);
            Same(ref r2)[0] = (ro = ref r2[0]) + 1;
            WriteLine(ro);
        }
        [return: LifetimeOf("s", "r")]
        static ref Vec<int> ChooseV(ref Vec<int> s, in int r) => ref s;
        static ref Vec<int> Same(ref Vec<int> s) => ref s;
        """;

    // D2: a push through a ref-returning call temp. `v` holds exactly two elements, so the push reallocates and frees the
    // buffer `ro` points into: a use-after-free if it were accepted.
    private const string WitnessD2 = """
        Run();
        static void Run()
        {
            int a = 0;
            Vec<int> v = [10, 20];
            ref readonly int ro = ref a;
            ref Vec<int> r2 = ref ChooseV(ref v, in ro);
            Same(ref r2).Push((ro = ref r2[0]) + 1);
            WriteLine(ro);
        }
        [return: LifetimeOf("s", "r")]
        static ref Vec<int> ChooseV(ref Vec<int> s, in int r) => ref s;
        static ref Vec<int> Same(ref Vec<int> s) => ref s;
        """;

    // E1: an element store through a named ref local, with no call temp. The local dies before the right-hand side, so its
    // two-phase reservation is all that stands between `ro` and the receiver. As in D1 the rejection is the conflict itself.
    private const string WitnessE1 = """
        Run();
        static void Run()
        {
            int a = 0;
            Vec<int> v = [10, 20];
            ref readonly int ro = ref a;
            ref Vec<int> r2 = ref ChooseV(ref v, in ro);
            r2[0] = (ro = ref v[0]) + 1;
            WriteLine(ro);
        }
        [return: LifetimeOf("s", "r")]
        static ref Vec<int> ChooseV(ref Vec<int> s, in int r) => ref s;
        """;

    // E2: a push through a named ref local. As in D2 the push reallocates the buffer `ro` points into.
    private const string WitnessE2 = """
        Run();
        static void Run()
        {
            int a = 0;
            Vec<int> v = [10, 20];
            ref readonly int ro = ref a;
            ref Vec<int> r2 = ref ChooseV(ref v, in ro);
            r2.Push((ro = ref v[0]) + 1);
            WriteLine(ro);
        }
        [return: LifetimeOf("s", "r")]
        static ref Vec<int> ChooseV(ref Vec<int> s, in int r) => ref s;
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
    public Task NamedRefElementStoreWithDeadRhsRepoint_AcceptsWithNativeParity() =>
        Round12RuleWitness.AcceptAsync(WitnessE1.Replace("WriteLine(ro);", "WriteLine(v[0]);", StringComparison.Ordinal), "11\n");

    [Fact]
    public Task NamedRefPushWithRhsRepoint_SelfRejectsExactlyVib003() => AssertSelfRejectsAsync("e2-named-ref-push-rhs-repoint", WitnessE2);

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
