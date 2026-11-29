using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Vibranium.Analyzer;
using Vibranium.Backend.Llvm;
using Vibranium.Cli;
using Vibranium.Frontend.Roslyn;
using Xunit;

namespace Vibranium.Tests;

// N141 (P0 #38), the Roslyn side of the N105 / self-fix-refcycle family. A two-phase reservation (a reserved receiver, an
// assignment-target snapshot or flow capture, a two-phase element reference) holds its receiver's exclusive loans as reserved.
// A shared borrow taken while it is pending (in the right-hand side, a later argument or the index) skips reserved loans, so
// a shared ancestor `ro` (the `in` origin of the receiver's ref) could be re-pointed into the reserved region. At the
// activation LoansInForce suspends every ancestor except for its loans on the resolved carrier, and the new loans of `ro` are
// not on it: the store, push or [Mut] call freed the buffer `ro` points into, and the program read it afterwards.
// Fix: a carrier that takes new loans overlapping a live reservation's reserved loans records ReservedOverlap(reservation),
// and LoansInForce keeps such a carrier's loans in force at that reservation's activation. The reserved side is narrowed by
// the reserved field of a Deref-first reservation, so a re-point to a sibling field stays accepted (fp1, s8).
//
// Rows are checked on Stage-0 and on the Analyzer only. They do NOT run vib-self: this branch has no self-fix-refcycle, so
// vib-self does not yet reject (or accept) all of them. Once PR #4 and this PR have both merged, the rejected rows can move to
// Round12RuleWitness.RejectAsync(source, "VIB003", exact: true) and the sound rows to Round12RuleWitness.AcceptAsync.
//
// Guards that this PR must not move live in other suites and run unchanged: u10, u12, y07, y08, y18 and z28 (a shared ancestor
// re-pointed BEFORE the statement, which a literal exclusivity-tagged port of the self rule would reject) and n05 (a ChooseS
// re-point back) in Round12RefCycleTests; the 101 pinned conservative rows and the 132 use-after-free rows can only gain VIB003.
//
// The rejected witnesses a-e2 are PR #4's texts (Round12SelfRefCycleTests, a7f2fbf) verbatim. d3, e3 and x1-x8 are this PR's
// own cousins; r1 pins that an exclusive (mutable ref) origin was never a hole. fp2 and fp3 are sound programs that Roslyn
// rejects (VIB003) because a borrow it copied through the receiver is not narrowed by field; vib-self accepts them (ruling Q5).
public sealed class Round12N141Tests
{
    private const string V3 = """
        int a = 0;
        Vec<int> v = [10, 20, 30];
        ref readonly int ro = ref a;
        ref Vec<int> r2 = ref ChooseV(ref v, in ro);
        """;

    private const string H2 = """
        int z = 0;
        Vec<int> a0 = [10, 20];
        Vec<int> b0 = [30];
        H h = new H(a0, b0);
        ref readonly int ro = ref z;
        ref H r2 = ref ChooseH(ref h, in ro);
        """;

    private const string ChooseVFn = """
        [return: LifetimeOf("s", "r")]
        static ref Vec<int> ChooseV(ref Vec<int> s, in int r) => ref s;
        """;

    private const string SameFn = "static ref Vec<int> Same(ref Vec<int> s) => ref s;";

    private const string MkFn = "static Vec<int> Mk(int x) { Vec<int> t = [x, x]; return t; }";

    private const string ChooseHFn = """
        [return: LifetimeOf("s", "r")]
        static ref H ChooseH(ref H s, in int r) => ref s;
        """;

    private const string SameHFn = "static ref H SameH(ref H s) => ref s;";

    private const string HType = "public struct H(Vec<int> a, Vec<int> b) { public Vec<int> A = a; public Vec<int> B = b; }";

    private static string Prog(params string[] parts) => string.Join("\n", parts);

    // PR #4 WitnessA, verbatim: control flow after the target makes Stage-0 capture the call itself, so it was already VIB003.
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

    // PR #4 WitnessB, verbatim: a field of UnwrapMut(); the target is a flow capture of (*u).Next, then a snapshot of it.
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

    // PR #4 WitnessC, verbatim: a ref-returning static call as the target, no control flow.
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

