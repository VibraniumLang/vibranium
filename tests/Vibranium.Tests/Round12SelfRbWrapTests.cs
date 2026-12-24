using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Vibranium.Self;
using Xunit;

namespace Vibranium.Tests;

// Self-hosted diagnostics for wrapper holds (N90), guard borrows (N91) and out reservations (N116).
public sealed class Round12SelfRbWrapTests
{
    // N143: self keeps the old Vec buffer alive here but doesn't hold the wrapper through the returned view.
    // The twin also checks that reading through the view still returns the old buffer's first element.
    private const string RoSliceReinit = "r3-vec-roslice-ret-view-call-reinit";

    // Rows whose vib-self ID set differs from Stage-0's (Round12RbWrapTests.RejectRows are exactly VIB003; ControlRows carry
    // their own set). a116-l01 has no override: both frontends report {VIB002}.
    // - a91-t04: Stage-0 reports {VIB003}. Self reports VIB003 and also VIB005: the arm `var z` binds the whole OptionRef scrutinee,
    //   and vib-self rebuilds an owning Option from the borrowed payload binding (EmitWholeUnionArmTest), which moves a non-Copy
    //   payload out of a borrowed place. Fixing that changes the whole-union arm lowering, not one line, so it stays known.
    // - a91-k34 (control): Stage-0 accepts all three by-value rebinding statements. Self has a false reject, VIB003, that
    //   predates this change (no switch guard is involved, so N91 does not touch it).
    // - a116-q3-01 (control): Stage-0 reports {VIB002,VIB003}; self defers sibling preparation overlaps to the pairwise
    //   call check and rejects with {VIB002}. Changing that deferral for all `out` pairs would also change straight-line calls.
    // - a116-x03 (control): Stage-0 reports {VIB000,VIB003,VIB006}. Self reports only VIB000, a subset cut on the row.
    // - RoSliceReinit (N143): Stage-0 reports VIB003. Self accepts because its receiver window ends before ReadOnlySlice,
    //   and the returned view refers to the moved buffer.
    // - a90-c10 (N143): Stage-0 accepts ref readonly payload locals; self cuts them and reports VIB007 on the temporary.
    // - a90-q1-05 (N143): the payload AsRef is cut, and the later by-value use sees an already moved wrapper.
    // - a90-q1-07 (N143): the payload AsRef is cut, and the later ref argument sees an already moved wrapper.
    // - a90-q2-04 (N143): explicit in on the payload is cut, and passing the moved wrapper by ref still gives VIB001.
    // - a90-q2-06 (N143): the payload AsRef is cut, and the last direct ref of the moved wrapper gives VIB001 only
    //   besides the cut, not Stage-0's additional VIB002.
    private static readonly (string Shape, string Ids)[] Overrides =
    [
        ("a91-t04-optref-var-arm", "VIB003,VIB005"),
        ("a91-k34-L7-operand-then-rebind", "VIB003"),
        ("a116-q3-01-outvar-out-tail-cond", "VIB002"),
        ("a116-x03-linear-cond-assign", "VIB000"),
        (RoSliceReinit, ""),
        ("a90-c10-ref-readonly-local-read", "VIB000,VIB007"),
        ("a90-q1-05-asref-move", "VIB000,VIB001"),
        ("a90-q1-07-asref-ref", "VIB000,VIB001"),
        ("a90-q2-04-noncopy-last-inarg-ref", "VIB000,VIB001"),
        ("a90-q2-06-noncopy-last-asref-ref", "VIB000,VIB001"),
    ];

    // N143: self cuts explicit `in` payload arguments, payload setter/compound destinations, and payload
    // `AsRef` receivers. These rows pin VIB000; none is accepted.
    // Reject rows first, then control rows.
    private static readonly string[] CutRows =
    [
        "a90-f03-subfield-in-arg-plain", "a90-f04-subfield-in-arg-cond", "a90-f13-subfield-err-in",
        "a90-f15-subfield-scalar-in", "a90-n01-in-arg-plain", "a90-n02-in-arg-cond",
        "a90-n03-writeonly-indexer-setter-in-cond", "a90-n04-subfield-in-indexer-setter", "a90-ns02-vib-in-arg-cond",
        "a90-ns04-vib-ctor-in-cond", "a90-ns05-vib-class-ctor-in-cond", "a90-ns07-vib-ro-prop-setter-cond",
        "a90-ns08-vib-ro-idx-setter-cond", "a90-ns09-vib-writeonly-idx-setter-in-cond", "a90-p01-ro-prop-setter-rhs",
        "a90-p02-ro-prop-setter-rhs-cond", "a90-p03-ro-indexer-setter-idx", "a90-p04-ro-indexer-setter-rhs",
        "a90-p05-ro-indexer-setter-rhs-cond", "a90-p06-ro-indexer-setter-idx-cond", "a90-p07-ro-indexer-setter-double-branch-rhs",
        "a90-p08-subfield-ro-prop-setter-cond", "a90-v04-chain-static-in-refret-read", "a90-v08-asref-arg-before-set",
        "a90-v09-asref-subfield-arg-before-set", "a90-v10-asref-cond-arg", "a90-k03-noncopy-in-arg-out-reinit",
        "a90-k06-noncopy-subfield-in-arg", "a90-k09-noncopy-ro-prop-setter", "a90-k10-noncopy-ro-prop-setter-cond",
        "a90-k11-noncopy-ro-indexer-setter", "a90-k13-noncopy-asref-arg-before-set", "p03-n90-idx-in-compound-noncopy",
        "p04b-n90-idx-in-compound-noncopy-cond", "p04d-n90-idx-in-compound-noncopy-subfield", "p04e-n90-idx-in-compound-noncopy-ok",
        "p04f-n90-idx-in-compound-noncopy-err", "p04g-n90-idx-in-compound-noncopy-branch-idx", "p04h-n90-idx-in-compound-noncopy-vec",
        "p05-n90-idx-in-compound-copy", "p36-n90-idx-in-compound-copy-branch-idx", "p46c-n90-idx-in-compound-noncopy-plain-assign-in-lambda-free-rhs",
        "p54-n90-idx-in-compound-sub-noncopy", "r3-p21-double-branch-in-arg-compound", "r3-p21-double-branch-plain-setter",
        "a90-c03-later-args-read", "a90-c05-in-arg-dest-same", "a90-c13-noncopy-in-arg-then-reassign",
        "a90-c24-ro-prop-setter-ok-ctrl", "a90-c26-compound-ro-prop-ctrl", "a90-c27-noncopy-compound-idx-cond-ctrl",
        "a90-c28-noncopy-prop-setter-then-reassign", "a90-c29-noncopy-prop-setter-cond-then-reassign", "a90-c30-noncopy-indexer-setter-cond-then-reassign",
        "a90-c33-noncopy-asref-then-reassign", "a90-c34-noncopy-compound-prop-cond-ctrl", "a90-c36-ns-vib-ctor-in-ctrl",
        "r3-35-nested-branch-some", "r3-36-nested-branch-ok", "r3-37-nested-branch-err",
        "r3-38-nested-branch-some", "p55-n90-idx-in-compound-noncopy-ctrl-then-reassign", "r-idx-arg-cmp-copy-out",
        "r-idx-arg-inc-branch-nc-out", "r-idx-rhs-branch-nc-out", "r-implicit-arg-cmp-copy-out",
        "r-implicit-arg-inc-copy-out", "r-implicit-rhs-branch-nc-out", "r-prop-rhs-branch-nc-out",
        "r-prop-rhs-copy-out", "r-subfield-rhs-branch-nc", "z-in-arg-inc-release",
        "a90-l03-in-then-ref", "a90-l04-in-then-out", "a90-l08-subfield-in-then-ref",
        "a90-l11-asref-ref-last", "a90-q2-05-noncopy-last-asref-out", "a90-q2-03-noncopy-last-inarg-out",
    ];

    private static string SelfIds(string shape, string stage0Ids)
    {
        if (Array.IndexOf(CutRows, shape) >= 0) return "VIB000";
        foreach ((string overrideShape, string overrideIds) in Overrides)
        {
            if (overrideShape == shape) return overrideIds;
        }
        return stage0Ids;
    }