    // PR #4 WitnessD1, verbatim: an element store through a ref-returning call temp.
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

    // PR #4 WitnessD2, verbatim: a push through a ref-returning call temp (`v` holds two elements, so the push reallocates).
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

    // PR #4 WitnessE1, verbatim: an element store through a named ref local, with no call temp.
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

    // PR #4 WitnessE2, verbatim: a push through a named ref local.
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

    // Rejected: the shared ancestor is re-pointed into the reserved region while the reservation is pending, and is still live
    // at the activation. Stage-0 and the Analyzer must report exactly VIB003 (one diagnostic ID, at the activation).
    public static IEnumerable<object[]> ReservedWindowRepointRows()
    {
        yield return ["b-unwrapmut-rhs-repoint", WitnessB];
        yield return ["c-refcall-rhs-repoint", WitnessC];
        yield return ["d1-refcall-index-rhs-repoint", WitnessD1];
        yield return ["d2-refcall-push-rhs-repoint", WitnessD2];
        yield return ["e1-named-ref-index-rhs-repoint", WitnessE1];
        yield return ["e2-named-ref-push-rhs-repoint", WitnessE2];
        // d3, e3: the struct-field twins of d1/e1. The store frees the old h.A buffer that `ro` points into. The reserved loans of
        // the snapshot of (*T).A and (*r2).A are already narrowed to h.A, and `ro` holds h.A (e3) or the whole h (d3).
        yield return ["d3-refcall-field-store-rhs-repoint", Prog(H2,
            "SameH(ref r2).A = Mk((ro = ref r2.A[0]) + 1);",
            "WriteLine(ro);",
            ChooseHFn, SameHFn, MkFn, HType)];
        yield return ["e3-named-ref-field-store-rhs-repoint", Prog(H2,
            "r2.A = Mk((ro = ref h.A[0]) + 1);",
            "WriteLine(ro);",
            ChooseHFn, MkFn, HType)];
        yield return ["x1-element-compound-assign", Prog(V3,
            "r2[0] += (ro = ref v[0]) + 1;",
            "WriteLine(ro);",
            ChooseVFn)];
        yield return ["x2-vec-plus-assign", Prog(V3,
            "r2 += (ro = ref v[0]) + 1;",
            "WriteLine(ro);",
            ChooseVFn)];
        yield return ["x3-span-element-store", """
            Vec<int> v = [10, 20];
            Run(v.AsSpan());
            static void Run(Span<int> s)
            {
                int a = 7;
                ref readonly int ro = ref a;
                Span<int> s2 = ChooseS(s, in ro);
                s2[0] = (ro = ref s[0]) + 1;
                WriteLine(ro);
            }
            [return: LifetimeOf("s", "r")]
            static Span<int> ChooseS(Span<int> s, in int r) => s;
            """];
        yield return ["x4-multihop-ref-local-push", Prog(V3,
            "ref Vec<int> r3 = ref r2;",
            "r3.Push((ro = ref v[0]) + 1);",
            "WriteLine(ro);",
            ChooseVFn)];
        yield return ["x5-multihop-refcall-push", Prog(V3,
            "ref Vec<int> r3 = ref Same(ref r2);",
            "r3.Push((ro = ref v[0]) + 1);",
            "WriteLine(ro);",
            ChooseVFn, SameFn)];
        yield return ["x6-mut-method-arg", Prog(H2,
            "r2.SetA(Mk((ro = ref h.A[0]) + 1));",
            "WriteLine(ro);",
            ChooseHFn, MkFn,
            "public struct H(Vec<int> a, Vec<int> b) { public Vec<int> A = a; public Vec<int> B = b; [Mut] public void SetA(Vec<int> x) { A = x; } }")];
        // x7: `ro` holds a through-receiver loan (r2.*.A, which does not overlap B) AND a direct h.B loan, so no copy-path
        // heuristic can tell it from a sound re-point. The direct h.B loan overlaps the reserved h.B.
        yield return ["x7-two-source-in-call", Prog("""
            int z = 0;
            Vec<int> a0 = [10, 20];
            Vec<int> b0 = [30, 40];
            H h = new H(a0, b0);
            ref readonly int ro = ref z;
            ref H r2 = ref ChooseH(ref h, in ro);
            """,
            "r2.B = Mk((ro = ref Pick(in r2.A[0], in h.B[0])) + 1);",
            "WriteLine(ro);",
            "[return: LifetimeOf(\"x\", \"y\")]",
            "static ref readonly int Pick(in int x, in int y) => ref y;",
            ChooseHFn, MkFn, HType)];
        // x8: a `ref` argument followed by a later argument is a two-phase reservation too (the later argument re-points `ro`).
        yield return ["x8-ref-arg-then-later-arg-push", Prog(V3,
            "Grow(ref r2, (ro = ref v[0]) + 1);",
            "WriteLine(ro);",
            "static void Grow(ref Vec<int> x, int y) { x.Push(y); }",
            ChooseVFn)];
    }

    // Rejected before this change as well (a: the call itself is captured; r1: a mutable origin conflicts at the re-point).
    public static IEnumerable<object[]> UnchangedControlRows()
    {
        yield return ["a-refmethod-target-cond-rhs", WitnessA, "VIB003"];
        yield return ["r1-mut-origin-repointed-in-window", Prog("""
            int a = 7;
            Vec<int> v = [10, 20, 30];
            ref int r1 = ref a;
            ref Vec<int> r2 = ref ChooseV(ref v, in r1);
            """,
            "r2.Push((r1 = ref v[0]) + 1);",
            "WriteLine(r1);",
            ChooseVFn), "VIB003"];
    }

    // Sound programs that Roslyn rejects on purpose (ruling Q5). The holder `ro` is re-pointed to a sibling of the reserved
    // field, but the loans it copies through the receiver are whole-owner paths (ComputeLoansForPlaceBorrow narrows only an
    // assignment-target snapshot), and those overlap the reserved field by prefix. vib-self narrows them and accepts both rows.
    // Full inherited-path narrowing in Roslyn is out of scope; if it lands, move these two rows to SoundRows.
    public static IEnumerable<object[]> RoslynConservativeRows()
    {
        // fp2: `ro` borrows the sibling field A through the receiver and keeps the owner `h` it copied. The store frees h.B only.
        yield return ["fp2-sibling-through-receiver", Prog(H2,
            "r2.B = Mk((ro = ref r2.A[0]) + 1);",
            "WriteLine(ro);",
            ChooseHFn, MkFn, HType)];
        // fp3: y08 (Round12RefCycleTests) with the shared-ancestor re-point moved inside the reservation window. The store
        // writes the field V; `ro` borrows the sibling field X's payload, and its copy of `p` overlaps the reserved p.V.
        yield return ["fp3-y08-inside-window", """
            var p0 = new Pair(None, 0);
            var p = new Pair(Some(new Box(new Pair(None, 2))), 1);
            ref readonly Pair ro = ref p0;
            ref Pair r2 = ref ChooseP(ref p, in ro);
            r2.V = (r2.X.AsRef() is Some<Box>(var bx) && (ro = ref bx.P).V == 2) ? 5 : 6;
            WriteLine(ro.V);
            WriteLine(p.V);
            [return: LifetimeOf("s", "r")]
            static ref Pair ChooseP(ref Pair s, in Pair r) => ref s;
            public struct Pair(Option<Box> x, int v) { public Option<Box> X = x; public int V = v; }
            public sealed class Box(Pair p) { public Pair P = p; }
            """];
    }