    public static IEnumerable<object[]> SelfRejectRows()
    {
        foreach (object[] row in Round12RbWrapTests.RejectRows())
        {
            string shape = (string)row[0];
            yield return [shape, row[1], SelfIds(shape, "VIB003")];
        }

        // Self-only N90 rows. Stage-0 pins for implicit `in` and the class field wrapper
        // follow in a separate Stage-0 test PR.
        yield return ["self-n90-implicit-in-arg", """
            Some<P> s = Some(new P(1));
            WriteLine(F(s.Value, Set(ref s)));
            static int F(in P p, int d) => p.X + d;
            static int Set(ref Some<P> x) { x = Some(new P(40)); return 5; }
            public readonly struct P(int x) { public readonly int X = x; }
            """, "VIB003"];
        yield return ["self-n90-implicit-in-last-ref", """
            Some<P> s = Some(new P(1));
            WriteLine(G(s.Value, ref s));
            static int G(in P p, ref Some<P> x) { x = Some(new P(40)); return p.X; }
            public readonly struct P(int x) { public readonly int X = x; }
            """, "VIB002"];
        yield return ["self-n90-implicit-in-setter-index", """
            var sink = new Sink();
            var s = Some(new Pt(1));
            sink[s.Value, Set(ref s)] = 10;
            static int Set(ref Some<Pt> s) { s = Some(new Pt(5)); return 0; }
            public struct Pt(int x) { public int X = x; }
            public sealed class Sink { public int Last; [Mut] public int this[in Pt p, int y] { set { Last = p.X + y + value; } } }
            """, "VIB003"];
        yield return ["self-n90-implicit-in-compound-index", """
            var sink = new Sink();
            var s = Some(new Pt(1));
            sink[s.Value] += Set(ref s);
            static int Set(ref Some<Pt> s) { s = Some(new Pt(5)); return 10; }
            public struct Pt(int x) { public int X = x; }
            public struct Sink { public readonly int this[in Pt p] { get => p.X; set { WriteLine(p.X * 100 + value); } } }
            """, "VIB003"];
        yield return ["self-n90-class-field-wrapper", """
            var box = new Box(Some(new P(1)));
            WriteLine(box.W.Value.Plus(Set(ref box.W)));
            static int Set(ref Some<P> x) { x = Some(new P(40)); return 5; }
            public readonly struct P(int x) { public readonly int X = x; public int Plus(int d) => X + d; }
            public sealed class Box(Some<P> w) { public Some<P> W = w; }
            """, "VIB003"];
        yield return ["self-n90-final-move-of-copy-wrapper-owner", """
            var o = new Owner(7);
            WriteLine(Read(o.S.Value, o));
            static int Read(in int n, Owner consumed) => n;
            public struct Owner(int n) { public Some<int> S = Some(n); public Vec<int> Pad = [1]; }
            """, "VIB003"];
        yield return ["self-n90-unchecked-payload-in-arg", """
            var s = Some(1);
            WriteLine(F(unchecked(s.Value), Set(ref s)));
            static int F(in int n, int d) => n + d;
            static int Set(ref Some<int> s) { s = Some(2); return 0; }
            """, "VIB003"];
        yield return ["self-n90-unchecked-wrapper-in-arg", """
            var s = Some(1);
            WriteLine(F(unchecked(s).Value, Set(ref s)));
            static int F(in int n, int d) => n + d;
            static int Set(ref Some<int> s) { s = Some(2); return 0; }
            """, "VIB003"];
        yield return ["self-n90-unchecked-wrapper-field-owner", """
            var h = new H(Some(1));
            WriteLine(F(unchecked(h).W.Value, Set(ref h)));
            static int F(in int n, int d) => n + d;
            static int Set(ref H h) { h = new H(Some(2)); return 0; }
            public struct H(Some<int> w) { public Some<int> W = w; }
            """, "VIB003"];
        // Stage-0 holds the source of the readonly ref return, not a copy of h.
        yield return ["self-n90-unchecked-wrapper-ref-method-owner", """
            var h = new H(Some(1));
            WriteLine(F(unchecked(h).GetW().Value, Set(ref h)));
            static int F(in int n, int d) => n + d;
            static int Set(ref H h) { h = new H(Some(2)); return 0; }
            public struct H(Some<int> w)
            {
                public Some<int> W = w;
                [global::System.Diagnostics.CodeAnalysis.UnscopedRef]
                [return: LifetimeOf("this")]
                public readonly ref readonly Some<int> GetW() => ref W;
            }
            """, "VIB003"];
        yield return ["self-n90-unchecked-indexed-wrapper", """
            Vec<Some<int>> v = [Some(1)];
            WriteLine(F(unchecked(v[0]).Value, Set(ref v)));
            static int F(in int n, int d) => n + d;
            static int Set(ref Vec<Some<int>> v) { v[0] = Some(2); return 0; }
            """, "VIB003"];
        yield return ["self-n90-nested-hold-in-wrapper-index", """
            Vec<Some<P>> v = [Some<P>(new P(1))];
            var t = Some(0);
            WriteLine(v[Idx(t.Value)].Value.Plus(Set(ref v)));
            static int Idx(in int i) => 0;
            static int Set(ref Vec<Some<P>> v) { v[0] = Some<P>(new P(40)); return 5; }
            public struct P(int x) { public int X = x; public readonly int Plus(int d) => X + d; }
            """, "VIB003"];

        // N143: held-move write after a pre-moved receiver: extra VIB003 (Stage-0: VIB001 only).
        yield return ["self-n90-premoved-receiver-direct-out", """
            var s=Some(new Leaf(new Box(6)));
            Use(s);
            WriteLine(s.Value.R(out s));
            static void Use(Some<Leaf> x) { }
            public struct Leaf(Box b){public Box B=b; public readonly int R(out Some<Leaf> target){target=Some(new Leaf(new Box(8)));return B.X;}}
            public sealed class Box(int x){public int X=x;}
            """, "VIB001,VIB003"];
    }

    [Theory]
    [MemberData(nameof(SelfRejectRows))]
    public void SelfRejectRow_HasExpectedIds(string shape, string source, string ids) =>
        SelfRefCycleParity.AssertSelfIds(shape, source, ids,
            expectedStdout: shape == RoSliceReinit ? "10\n" : null);

    // N143: ASan and LSan show that the view still reads live memory and that the old buffer is freed once.
    [Fact]
    public Task SelfReadOnlySliceReinit_IsMemorySafeNatively() => SelfOutLeakParity.Accept(RoSliceReinit,
        (string)Round12RbWrapTests.RejectRows().Single(row => (string)row[0] == RoSliceReinit)[1], "10\n", 0, "");

    public static IEnumerable<object[]> SelfControlRows()
    {
        foreach (object[] row in Round12RbWrapTests.ControlRows())
        {
            string shape = (string)row[0];
            yield return [shape, row[1], SelfIds(shape, (string)row[2])];
        }
    }

    [Theory]
    [MemberData(nameof(SelfControlRows))]
    public void SelfControlRow_HasExpectedIds(string shape, string source, string ids) =>
        SelfRefCycleParity.AssertSelfIds(shape, source, ids);

    // Self-only rows (the Stage-0 pins are deferred to a Stage-0 test PR): valid programs that must stay accepted.
    // N116 stops recording an out reservation as a two-phase one, so none of these may become a false reject:
    // - an out target reached through a ref local, used afterwards through that ref local;
    // - an out target and a later by-value argument that are disjoint fields of one struct;
    // - an earlier by-value read of the out target, which is evaluated before the out borrow begins (the order is what matters).
    // N91 only covers the guard: after it ends, the arm body may rebind the scrutinee parameter again.
    public static IEnumerable<object[]> SelfAcceptedRows()
    {
        // N90: disjoint moves, shared reads under a hold, and conditional value receivers stay accepted.
        yield return ["self-n90-final-move-of-disjoint-owner", """
            var o = new Owner(7);
            var other = new Owner(9);
            WriteLine(Read(o.S.Value, other));
            static int Read(in int n, Owner consumed) => n;
            public struct Owner(int n) { public Some<int> S = Some(n); public Vec<int> Pad = [1]; }
            """];
        yield return ["self-n90-implicit-in-read", """
            Some<P> s = Some(new P(1));
            WriteLine(F(s.Value, s.Value.X));
            static int F(in P p, int d) => p.X + d;
            public readonly struct P(int x) { public readonly int X = x; }
            """];
        yield return ["self-n90-cond-payload-receiver", """
            WriteLine(Run(true));
            static int Run(bool c)
            {
                Some<P> a = Some(new P(1));
                Some<P> b = Some(new P(2));
                return (c ? a.Value : b.Value).Plus(Set(ref b));
            }
            static int Set(ref Some<P> x) { x = Some(new P(40)); return 5; }
            public readonly struct P(int x) { public readonly int X = x; public int Plus(int d) => X + d; }
            """];
        yield return ["self-n116-out-field-through-ref-local", """
            S s = new S();
            ref S rs = ref s;
            WriteLine(F(out rs.X, 1));
            WriteLine(rs.X);
            static int F(out int a, int b) { a = 5; return a + b; }
            public struct S { public int X; }
            """];
        yield return ["self-n116-out-field-disjoint-later-field", """
            S s = new S();
            WriteLine(F(out s.X, s.Y));
            WriteLine(s.X);
            static int F(out int a, int b) { a = 5; return a + b; }
            public struct S { public int X; public int Y; }
            """];
        yield return ["self-n116-read-then-out-same-local", """
            int y = 3;
            WriteLine(F(y, out y));
            WriteLine(y);
            static int F(int a, out int b) { b = a + 4; return a; }
            """];
        foreach ((string shape, string guarded, string fallback, string guardResult) in new[]
        {
            ("self-n91-rebind-in-arm-body-after-guard", "1", "Take(m = n)", "false"),
            ("self-n91-rebind-in-selected-arm-after-guard", "Take(m = n)", "1", "true"),
        })
        {
            yield return [shape, $$"""
                Option<Box> x = Some(new Box(1));
                Option<Box> y = None;
                WriteLine(G(x.AsRef(), y.AsRef()));
                static int G(OptionRef<Box> m, OptionRef<Box> n) => m switch { Some<Box> when Re() => {{guarded}}, _ => {{fallback}} };
                static bool Re() => {{guardResult}};
                static int Take(OptionRef<Box> z) => z.IsSome ? 5 : 3;
                public sealed class Box(int v) { public int V = v; }
                """];
        }
    }