    // Sound: Stage-0 and the Analyzer accept, and the Stage-0 native binary equals the managed run at -O0 and at -O3 under ASan/LSan.
    public static IEnumerable<object[]> SoundRows()
    {
        // PR #4's read-only right-hand sides (p2-*) and shared-hop rows (mh04, mh05), verbatim: no carrier is re-bound in a window.
        yield return ["s1-p2-same-readonly-rhs", """
            Vec<int> v = [10, 20, 30];
            Same(ref v) = Mk(v.Count);
            WriteLine(v.Count);
            WriteLine(v[0]);
            static ref Vec<int> Same(ref Vec<int> s) => ref s;
            static Vec<int> Mk(int x) { Vec<int> t = [x, x]; return t; }
            """, "2\n3\n"];
        yield return ["s2-p2-unwrapmut-readonly-rhs", """
            Option<Node> b = Some(new Node(1, None));
            b.UnwrapMut().V = b.IsSome ? 7 : 8;
            if (b.AsRef() is Some<Node>(var k)) WriteLine(k.V);
            public sealed class Node(int v, Option<Node> next) { public int V = v; public Option<Node> Next = next; }
            """, "7\n"];
        yield return ["s3-p2-index-readonly-rhs", """
            int a = 5;
            Vec<int> v = [1, 2, 3];
            ref readonly int ro = ref a;
            ref Vec<int> r2 = ref ChooseV(ref v, in ro);
            r2[0] = Mk(v.Count);
            WriteLine(ro);
            WriteLine(v[0]);
            [return: LifetimeOf("s", "r")]
            static ref Vec<int> ChooseV(ref Vec<int> s, in int r) => ref s;
            static int Mk(int x) => x + 100;
            """, "5\n103\n"];
        yield return ["s4a-mh04-refcall-hop-shared-read-before-write", """
            Option<Node> a = None;
            Option<Node> b = Some(new Node(1, Some(new Node(2, None))));
            ref readonly Option<Node> ro = ref a;
            ref Option<Node> r2 = ref Choose(ref b, in ro);
            ref Option<Node> r3 = ref Same(ref r2);
            if (r3.AsRef() is Some<Node>(var k)) ro = ref k.Next;
            WriteLine(ro.IsSome);
            r3 = None;
            WriteLine(b.IsSome);
            [return: LifetimeOf("s", "r")]
            static ref Option<Node> Choose(ref Option<Node> s, in Option<Node> r) => ref s;
            static ref Option<Node> Same(ref Option<Node> s) => ref s;
            public sealed class Node(int v, Option<Node> next) { public int V = v; public Option<Node> Next = next; }
            """, "True\nFalse\n"];
        yield return ["s4b-mh05-mut-origin-passed-in-stays-valid", """
            int a = 7;
            Vec<int> v = [1, 2];
            ref int r1 = ref a;
            ref Vec<int> r2 = ref ChooseV(ref v, in r1);
            r2.Push(3);
            WriteLine(r1);
            WriteLine(v.Count);
            [return: LifetimeOf("s", "r")]
            static ref Vec<int> ChooseV(ref Vec<int> s, in int r) => ref s;
            """, "7\n3\n"];

        // The window re-points that stay sound. `ro` is re-bound inside a reservation window, but never to the reserved region.
        // s5: to an unrelated local. s6: back to the `in` origin. s7: into the region and away again before the activation
        // (the taint dies with the re-bind; Id() reads each re-point at its own call). s8: to the sibling field A of the stored B.
        yield return ["s5-window-repoint-unrelated", """
            int a = 0;
            int k = 3;
            Vec<int> v = [10, 20, 30];
            ref readonly int ro = ref a;
            ref Vec<int> r2 = ref ChooseV(ref v, in ro);
            r2.Push((ro = ref k) + 1);
            WriteLine(ro);
            WriteLine(v.Count);
            WriteLine(v[3]);
            [return: LifetimeOf("s", "r")]
            static ref Vec<int> ChooseV(ref Vec<int> s, in int r) => ref s;
            """, "3\n4\n4\n"];
        yield return ["s6-window-repoint-back-to-origin", Prog(V3,
            "r2.Push((ro = ref a) + 1);",
            "WriteLine(ro);",
            "WriteLine(v.Count);",
            "WriteLine(v[3]);",
            ChooseVFn), "0\n4\n1\n"];
        yield return ["s7-window-repoint-in-then-away", Prog(V3,
            "r2.Push(Id((ro = ref v[0])) + Id((ro = ref a)) + 1);",
            "WriteLine(ro);",
            "WriteLine(v.Count);",
            "WriteLine(v[3]);",
            "static int Id(int x) => x;",
            ChooseVFn), "0\n4\n11\n"];
        yield return ["s8-window-sibling-field-repoint", Prog(H2,
            "r2.B = Mk((ro = ref h.A[0]) + 1);",
            "WriteLine(ro);",
            "WriteLine(h.B[0]);",
            "WriteLine(h.A.Count);",
            ChooseHFn, MkFn, HType), "10\n11\n2\n"];
        // fp1: s8 with a conditional right-hand side. The branching RHS makes the target a flow capture of (*r2).B, whose
        // inherited h loan is NOT narrowed (it is no assignment-target snapshot). The reserved side is narrowed to h.B, so
        // the re-point to h.A is not tainted.
        yield return ["fp1-s8-conditional-rhs", Prog(H2,
            "bool f = true;",
            "r2.B = f ? Mk((ro = ref h.A[0]) + 1) : Mk(0);",
            "WriteLine(ro);",
            "WriteLine(h.B[0]);",
            ChooseHFn, MkFn, HType), "10\n11\n"];

        // PR #4 mg01-mg05 and mh01-mh03, verbatim. mg02-mg05 re-reserve a reserved receiver for a [Mut] getter while the outer
        // reservation stays live for the setter: the inner reservation holds a loan rooted at the outer one, so the recorder
        // must not taint it (the guard on newLoans). mh01-mh03 are hops whose shared loans stay shared.
        yield return ["mg01-struct-mut-getter-property-compound", """
            var p = new Pair(1);
            p.V += 2;
            WriteLine(p.V);
            WriteLine(p.Gets);
            public struct Pair(int v)
            {
                private int _v = v;
                public int Gets;
                public int V { [Mut] get { Gets += 1; return _v; } set { _v = value; } }
            }
            """, "3\n2\n"];
        yield return ["mg02-struct-mut-getter-indexer-compound", """
            var p = new Pair(1);
            p[0] += 3;
            p[2] += 4;
            WriteLine(p[1]);
            WriteLine(p.Gets);
            public struct Pair(int v)
            {
                private int _v = v;
                public int Gets;
                public int this[int i] { [Mut] get { Gets += 1; return _v + i; } set { _v = value; } }
            }
            """, "11\n3\n"];
        yield return ["mg03-struct-mut-getter-increment", """
            var p = new Pair(5);
            p.V++;
            p[0]--;
            WriteLine(p.V);
            WriteLine(p.Gets);
            public struct Pair(int v)
            {
                private int _v = v;
                public int Gets;
                public int V { [Mut] get { Gets += 1; return _v; } set { _v = value; } }
                public int this[int i] { [Mut] get { Gets += 1; return _v + i; } set { _v = value; } }
            }
            """, "5\n3\n"];
        yield return ["mg04-struct-mut-getter-compound-through-ref-local", """
            var p = new Pair(1);
            ref Pair rp = ref p;
            rp.V += 2;
            rp[0] += 3;
            rp.V++;
            WriteLine(p.V);
            WriteLine(p.Gets);
            public struct Pair(int v)
            {
                private int _v = v;
                public int Gets;
                public int V { [Mut] get { Gets += 1; return _v; } set { _v = value; } }
                public int this[int i] { [Mut] get { Gets += 1; return _v + i; } set { _v = value; } }
            }
            """, "7\n4\n"];
        yield return ["mg05-struct-mut-getter-compound-through-ref-param", """
            var p = new Pair(1);
            Bump(ref p);
            WriteLine(p.V);
            WriteLine(p.Gets);
            static void Bump(ref Pair r) { r.V += 2; r[0] += 3; r.V++; }
            public struct Pair(int v)
            {
                private int _v = v;
                public int Gets;
                public int V { [Mut] get { Gets += 1; return _v; } set { _v = value; } }
                public int this[int i] { [Mut] get { Gets += 1; return _v + i; } set { _v = value; } }
            }
            """, "7\n4\n"];
        yield return ["mh01-ref-local-hop-shared-read-before-write", """
            Option<Node> a = None;
            Option<Node> b = Some(new Node(1, Some(new Node(2, None))));
            ref readonly Option<Node> ro = ref a;
            ref Option<Node> r2 = ref Choose(ref b, in ro);
            ref Option<Node> r3 = ref r2;
            if (r3.AsRef() is Some<Node>(var k)) ro = ref k.Next;
            WriteLine(ro.IsSome);
            r3 = None;
            WriteLine(b.IsSome);
            [return: LifetimeOf("s", "r")]
            static ref Option<Node> Choose(ref Option<Node> s, in Option<Node> r) => ref s;
            public sealed class Node(int v, Option<Node> next) { public int V = v; public Option<Node> Next = next; }
            """, "True\nFalse\n"];
        yield return ["mh02-asmut-binding-shared-read", """
            Option<Node> a = None;
            Option<Node> b = Some(new Node(1, Some(new Node(2, None))));
            ref readonly Option<Node> ro = ref a;
            ref Option<Node> r2 = ref Choose(ref b, in ro);
            if (r2.AsMut() is Some<Node>(var k))
            {
                ro = ref k.Next;
                WriteLine(ro.IsSome);
                k.V = 7;
            }
            WriteLine(b.IsSome);
            [return: LifetimeOf("s", "r")]
            static ref Option<Node> Choose(ref Option<Node> s, in Option<Node> r) => ref s;
            public sealed class Node(int v, Option<Node> next) { public int V = v; public Option<Node> Next = next; }
            """, "True\nTrue\n"];
        yield return ["mh03-span-element-ref-shared-read", """
            Vec<int> v = [10, 20];
            Run(v.AsSpan());
            static void Run(Span<int> s)
            {
                int a = 7;
                ref readonly int ro = ref a;
                Span<int> s2 = ChooseS(s, in ro);
                ref int e = ref s2[0];
                ro = ref e;
                WriteLine(ro);
                e = 5;
                WriteLine(s2[0]);
            }
            [return: LifetimeOf("s", "r")]
            static Span<int> ChooseS(Span<int> s, in int r) => s;
            """, "10\n5\n"];
    }