    [Theory]
    [MemberData(nameof(SelfAcceptedRows))]
    public void SelfAcceptsValidRow(string shape, string source) =>
        SelfRefCycleParity.AssertSelfIds(shape, source, "");

    private const string GenericReceiver = """
        WriteLine(G(Some(new P(1)), 0));
        static int G<T>(Some<P> s, T x) => s.Value.Plus(Set(ref s));
        static int Set(ref Some<P> s) { s = Some(new P(40)); return 5; }
        public readonly struct P(int x) { public readonly int X = x; public int Plus(int d) => X + d; }
        """;

    // The same hold when the method returns by reference, which replays through a separate caller.
    private const string GenericRefReceiver = """
        WriteLine(G(Some(new P(1)), 0));
        static int G<T>(Some<P> s, T x) => Read(in s.Value.Pick(Set(ref s)));
        static int Read(in int n) => n;
        static int Set(ref Some<P> s) { s = Some(new P(40)); return 5; }
        public readonly struct P(int x)
        {
            public readonly int X = x;
            [System.Diagnostics.CodeAnalysis.UnscopedRef] public ref readonly int Pick(int d) => ref X;
        }
        """;

    [Theory]
    [InlineData(GenericReceiver)]
    [InlineData(GenericRefReceiver)]
    public Task GenericWrapperReceiverBorrow_RejectsOnAllFrontends(string program) =>
        Round12RuleWitness.RejectAsync(program, "VIB003", exact: true, requireNoWarnings: true);

    [Theory]
    [InlineData(GenericReceiver)]
    [InlineData(GenericRefReceiver)]
    public void ClosedGenericReplayHoldsWrapperReceiverThroughSet(string program)
    {
        byte[] source = Encoding.UTF8.GetBytes(program);
        SelfRefCycleParity.Lower(source, out var tokens, out var ast, out var names, out var types, out var mir);

        int g = names.Intern("G"u8);
        var closed = Assert.Single(mir.Funcs.AsReadOnlySpan().ToArray(), fn =>
        {
            var instance = mir.FuncInstances[fn.FuncInstId];
            return ast.Funcs[instance.FuncDeclId].NameId == g && instance.MethodTypeArgCount == 1 &&
                mir.MethodTypeArgs[instance.MethodTypeArgStart] == TypeIds.I32;
        });
        var diagnostics = new DiagnosticBag(1);
        OwnershipChecker.CheckFunction(in closed, in ast, in tokens, in names, in types, in mir, ref diagnostics);
        var conflict = Assert.Single(diagnostics.Items.AsReadOnlySpan().ToArray());
        Assert.Equal(VibCodes.ConflictActiveBorrow, conflict.Code);
        Assert.Equal(source.AsSpan().IndexOf("ref s"u8), conflict.ByteOffset);
    }

    [Theory]
    [InlineData("if (unchecked(o) is Some<Box>(var b)) WriteLine(b.V);")]
    [InlineData("switch (unchecked(o)) { case Some<Box>(var b): WriteLine(b.V); break; }")]
    public Task UncheckedUnionScrutineeDoesNotMoveOwner(string match) => Round12RuleWitness.AcceptAsync($$"""
        Option<Box> o = Some(new Box(7));
        {{match}}
        WriteLine(o.IsSome);
        public sealed class Box(int v) { public int V = v; }
        """, "7\nTrue\n");

    [Fact]
    public Task UncheckedSpanForeachBorrowsOriginalStorage() => Round12RuleWitness.AcceptAsync("""
        Span<int> s = [1, 2];
        foreach (ref int x in unchecked(s)) x += 1;
        WriteLine(s[0]);
        """, "2\n");

    [Fact]
    public Task UncheckedGuardedSwitchAcceptsIndexedPlace() => Round12RuleWitness.AcceptAsync("""
        Vec<Option<int>> v = [Some(7)];
        int limit = 5;
        switch (unchecked(v[0]))
        {
            case Some<int>(var n) when n > limit: WriteLine(n); break;
            default: WriteLine(0); break;
        }
        WriteLine(v.Count);
        """, "7\n1\n");

    [Fact]
    public Task UncheckedThisFieldAssignsOriginalStorage() => Round12RuleWitness.AcceptAsync("""
        WriteLine(new Holder(7).F);
        public struct Holder
        {
            public int F;
            public Holder(int value) { unchecked(this).F = value; }
        }
        """, "7\n");

    [Fact]
    public void SelfAcceptsUncheckedWrapperIndex_EvaluatesIndexOnce() =>
        SelfRefCycleParity.AssertSelfIds("self-n90-unchecked-wrapper-index-once", """
            Vec<Some<int>> v = [Some(7)];
            var other = Some(0);
            int calls = 0;
            WriteLine(F(unchecked(unchecked(v)[Tick(ref calls) + (int.MaxValue + 1 - int.MinValue)]).Value, Set(ref other)));
            WriteLine(calls);
            static int F(in int n, int d) => n + d;
            static int Tick(ref int calls) { calls += 1; return 0; }
            static int Set(ref Some<int> s) { s = Some(2); return 0; }
            """, "", expectedStdout: "7\n1\n");