    [Theory]
    [MemberData(nameof(ReservedWindowRepointRows))]
    public Task ReservedWindowRepoint_Stage0AndAnalyzerRejectExactlyVib003(string shape, string source) =>
        Round12SwitchGuardBorrowTests.AssertRoslynIdsAsync(shape, source, "VIB003");

    [Theory]
    [MemberData(nameof(UnchangedControlRows))]
    public Task UnchangedControls_Stage0AndAnalyzerRejectExactlyVib003(string shape, string source, string ids) =>
        Round12SwitchGuardBorrowTests.AssertRoslynIdsAsync(shape, source, ids);

    [Theory]
    [MemberData(nameof(RoslynConservativeRows))]
    public Task RoslynConservativeRows_Stage0AndAnalyzerRejectExactlyVib003(string shape, string source) =>
        Round12SwitchGuardBorrowTests.AssertRoslynIdsAsync(shape, source, "VIB003");

    [Theory]
    [MemberData(nameof(SoundRows))]
    public Task SoundRows_Stage0AndAnalyzerAcceptWithNativeParity(string shape, string source, string expectedOut) =>
        AssertStage0CleanAsync(shape, source, expectedOut);

    // Copy of Round12N139N138Tests.AssertStage0CleanAsync and RunProcess (private there), so that this file stays standalone:
    // no C# diagnostics; Stage-0 and the Analyzer accept; the managed run gives the expected exit, stdout and stderr;
    // `opt-18 -passes=verify` exits 0; clang-18 -O0 and -O3 with -fsanitize=address,leak, run with
    // ASAN_OPTIONS=detect_leaks=1:halt_on_error=1, equal the managed run. vib-self is deliberately not run (see the header).
    private static async Task AssertStage0CleanAsync(
        string shape,
        string source,
        string expectedOut,
        int expectedExit = 0,
        string expectedErr = "")
    {
        string temp = Path.Combine(Path.GetTempPath(), $"vibranium-r12-n141-{Guid.NewGuid():N}");
        Directory.CreateDirectory(temp);
        try
        {
            string src = Path.Combine(Round11AuditAssertions.RepoRoot, "src");
            string path = Path.Combine(temp, "Program.cs");
            File.WriteAllText(path, source, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

            var compilation = VibraniumCompilerDriver.CreateCompilationFromPath(path, "Round12N141", includeStd: true, sysroot: src);
            var csharp = compilation.GetDiagnostics().Where(d => d.Severity >= DiagnosticSeverity.Warning).ToArray();
            Assert.True(csharp.Length == 0, $"{shape}: unexpected C# diagnostics:\n" + string.Join("\n", csharp.Select(d => d.ToString())));

            var stage0Diags = VibraniumFrontend.CompileAndCheck(compilation).Diagnostics;
            Assert.True(stage0Diags.Count == 0, $"{shape}: Stage-0 rejected:\n" + string.Join("\n", stage0Diags.Select(d => d.ToString())));

            var analyzerDiags = await compilation
                .WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new VibraniumDiagnosticAnalyzer()))
                .GetAnalyzerDiagnosticsAsync();
            Assert.True(analyzerDiags.Length == 0, $"{shape}: Analyzer rejected:\n" + string.Join("\n", analyzerDiags.Select(d => d.ToString())));

            string managedDll = Path.Combine(temp, "Round12N141Managed.dll");
            string bootstrap = Path.Combine(src, "Vibranium.Core", "Bootstrap", "VibraniumAppBootstrap.cs");
            var managedCompilation = compilation.AddSyntaxTrees(CSharpSyntaxTree.ParseText(
                File.ReadAllText(bootstrap),
                new CSharpParseOptions(LanguageVersion.CSharp15),
                path: bootstrap));
            var emit = managedCompilation.Emit(managedDll);
            Assert.True(emit.Success, $"{shape}: managed emit failed:\n" + string.Join("\n", emit.Diagnostics));

            File.Copy(typeof(Option<>).Assembly.Location, Path.Combine(temp, "Vibranium.Core.dll"));
            File.Copy(typeof(Std.StringBuf).Assembly.Location, Path.Combine(temp, "Vibranium.Std.dll"));
            File.WriteAllText(Path.Combine(temp, "Round12N141Managed.runtimeconfig.json"), """
                {"runtimeOptions":{"tfm":"net11.0","framework":{"name":"Microsoft.NETCore.App","version":"11.0.0"},"configProperties":{"System.Globalization.Invariant":true}}}
                """);

            var managed = RunProcess(Round11AuditAssertions.DotnetExe, withAsan: false, managedDll);
            Assert.True(managed == (expectedExit, expectedOut, expectedErr),
                $"{shape}: managed output mismatch\nexpected: exit={expectedExit} out=[{expectedOut}] err=[{expectedErr}]\nactual:   exit={managed.Exit} out=[{managed.Out}] err=[{managed.Err}]");

            var stage0Ir = VibraniumCompilerDriver.CheckAndEmitIr(compilation, new LlvmEmitOptions(AddressSanitizer: true));
            Assert.True(stage0Ir.Success && stage0Ir.LlvmIr is not null, $"{shape}: Stage-0 emit-ll failed:\n" + string.Join("\n", stage0Ir.Errors));

            string irPath = Path.Combine(temp, "stage0.ll");
            File.WriteAllText(irPath, stage0Ir.LlvmIr, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

            var verify = RunProcess("opt-18", withAsan: false, "-passes=verify", "-disable-output", irPath);
            Assert.True(verify.Exit == 0, $"{shape}: opt-18 verify failed:\n{verify.Err}");

            foreach (string optimization in new[] { "-O0", "-O3" })
            {
                string native = Path.Combine(temp, $"native{optimization}");
                var build = RunProcess("clang-18", withAsan: false, optimization, irPath, "-o", native, "-fsanitize=address,leak");
                Assert.True(build.Exit == 0, $"{shape}: clang-18 {optimization} failed:\n{build.Err}");

                var actual = RunProcess(native, withAsan: true);
                Assert.True(actual == managed,
                    $"{shape}: native {optimization} ASan/LSan differs from managed:\nmanaged: exit={managed.Exit} out=[{managed.Out}] err=[{managed.Err}]\nnative:  exit={actual.Exit} out=[{actual.Out}] err=[{actual.Err}]");
            }
        }
        finally
        {
            Directory.Delete(temp, recursive: true);
        }
    }

    private static (int Exit, string Out, string Err) RunProcess(string command, bool withAsan, params string[] args)
    {
        var start = new ProcessStartInfo(command)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        if (withAsan)
        {
            start.Environment["ASAN_OPTIONS"] = "detect_leaks=1:halt_on_error=1";
        }
        foreach (string arg in args)
        {
            start.ArgumentList.Add(arg);
        }
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(120000))
        {
            process.Kill(entireProcessTree: true);
            process.WaitForExit();
            Assert.Fail($"{command} exceeded 120 seconds.");
        }
        return (process.ExitCode, stdout.GetAwaiter().GetResult(), stderr.GetAwaiter().GetResult());
    }
}