    [Fact]
    public void SelfAcceptsUncheckedWrapperRefMethod_WithDisjointWrite() =>
        SelfRefCycleParity.AssertSelfIds("self-n90-unchecked-wrapper-ref-method-disjoint-write", """
            var h = new H(Some(1));
            var other = new H(Some(9));
            WriteLine(F(unchecked(h).GetW().Value, Set(ref other)));
            WriteLine(other.W.Value);
            static int F(in int n, int d) => n + d;
            static int Set(ref H h) { h = new H(Some(2)); return 0; }
            public struct H(Some<int> w)
            {
                public Some<int> W = w;
                [global::System.Diagnostics.CodeAnalysis.UnscopedRef]
                [return: LifetimeOf("this")]
                public readonly ref readonly Some<int> GetW() => ref W;
            }
            """, "", expectedStdout: "1\n2\n");

    [Theory]
    [InlineData("self-assignment-snapshot-unassigned-target", "", "VIB001,VIB003")]
    [InlineData("self-assignment-snapshot-initialized-target", " = 0", "VIB003")]
    public void SelfAssignmentSnapshot_HasExpectedIds(string shape, string initializer, string ids) =>
        SelfRefCycleParity.AssertSelfIds(shape, $$"""
            WriteLine(Run(true));
            WriteLine(Run(false));
            static int Run(bool chooseX)
            {
                int x{{initializer}};
                int other = 0;
                ref int dest = ref other;
                if (chooseX) { x = 3; dest = ref x; }
                dest = Touch(ref x) + 1;
                return 0;
            }
            static int Touch(ref int p) { p = 5; return 7; }
            """, ids);

    [Theory]
    [InlineData("self-n116-out-deep-sibling", "Y", "")]
    [InlineData("self-n116-out-deep-same-leaf", "X", "VIB003")]
    public void SelfDeepOutRead_HasExpectedIds(string shape, string readField, string ids) =>
        SelfRefCycleParity.AssertSelfIds(shape, $$"""
            Root r = new Root();
            r.M.L.Y = 7;
            WriteLine(F(out r.M.L.X, r.M.L.{{readField}}));
            static int F(out int a, int b) { a = 5; return b; }
            public struct Root { public Mid M; }
            public struct Mid { public Leaf L; }
            public struct Leaf { public int X; public int Y; }
            """, ids);

    // A stale override (a renamed row, or one that now equals Stage-0's set) fails here instead of silently going unused.
    [Fact]
    public void SelfOverridesAreExact()
    {
        var stage0 = new Dictionary<string, string>();
        foreach (object[] row in Round12RbWrapTests.RejectRows())
        {
            stage0[(string)row[0]] = "VIB003";
        }
        foreach (object[] row in Round12RbWrapTests.ControlRows())
        {
            stage0[(string)row[0]] = (string)row[2];
        }
        foreach ((string shape, string ids) in Overrides)
        {
            Assert.True(stage0.TryGetValue(shape, out string? stage0Ids), $"{shape}: override names no RejectRows or ControlRows row");
            Assert.NotEqual(stage0Ids, ids);
        }
        foreach (string shape in CutRows)
        {
            Assert.True(stage0.TryGetValue(shape, out string? stage0Ids), $"{shape}: cut names no RejectRows or ControlRows row");
            Assert.NotEqual("VIB000", stage0Ids);
            Assert.DoesNotContain(Overrides, o => o.Shape == shape);
        }
    }

    // Pin the branching-tail divergence without changing the straight-line pair's parity.
    [Fact]
    public void OutPairRows_HaveExpectedFrontendSets()
    {
        var control = new Dictionary<string, string>();
        foreach (object[] row in Round12RbWrapTests.ControlRows())
        {
            control[(string)row[0]] = (string)row[2];
        }
        Assert.Equal("VIB002,VIB003", control["a116-q3-01-outvar-out-tail-cond"]);
        Assert.Equal("VIB002", control["a116-l01-outvar-then-out-same-call"]);
        Assert.Equal("VIB002", SelfIds("a116-q3-01-outvar-out-tail-cond", control["a116-q3-01-outvar-out-tail-cond"]));
        Assert.Equal("VIB002", SelfIds("a116-l01-outvar-then-out-same-call", control["a116-l01-outvar-then-out-same-call"]));
        Assert.DoesNotContain(Overrides, o => o.Shape.StartsWith("a116-l01", StringComparison.Ordinal));
    }
}
