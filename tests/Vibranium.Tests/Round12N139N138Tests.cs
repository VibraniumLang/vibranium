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

// N139 (P0): a `ref`/`out` argument that is a borrowed non-Copy pattern binding (the binding of a mutable `OptionMut`
// cursor match) was reported only when it was the sole argument. With a later argument the lowerer reserves the place in a
// compiler `ref` temp (`__ref`, or `__cap_rsv` then `__ref`), the analyzer no longer saw the binding, and the callee's store
// through the reference left the option holding a freed box (ASan heap-use-after-free or double-free). The rows below pin
// the new `VIB004` at every argument count, the controls that stay accepted, and the diagnostics that must not move.
// N138 (P1): in `x = F(out x)` the callee has already written x when the result store runs; its overwrite-drop tested x's
// drop flag (false when x was uninitialised or moved-from), so the callee's value leaked. `EmitCall` now sets the flag first.
// Positive rows run on Stage-0 with opt-18 verification and ASan/LSan at BOTH -O0 and -O3, without `vib-self`, `heavy`, a
// wrapper script or the network (CI-clean). Reject rows compare `ID@line:column` for Stage-0 and for the Analyzer; each
// row's statements start at line 1 of its source and the helpers follow.
public sealed class Round12N139N138Tests
{
    private const string SharedHelpers = """
        sealed class Box(int v)
        {
            public int V = v;
            [Mut] public void SetV(int n) { V = n; }
            [Mut] public long SetV2(int n, long k) { V = n; return k; }
        }
        sealed class VBox(Vec<int> items) { public Vec<int> Items = items; }
        sealed class Node(int v) { public int V = v; public Option<Node> Next = None; }
        sealed class Holder(Box b) { public Box B = b; }
        sealed class Meth
        {
            public long Rf(ref Box a, long v) { a = new Box(9); return v; }
            public Box Mk(out Box a) { a = new Box(2); return new Box(3); }
            public Box Mk2(out Box a, long v) { a = new Box(2); return new Box((int)v + 5); }
        }
        sealed class RHold
        {
            public long K0;
            public RHold(ref Box a, long v) { a = new Box(9); K0 = v; }
            public RHold(ref Box a) { a = new Box(9); K0 = 2; }
        }
        sealed class Res(int id) : IDisposable { public int Id = id; public void Dispose() { } }
        struct Duo(Box a, Box b)
        {
            public Box A = a;
            public Box B = b;
            [Mut] public void SetA(Box n) { A = n; }
            [Mut] public long SetA2(Box n, long k) { A = n; return k; }
            [Mut] public void Reset() { A = new Box(0); }
            public readonly int Sum() => A.V + B.V;
        }
        struct Pt(int x, int y)
        {
            public int X = x;
            public int Y = y;
            [Mut] public void Bump(int d) { X += d; }
        }
        static class DuoExt
        {
            public static long ExtRef(this ref Duo d, long v) { d = new Duo(new Box(5), new Box(6)); return v; }
            public static long ExtRef0(this ref Duo d) { d = new Duo(new Box(5), new Box(6)); return 2; }
        }
        static class K
        {
            public static bool T(bool b) => b;
            public static long Id(long v) => v;
            public static long Boom(long v) { if (T(true)) VibraniumRuntime.Panic("kaboom"); return v; }
            public static void Eat(Box b) { }
            public static void EatDuo(Duo d) { }
            public static void EatVec(Vec<int> v) { }
            public static long Eat2(Box b, long v) => v + b.V;
            public static Box Mk(int v) => new Box(v);
            public static Option<Box> MkOpt(int v) => Some(new Box(v));
            public static Result<Box, int> MkRes(int v) => Ok(new Box(v));
            public static long Rf(ref Box a, long v) { a = new Box(9); return v; }
            public static long Rf1(ref Box a) { a = new Box(9); return 2; }
            public static long RfNo(ref Box a, long v) => v + a.V;
            public static long Rf3(long u, ref Box a, long v) { a = new Box(9); return u + v; }
            public static long RfLast(long v, ref Box a) { a = new Box(9); return v; }
            public static long Rf2(ref Box a, ref Box b, long v) { a = new Box(8); b = new Box(9); return v; }
            public static long RfOut(ref Box a, out Box b, long v) { a = new Box(8); b = new Box(9); return v; }
            public static long RfG<T>(ref T a, T n, long v) { a = n; return v; }
            public static long In(in Box a, long v) => a.V + v;
            public static long Out(out Box a, long v) { a = new Box(9); return v; }
            public static long Out1(out Box a) { a = new Box(9); return 2; }
            public static long RfInt(ref int a, long v) { a = 9; return v; }
            public static long RfInt1(ref int a) { a = 9; return 2; }
            public static long InInt(in int a, long v) => a + v;
            public static long RfPt(ref Pt p, long v) { p = new Pt(7, 8); return v; }
            public static long RfDuo(ref Duo d, long v) { d = new Duo(new Box(5), new Box(6)); return v; }
            public static long RfDuo1(ref Duo d) { d = new Duo(new Box(5), new Box(6)); return 2; }
            public static long RfVec(ref Vec<int> a, long v) { a = [7, 8, 9]; return v; }
            public static long RfVec1(ref Vec<int> a) { a = [7, 8, 9]; return 2; }
            public static long RfNode(ref Node a, long v) { a = new Node(9); return v; }
            public static long RfStr(ref string a, long v) { a = "zz"; return v; }
            public static long RfSome(ref Some<Box> a, long v) { a = Some(new Box(9)); return v; }
            public static ref Box Pass(ref Box a) => ref a;
            public static ref Box Pass2(ref Box a, long v) => ref a;
            // N138 helpers
            public static Box Re(out Box a) { a = new Box(2); return new Box(3); }
            public static Box Re2(out Box a, long v) { a = new Box(2); return new Box((int)v + 5); }
            public static Box ReRef(ref Box a) { a = new Box(2); return new Box(3); }
            public static Box ReRef2(ref Box a, long v) { a = new Box(2); return new Box((int)v + 5); }
            public static Box Re3(out Box a, out Box b) { a = new Box(2); b = new Box(4); return new Box(3); }
            public static Box Re3k(out Box a, out Box b, long v) { a = new Box(2); b = new Box(4); return new Box((int)v + 5); }
            public static Box RePanic(out Box a) { if (T(true)) VibraniumRuntime.Panic("kaboom"); a = new Box(2); return new Box(3); }
            public static Box ReG<T>(out T a, T n) { a = n; return new Box(3); }
            public static Duo ReDuo(out Duo d) { d = new Duo(new Box(1), new Box(2)); return new Duo(new Box(3), new Box(4)); }
            public static Duo ReDuo2(out Duo d, long v) { d = new Duo(new Box(1), new Box(2)); return new Duo(new Box(3), new Box((int)v)); }
            public static Duo ReDuoA(out Box a) { a = new Box(2); return new Duo(new Box(3), new Box(4)); }
            public static Box ReA(out Duo d) { d = new Duo(new Box(1), new Box(2)); return new Box(3); }
            public static Vec<int> ReVec(out Vec<int> a) { a = [1, 2]; return [3, 4, 5]; }
            public static Vec<int> ReVec2(out Vec<int> a, long v) { a = [1, 2]; return [3, 4, (int)v]; }
            public static Option<Box> ReOpt(out Option<Box> a) { a = Some(new Box(2)); return Some(new Box(3)); }
            public static Option<Box> ReOpt2(out Option<Box> a, long v) { a = Some(new Box(2)); return Some(new Box((int)v + 5)); }
            public static Result<Box, int> ReRs(out Result<Box, int> a) { a = Ok(new Box(2)); return Ok(new Box(3)); }
            public static VBox ReVBox(out VBox a) { a = new VBox([1, 2]); return new VBox([3, 4, 5]); }
            public static int ReInt(out int a) { a = 2; return 3; }
            public static Pt RePt(out Pt a) { a = new Pt(1, 2); return new Pt(3, 4); }
            public static long RfRI(ref Box a, ref int i) { a = new Box(9); i = 3; return 2; }
            public static int V(in Option<Box> o) => o is Some<Box>(var z) ? z.V : -1;
        }
        """;

    // The sign-off rows d01-d17 (verbatim) carry their own, smaller helper set.
    private const string SignoffHelpers = """
        sealed class Box(int v) { public int V = v; }
        struct Duo(Box a, Box b) { public Box A = a; public Box B = b; }
        static class K
        {
            public static bool T(bool b) => b;
            public static long Mk(out Box a, long v) { a = new Box((int)v + 40); return v * 10; }
            public static long Mk1(out Box a) { a = new Box(11); return 1; }
            public static long Mk3(out Box a, long v, long w) { a = new Box((int)(v + w)); return v * 10 + w; }
            public static long MkVec(out Vec<int> a, long v) { a = [3, 4, 5]; return v * 10; }
            public static long Mk2(out Box a, out Box b, long k) { a = new Box(21); b = new Box(22); return k; }
            public static long MkDuo(out Duo d, long v) { d = new Duo(new Box(31), new Box(32)); return v; }
            public static long MkInt(out int a, long v) { a = (int)v + 1; return v * 10; }
            public static void Eat(Box b) { }
            public static int EatV(Box b) => b.V;
            public static int Peek(in Box b) => b.V;
            public static long Boom(long v) { if (T(true)) VibraniumRuntime.Panic("kaboom"); return v; }
        }
        """;

    // P1: N138 fixed rows, leaking under LSan on base.
    public static IEnumerable<object[]> SelfAssignFromOutFixedRows()
    {
        yield return ["d02-n138-assign-from-out-self-uninit", """
            Box x;
            x = Re(out x);
            WriteLine(x.V);
            static Box Re(out Box a) { a = new Box(2); return new Box(3); }
            """ + "\n" + SignoffHelpers, "3\n", 0, ""];

        yield return ["d06-n138-assign-from-out-self-uninit-straight-later", """
            Box x;
            x = Re2(out x, 2);
            WriteLine(x.V);
            static Box Re2(out Box a, long v) { a = new Box(2); return new Box((int)v + 5); }
            """ + "\n" + SignoffHelpers, "7\n", 0, ""];

        yield return ["d09-n138-assign-from-out-self-moved-later-arg", """
            var x = new Box(1);
            K.Eat(x);
            x = Re2(out x, 2);
            WriteLine(x.V);
            static Box Re2(out Box a, long v) { a = new Box(2); return new Box((int)v + 5); }
            """ + "\n" + SignoffHelpers, "7\n", 0, ""];

        yield return ["d10-n138-assign-from-out-self-moved-single-arg", """
            var x = new Box(1);
            K.Eat(x);
            x = Re(out x);
            WriteLine(x.V);
            static Box Re(out Box a) { a = new Box(2); return new Box(3); }
            """ + "\n" + SignoffHelpers, "3\n", 0, ""];

        yield return ["d12-n138-assign-from-out-self-maybe-moved-later-arg", """
            var x = new Box(1);
            if (K.T(true)) K.Eat(x);
            x = Re2(out x, 2);
            WriteLine(x.V);
            static Box Re2(out Box a, long v) { a = new Box(2); return new Box((int)v + 5); }
            """ + "\n" + SignoffHelpers, "7\n", 0, ""];

        yield return ["d13-n138-assign-from-out-self-maybe-moved-single-arg", """
            var x = new Box(1);
            if (K.T(true)) K.Eat(x);
            x = Re(out x);
            WriteLine(x.V);
            static Box Re(out Box a) { a = new Box(2); return new Box(3); }
            """ + "\n" + SignoffHelpers, "3\n", 0, ""];

        yield return ["d16-n138-loop-moved-self-assign-later-arg", """
            var x = new Box(1);
            for (var i = 0; i < 3; i++)
            {
                K.Eat(x);
                x = Re2(out x, i);
            }
            WriteLine(x.V);
            static Box Re2(out Box a, long v) { a = new Box(2); return new Box((int)v + 5); }
            """ + "\n" + SignoffHelpers, "7\n", 0, ""];

        yield return ["d17-n138-loop-moved-self-assign-single-arg", """
            var x = new Box(1);
            for (var i = 0; i < 3; i++)
            {
                K.Eat(x);
                x = Re(out x);
            }
            WriteLine(x.V);
            static Box Re(out Box a) { a = new Box(2); return new Box(3); }
            """ + "\n" + SignoffHelpers, "3\n", 0, ""];

        yield return ["n18-two-out-dest-first", """
            Box x;
            x = K.Re3(out x, out Box y);
            WriteLine(x.V + y.V);
            """ + "\n" + SharedHelpers, "7\n", 0, ""];

        yield return ["n19-two-out-dest-second", """
            Box x;
            Box y;
            y = K.Re3(out x, out y);
            WriteLine(x.V + y.V);
            """ + "\n" + SharedHelpers, "5\n", 0, ""];

        yield return ["n21-two-out-dest-first-later", """
            Box x;
            x = K.Re3k(out x, out Box y, 2);
            WriteLine(x.V + y.V);
            """ + "\n" + SharedHelpers, "11\n", 0, ""];

        yield return ["n22-two-out-dest-second-later", """
            Box x;
            Box y;
            y = K.Re3k(out x, out y, 2);
            WriteLine(x.V + y.V);
            """ + "\n" + SharedHelpers, "9\n", 0, ""];

        yield return ["m04-uninit-two-out-dest-second-decl", """
            Box x;
            x = K.Re3(out Box y, out x);
            WriteLine(x.V + y.V);
            """ + "\n" + SharedHelpers, "5\n", 0, ""];

        yield return ["n25-decl-self-init", """
            Box x = K.Re(out x);
            WriteLine(x.V);
            """ + "\n" + SharedHelpers, "3\n", 0, ""];

        yield return ["n26-decl-self-init-later", """
            Box x = K.Re2(out x, 2);
            WriteLine(x.V);
            """ + "\n" + SharedHelpers, "7\n", 0, ""];

        yield return ["c08-decl-self-init-loop", """
            long s = 0;
            for (var i = 0; i < 3; i++)
            {
                Box x = K.Re2(out x, i);
                s += x.V;
            }
            WriteLine(s);
            """ + "\n" + SharedHelpers, "18\n", 0, ""];

        yield return ["n27-duo-uninit-single", """
            Duo d;
            d = K.ReDuo(out d);
            WriteLine(d.Sum());
            """ + "\n" + SharedHelpers, "7\n", 0, ""];

        yield return ["n28-duo-uninit-later", """
            Duo d;
            d = K.ReDuo2(out d, 2);
            WriteLine(d.Sum());
            """ + "\n" + SharedHelpers, "5\n", 0, ""];

        yield return ["n30-duo-moved-single", """
            var d = new Duo(new Box(7), new Box(8));
            K.EatDuo(d);
            d = K.ReDuo(out d);
            WriteLine(d.Sum());
            """ + "\n" + SharedHelpers, "7\n", 0, ""];

        yield return ["n31-vec-uninit-single", """
            Vec<int> v;
            v = K.ReVec(out v);
            WriteLine(v.Count);
            """ + "\n" + SharedHelpers, "3\n", 0, ""];

        yield return ["n32-vec-uninit-later", """
            Vec<int> v;
            v = K.ReVec2(out v, 2);
            WriteLine(v.Count);
            """ + "\n" + SharedHelpers, "3\n", 0, ""];

        yield return ["n34-vec-moved-later", """
            Vec<int> v = [9];
            K.EatVec(v);
            v = K.ReVec2(out v, 2);
            WriteLine(v.Count);
            """ + "\n" + SharedHelpers, "3\n", 0, ""];

        yield return ["n35-opt-uninit-single", """
            Option<Box> o;
            o = K.ReOpt(out o);
            WriteLine(o.Unwrap().V);
            """ + "\n" + SharedHelpers, "3\n", 0, ""];

        yield return ["n36-opt-uninit-later", """
            Option<Box> o;
            o = K.ReOpt2(out o, 2);
            WriteLine(o.Unwrap().V);
            """ + "\n" + SharedHelpers, "7\n", 0, ""];

        yield return ["n78-opt-moved-single", """
            Option<Box> o = Some(new Box(1));
            if (Move(o) is Some<Box>(var b)) WriteLine(b.V);
            o = K.ReOpt(out o);
            WriteLine(o.Unwrap().V);
            """ + "\n" + SharedHelpers, "1\n3\n", 0, ""];

        yield return ["n37-res-uninit-single", """
            Result<Box, int> r;
            r = K.ReRs(out r);
            WriteLine(r.Unwrap().V);
            """ + "\n" + SharedHelpers, "3\n", 0, ""];

        yield return ["m09-res-moved-single", """
            Result<Box, int> r = Ok(new Box(1));
            EatR(r);
            r = K.ReRs(out r);
            WriteLine(r.Unwrap().V);
            static void EatR(Result<Box, int> v) { }
            """ + "\n" + SharedHelpers, "3\n", 0, ""];

        yield return ["n38-vbox-uninit-single", """
            VBox b;
            b = K.ReVBox(out b);
            WriteLine(b.Items.Count);
            """ + "\n" + SharedHelpers, "3\n", 0, ""];

        yield return ["m08-vbox-moved-later", """
            var b = new VBox([9]);
            EatV(b);
            b = ReVBox2(out b, 2);
            WriteLine(b.Items.Count);
            static void EatV(VBox v) { }
            static VBox ReVBox2(out VBox a, long v) { a = new VBox([1, 2]); return new VBox([3, 4, (int)v]); }
            """ + "\n" + SharedHelpers, "3\n", 0, ""];

        yield return ["m11-generic-struct-pair", """
            Pair<Box> p;
            p = RePair(out p);
            WriteLine(p.A.V + p.B.V);
            static Pair<Box> RePair(out Pair<Box> a) { a = new Pair<Box>(new Box(1), new Box(2)); return new Pair<Box>(new Box(3), new Box(4)); }
            struct Pair<T>(T a, T b) { public T A = a; public T B = b; }
            """ + "\n" + SharedHelpers, "7\n", 0, ""];

        yield return ["n53-instance-single", """
            var h = new Meth();
            Box x;
            x = h.Mk(out x);
            WriteLine(x.V);
            """ + "\n" + SharedHelpers, "3\n", 0, ""];

        yield return ["n54-instance-later", """
            var h = new Meth();
            Box x;
            x = h.Mk2(out x, 2);
            WriteLine(x.V);
            """ + "\n" + SharedHelpers, "7\n", 0, ""];

        yield return ["n55-generic-single", """
            Box x;
            x = K.ReG(out x, new Box(2));
            WriteLine(x.V);
            """ + "\n" + SharedHelpers, "3\n", 0, ""];

        yield return ["n72-ctor-self-out", """
            W72 w;
            w = new W72(out w, 2);
            WriteLine(w.V);
            sealed class W72
            {
                public int V;
                public W72(int v) { V = v; }
                public W72(out W72 o, int v) { o = new W72(v + 1); V = v; }
            }
            """ + "\n" + SharedHelpers, "2\n", 0, ""];

        yield return ["m05-uninit-localfn", """
            Box x;
            x = Re(out x);
            WriteLine(x.V);
            static Box Re(out Box a) { a = new Box(2); return new Box(3); }
            """ + "\n" + SharedHelpers, "3\n", 0, ""];

        yield return ["n57-assign-expr-returned", """
            WriteLine(M().V);
            static Box M() { Box x; return x = K.Re(out x); }
            """ + "\n" + SharedHelpers, "3\n", 0, ""];

        yield return ["n59-loop-uninit-each", """
            long s = 0;
            for (var i = 0; i < 3; i++)
            {
                Box x;
                x = K.Re2(out x, i);
                s += x.V;
            }
            WriteLine(s);
            """ + "\n" + SharedHelpers, "18\n", 0, ""];

        yield return ["n70-nested-out-calls", """
            Box x;
            Box y;
            x = K.Re2(out x, K.Re2(out y, 1).V);
            WriteLine(x.V + y.V);
            """ + "\n" + SharedHelpers, "13\n", 0, ""];

        yield return ["n73-uninit-single-twice", """
            Box x;
            x = K.Re(out x);
            x = K.Re(out x);
            WriteLine(x.V);
            """ + "\n" + SharedHelpers, "3\n", 0, ""];

        yield return ["n74-switch-arm-self", """
            Box x;
            int k = K.T(true) ? 1 : 2;
            switch (k)
            {
                case 1:
                    x = K.Re(out x);
                    break;
                default:
                    x = new Box(0);
                    break;
            }
            WriteLine(x.V);
            """ + "\n" + SharedHelpers, "3\n", 0, ""];

        yield return ["m01-uninit-nested-call-later", """
            Box x;
            x = K.Re2(out x, K.Id(2));
            WriteLine(x.V);
            """ + "\n" + SharedHelpers, "7\n", 0, ""];

        yield return ["m02-uninit-then-ref", """
            Box x;
            x = K.Re(out x);
            x = K.ReRef(ref x);
            WriteLine(x.V);
            """ + "\n" + SharedHelpers, "3\n", 0, ""];

        yield return ["m06-uninit-cond-branch-self", """
            Box x;
            if (K.T(true)) x = K.Re(out x); else x = new Box(0);
            WriteLine(x.V);
            """ + "\n" + SharedHelpers, "3\n", 0, ""];

        yield return ["m07-while-self", """
            Box x;
            int i = 0;
            x = new Box(0);
            while (i < 3) { K.Eat(x); x = K.Re2(out x, i); i++; }
            WriteLine(x.V);
            """ + "\n" + SharedHelpers, "7\n", 0, ""];

        yield return ["m12-uninit-self-then-moved-self", """
            Box x;
            x = K.Re(out x);
            K.Eat(x);
            x = K.Re2(out x, 2);
            WriteLine(x.V);
            """ + "\n" + SharedHelpers, "7\n", 0, ""];

        yield return ["m13-return-call-self", """
            WriteLine(M().V);
            static Box M() { var x = new Box(1); K.Eat(x); x = K.Re(out x); return x; }
            """ + "\n" + SharedHelpers, "3\n", 0, ""];

        // Rows added from the plan reviews (Opus P2-1 / P3-3, Fable F1 / F3 / F4); values measured by the reviewers and re-measured here.
        yield return ["xr01-move-then-out-self", """
            var x = new Box(1);
            x = R.Re5(x, out x);
            WriteLine(x.V);
            static class R
            {
                public static Box Re5(Box old, out Box a) { a = new Box(2); return new Box(old.V + 3); }
            }
            """ + "\n" + SharedHelpers, "4\n", 0, ""];

        yield return ["xr02-move-then-out-self-duo", """
            var d = new Duo(new Box(1), new Box(2));
            d = R.ReDuo5(d, out d);
            WriteLine(d.Sum());
            static class R
            {
                public static Duo ReDuo5(Duo old, out Duo d) { d = new Duo(new Box(1), new Box(2)); return new Duo(new Box(old.Sum()), new Box(4)); }
            }
            """ + "\n" + SharedHelpers, "7\n", 0, ""];

        yield return ["xr03-move-then-out-self-vec", """
            Vec<int> v = [9];
            v = R.ReVec5(v, out v);
            WriteLine(v[2]);
            static class R
            {
                public static Vec<int> ReVec5(Vec<int> old, out Vec<int> a) { a = [1, 2]; return [3, 4, old.Count]; }
            }
            """ + "\n" + SharedHelpers, "1\n", 0, ""];

        yield return ["xr06-move-then-out-self-opt", """
            Option<Box> o = Some(new Box(1));
            o = R.ReOpt5(o, out o);
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            static class R
            {
                public static Option<Box> ReOpt5(Option<Box> old, out Option<Box> a) { a = Some(new Box(2)); return old; }
            }
            """ + "\n" + SharedHelpers, "1\n", 0, ""];

        yield return ["xr08-move-then-out-self-loop", """
            var x = new Box(1);
            for (int i = 0; i < 3; i++) { x = R.Re5(x, out x); }
            WriteLine(x.V);
            static class R
            {
                public static Box Re5(Box old, out Box a) { a = new Box(2); return new Box(old.V + 3); }
            }
            """ + "\n" + SharedHelpers, "10\n", 0, ""];
    }

    // P2: N138 controls, clean before and after (the two panic rows exit 101 with the managed panic text).
    public static IEnumerable<object[]> SelfAssignControlRows()
    {
        yield return ["d01-n138-assign-from-out-self-init", """
            var x = new Box(1);
            x = Re(out x);
            WriteLine(x.V);
            static Box Re(out Box a) { a = new Box(2); return new Box(3); }
            """ + "\n" + SignoffHelpers, "3\n", 0, ""];

        yield return ["d08-assign-from-out-self-init-later-arg", """
            var x = new Box(1);
            x = Re2(out x, 2);
            WriteLine(x.V);
            x = Re2(out x, K.T(true) ? 3 : 4);
            WriteLine(x.V);
            static Box Re2(out Box a, long v) { a = new Box(2); return new Box((int)v + 5); }
            """ + "\n" + SignoffHelpers, "7\n8\n", 0, ""];

        yield return ["n15-ref-init-single", """
            var x = new Box(1);
            x = K.ReRef(ref x);
            WriteLine(x.V);
            """ + "\n" + SharedHelpers, "3\n", 0, ""];

        yield return ["n16-ref-init-later", """
            var x = new Box(1);
            x = K.ReRef2(ref x, 2);
            WriteLine(x.V);
            """ + "\n" + SharedHelpers, "7\n", 0, ""];

        yield return ["n29-duo-init-single", """
            var d = new Duo(new Box(7), new Box(8));
            d = K.ReDuo(out d);
            WriteLine(d.Sum());
            """ + "\n" + SharedHelpers, "7\n", 0, ""];

        yield return ["n33-vec-init-single", """
            Vec<int> v = [9];
            v = K.ReVec(out v);
            WriteLine(v.Count);
            """ + "\n" + SharedHelpers, "3\n", 0, ""];

        yield return ["m03-init-two-out-dest-second", """
            var x = new Box(1);
            x = K.Re3(out Box y, out x);
            WriteLine(x.V + y.V);
            """ + "\n" + SharedHelpers, "5\n", 0, ""];

        yield return ["m14-init-then-ref-later-self", """
            var x = new Box(1);
            x = K.ReRef2(ref x, K.Id(2));
            WriteLine(x.V);
            """ + "\n" + SharedHelpers, "7\n", 0, ""];

        yield return ["d03-n138-assign-from-out-self-uninit-later-arg", """
            Box x;
            x = Re2(out x, K.T(true) ? 4 : 5);
            WriteLine(x.V);
            static Box Re2(out Box a, long v) { a = new Box(2); return new Box((int)v); }
            """ + "\n" + SignoffHelpers, "4\n", 0, ""];

        yield return ["d11-assign-from-out-self-moved-branch-later-arg", """
            var x = new Box(1);
            K.Eat(x);
            x = Re2(out x, K.T(true) ? 4 : 5);
            WriteLine(x.V);
            static Box Re2(out Box a, long v) { a = new Box(2); return new Box((int)v + 5); }
            """ + "\n" + SignoffHelpers, "9\n", 0, ""];

        yield return ["d14-assign-from-out-self-not-moved-branch-later-arg", """
            var x = new Box(1);
            if (K.T(false)) K.Eat(x);
            x = Re2(out x, 2);
            WriteLine(x.V);
            static Box Re2(out Box a, long v) { a = new Box(2); return new Box((int)v + 5); }
            """ + "\n" + SignoffHelpers, "7\n", 0, ""];

        yield return ["d15-moved-out-other-target-later-arg", """
            var x = new Box(1);
            K.Eat(x);
            var y = Re2(out x, 2);
            WriteLine(x.V + y.V);
            static Box Re2(out Box a, long v) { a = new Box(2); return new Box((int)v + 5); }
            """ + "\n" + SignoffHelpers, "9\n", 0, ""];

        yield return ["n42-proj-field-self", """
            var s = new Duo(new Box(7), new Box(8));
            s.A = K.Re(out s.A);
            WriteLine(s.Sum());
            """ + "\n" + SharedHelpers, "11\n", 0, ""];

        yield return ["n43-proj-field-self-later", """
            var s = new Duo(new Box(7), new Box(8));
            s.A = K.Re2(out s.A, 2);
            WriteLine(s.Sum());
            """ + "\n" + SharedHelpers, "15\n", 0, ""];

        yield return ["n44-whole-from-out-field", """
            var s = new Duo(new Box(7), new Box(8));
            s = K.ReDuoA(out s.A);
            WriteLine(s.Sum());
            """ + "\n" + SharedHelpers, "7\n", 0, ""];

        yield return ["n45-field-from-out-whole-init", """
            var s = new Duo(new Box(7), new Box(8));
            s.A = K.ReA(out s);
            WriteLine(s.Sum());
            """ + "\n" + SharedHelpers, "5\n", 0, ""];

        yield return ["n46-field-from-out-whole-uninit", """
            Duo s;
            s.A = K.ReA(out s);
            WriteLine(s.Sum());
            """ + "\n" + SharedHelpers, "5\n", 0, ""];

        yield return ["n50-local-dest-out-reflocal", """
            var x = new Box(1);
            ref var r = ref x;
            x = K.Re(out r);
            WriteLine(x.V);
            """ + "\n" + SharedHelpers, "3\n", 0, ""];

        yield return ["n23-discard-return-uninit", """
            Box x;
            K.Re(out x);
            WriteLine(x.V);
            """ + "\n" + SharedHelpers, "2\n", 0, ""];

        yield return ["n24-discard-return-init-later", """
            var x = new Box(1);
            K.Re2(out x, 2);
            WriteLine(x.V);
            """ + "\n" + SharedHelpers, "2\n", 0, ""];

        yield return ["n63-out-discard-dest", """
            Box x;
            x = K.Re(out _);
            WriteLine(x.V);
            """ + "\n" + SharedHelpers, "3\n", 0, ""];

        yield return ["n64-out-var-dest-other", """
            Box x;
            x = K.Re(out var y);
            WriteLine(x.V + y.V);
            """ + "\n" + SharedHelpers, "5\n", 0, ""];

        yield return ["n76-other-dest-direct-out-uninit", """
            Box x;
            Box y;
            y = K.Re(out x);
            WriteLine(x.V + y.V);
            """ + "\n" + SharedHelpers, "5\n", 0, ""];

        yield return ["n65-byval-param-moved", """
            WriteLine(M(new Box(1)));
            static int M(Box x) { K.Eat(x); x = K.Re(out x); return x.V; }
            """ + "\n" + SharedHelpers, "3\n", 0, ""];

        yield return ["n66-out-param-dest", """
            M(out Box q);
            WriteLine(q.V);
            static void M(out Box x) { x = K.Re(out x); }
            """ + "\n" + SharedHelpers, "3\n", 0, ""];

        yield return ["n67-ref-param-dest", """
            var q = new Box(1);
            M(ref q);
            WriteLine(q.V);
            static void M(ref Box x) { x = K.Re(out x); }
            """ + "\n" + SharedHelpers, "3\n", 0, ""];

        yield return ["n68-mut-this-field", """
            var s = new S68(new Box(1));
            s.M();
            WriteLine(s.A.V);
            struct S68(Box a) { public Box A = a; [Mut] public void M() { A = K.Re(out A); } }
            """ + "\n" + SharedHelpers, "3\n", 0, ""];

        yield return ["n77-ext-recv-self", """
            Box x;
            var h = new Meth();
            x = h.Mk2(out x, K.T(true) ? 2 : 3);
            WriteLine(x.V);
            """ + "\n" + SharedHelpers, "7\n", 0, ""];

        yield return ["n40-copy-int", """
            int x;
            x = K.ReInt(out x);
            WriteLine(x);
            """ + "\n" + SharedHelpers, "3\n", 0, ""];

        yield return ["n41-copy-pt", """
            Pt p;
            p = K.RePt(out p);
            WriteLine(p.X + p.Y);
            """ + "\n" + SharedHelpers, "7\n", 0, ""];

        yield return ["m10-string-uninit", """
            string s;
            s = ReStr(out s);
            WriteLine(s);
            static string ReStr(out string a) { a = "ab"; return "cd"; }
            """ + "\n" + SharedHelpers, "cd\n", 0, ""];

        yield return ["n60-panic-in-callee", """
            Box x;
            x = K.RePanic(out x);
            WriteLine(x.V);
            """ + "\n" + SharedHelpers, "", 101, "panic: kaboom\n"];

        yield return ["n61-panic-in-later-arg", """
            Box x;
            x = K.Re2(out x, K.Boom(2));
            WriteLine(x.V);
            """ + "\n" + SharedHelpers, "", 101, "panic: kaboom\n"];

        yield return ["n62-cond-expr-call", """
            Box x;
            x = K.T(true) ? K.Re(out x) : new Box(0);
            WriteLine(x.V);
            """ + "\n" + SharedHelpers, "3\n", 0, ""];

        yield return ["j01-refret-out-reflocal", """
            Box x;
            var y = new Box(5);
            ref var r = ref K2.PassOut(out x, ref y);
            WriteLine(r.V + x.V);
            static class K2
            {
                public static ref Box PassOut(out Box a, ref Box b) { a = new Box(2); return ref b; }
            }
            """ + "\n" + SharedHelpers, "7\n", 0, ""];

        yield return ["j02-refret-out-assign-through", """
            Box x;
            var y = new Box(5);
            K2.PassOut(out x, ref y) = new Box(7);
            WriteLine(x.V + y.V);
            static class K2
            {
                public static ref Box PassOut(out Box a, ref Box b) { a = new Box(2); return ref b; }
            }
            """ + "\n" + SharedHelpers, "9\n", 0, ""];

        yield return ["j04-refret-out-self-copy-int", """
            int x;
            int y = 5;
            x = K2.PassOutInt(out x, ref y);
            WriteLine(x + y);
            static class K2
            {
                public static ref int PassOutInt(out int a, ref int b) { a = 2; return ref b; }
            }
            """ + "\n" + SharedHelpers, "10\n", 0, ""];

        yield return ["j05-refret-out-moved-reflocal", """
            var x = new Box(1);
            K.Eat(x);
            var y = new Box(5);
            ref var r = ref K2.PassOut(out x, ref y);
            WriteLine(r.V + x.V);
            static class K2
            {
                public static ref Box PassOut(out Box a, ref Box b) { a = new Box(2); return ref b; }
            }
            """ + "\n" + SharedHelpers, "7\n", 0, ""];
    }

    // P3: N139 controls, accepted and clean before and after; a23, a25, a53 and q1k pin the accepted cursor reassignment (ruling Q1 = a).
    public static IEnumerable<object[]> CursorBindingControlRows()
    {
        yield return ["a17-cur-in-later", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                WriteLine(K.In(in b, 2) + b.V);
            }
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            """ + "\n" + SharedHelpers, "4\n1\n", 0, ""];

        yield return ["b05-cur-in-branch-later", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                WriteLine(K.In(in b, K.T(true) ? 2 : 3) + b.V);
            }
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            """ + "\n" + SharedHelpers, "4\n1\n", 0, ""];

        yield return ["a19-cur-field-write", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                b.V = 5;
                WriteLine(b.V);
            }
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            """ + "\n" + SharedHelpers, "5\n5\n", 0, ""];

        yield return ["a20-cur-ref-field-later", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                WriteLine(K.RfInt(ref b.V, 2) + b.V);
            }
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            """ + "\n" + SharedHelpers, "11\n9\n", 0, ""];

        yield return ["b06-cur-ref-field-branch-later", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                WriteLine(K.RfInt(ref b.V, K.T(true) ? 2 : 3) + b.V);
            }
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            """ + "\n" + SharedHelpers, "11\n9\n", 0, ""];

        yield return ["a21-cur-mut-recv-args", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                WriteLine(b.SetV2(5, 2) + b.V);
            }
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            """ + "\n" + SharedHelpers, "7\n5\n", 0, ""];

        yield return ["b04-cur-mut-recv-branch-arg", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                WriteLine(b.SetV2(K.T(true) ? 5 : 6, 2) + b.V);
            }
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            """ + "\n" + SharedHelpers, "7\n5\n", 0, ""];

        yield return ["a58-cur-string-ref-later", """
            Option<string> o = Some("ab");
            var m = o.AsMut();
            if (m is Some<string>(var s)) { WriteLine(K.RfStr(ref s, 2)); WriteLine(s); }
            """ + "\n" + SharedHelpers, "2\nzz\n", 0, ""];

        yield return ["a59-cur-vbox-field-vec", """
            Option<VBox> o = Some(new VBox([1, 2]));
            var m = o.AsMut();
            if (m is Some<VBox>(var vb)) { vb.Items.Add(5); WriteLine(K.RfVec(ref vb.Items, 2) + vb.Items.Count); }
            WriteLine(o is Some<VBox>(var z) ? z.Items.Count : -1);
            """ + "\n" + SharedHelpers, "5\n3\n", 0, ""];

        yield return ["c07-cur-heap-next-take", """
            var root = new Node(1);
            root.Next = Some(new Node(2));
            Option<Node> o = Some(root);
            var m = o.AsMut();
            if (m is Some<Node>(var n))
            {
                n.V = 5;
                var old = n.Next.Take();
                WriteLine(old.IsSome);
                WriteLine(RfOptNode(ref n.Next, 2));
            }
            WriteLine(o.Unwrap().V);
            static long RfOptNode(ref Option<Node> a, long v) { a = Some(new Node(9)); return v; }
            """ + "\n" + SharedHelpers, "True\n2\n5\n", 0, ""];

        yield return ["b10-unwrapmut-ref-later", """
            Option<Box> o = Some(new Box(1));
            ref Box rb = ref o.UnwrapMut();
            WriteLine(K.Rf(ref rb, 2) + rb.V);
            WriteLine(o.Unwrap().V);
            """ + "\n" + SharedHelpers, "11\n9\n", 0, ""];

        yield return ["k02-cur-vbox-indexer-ref-later", """
            Option<VBox> o = Some(new VBox([1, 2]));
            var m = o.AsMut();
            if (m is Some<VBox>(var vb)) WriteLine(K.RfInt(ref vb.Items[0], 2) + vb.Items[0]);
            WriteLine(o is Some<VBox>(var z) ? z.Items[0] : -1);
            """ + "\n" + SharedHelpers, "11\n9\n", 0, ""];

        yield return ["k09-cur-out-field-later", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b)) WriteLine(K2.OutInt(out b.V, 2) + b.V);
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            static class K2
            {
                public static long OutInt(out int a, long v) { a = 9; return v; }
            }
            """ + "\n" + SharedHelpers, "11\n9\n", 0, ""];

        yield return ["k11-cur-walk-compound-control", """
            var root = new Node(1);
            root.Next = Some(new Node(2));
            Option<Node> o = Some(root);
            var m = o.AsMut();
            if (m is Some<Node>(var n))
            {
                n.V += 10;
                var m2 = n.Next.AsMut();
                if (m2 is Some<Node>(var c)) { c.V += 20; WriteLine(K2.InNode(in c, 2)); }
            }
            WriteLine(o.Unwrap().V);
            static class K2
            {
                public static long InNode(in Node a, long v) => a.V + v;
            }
            """ + "\n" + SharedHelpers, "24\n11\n", 0, ""];

        yield return ["k12-cur-field-compound-branch", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                b.V += K.T(true) ? 2 : 3;
                WriteLine(b.V);
            }
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            """ + "\n" + SharedHelpers, "3\n3\n", 0, ""];

        yield return ["k13-cur-field-assign-branch", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                b.V = K.T(true) ? 5 : 6;
                WriteLine(b.V);
            }
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            """ + "\n" + SharedHelpers, "5\n5\n", 0, ""];

        yield return ["k16-cur-node-next-out-branch-later", """
            var root = new Node(1);
            root.Next = Some(new Node(2));
            Option<Node> o = Some(root);
            var m = o.AsMut();
            if (m is Some<Node>(var n))
            {
                WriteLine(K2.OutOptNode(out n.Next, K.T(true) ? 2 : 3));
                WriteLine(n.Next.IsSome);
            }
            WriteLine(o.Unwrap().V);
            static class K2
            {
                public static long OutOptNode(out Option<Node> a, long v) { a = Some(new Node(9)); return v; }
            }
            """ + "\n" + SharedHelpers, "2\nTrue\n1\n", 0, ""];

        yield return ["a23-cur-assign-new", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                b = new Box(7);
                WriteLine(b.V);
            }
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            """ + "\n" + SharedHelpers, "7\n1\n", 0, ""];

        yield return ["a25-cur-assign-call", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                b = K.Mk(7);
                WriteLine(b.V);
            }
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            """ + "\n" + SharedHelpers, "7\n1\n", 0, ""];

        yield return ["a53-rvcur-assign-new", """
            Option<Box> o = Some(new Box(3));
            if (o.AsMut() is Some<Box>(var b)) { b = new Box(7); WriteLine(b.V); }
            WriteLine(o.Unwrap().V);
            """ + "\n" + SharedHelpers, "7\n3\n", 0, ""];

        yield return ["g01-owned-rvalue-ref-later", """
            if (K.MkOpt(1) is Some<Box>(var b)) WriteLine(K.Rf(ref b, 2) + b.V);
            """ + "\n" + SharedHelpers, "11\n", 0, ""];

        yield return ["g03-owned-move-ref-later", """
            Option<Box> o = Some(new Box(1));
            if (Move(o) is Some<Box>(var b)) WriteLine(K.Rf(ref b, 2) + b.V);
            """ + "\n" + SharedHelpers, "11\n", 0, ""];

        yield return ["g05-owned-switch-expr-ref-later", """
            long r = K.MkOpt(1) switch { Some<Box>(var b) => K.Rf(ref b, 2) + b.V, _ => 0 };
            WriteLine(r);
            """ + "\n" + SharedHelpers, "11\n", 0, ""];

        yield return ["h01-copy-optplace-int-ref-later", """
            Option<int> o = Some(4);
            if (o is Some<int>(var n)) WriteLine(K.RfInt(ref n, 2) + n);
            WriteLine(o.Unwrap());
            """ + "\n" + SharedHelpers, "11\n4\n", 0, ""];

        yield return ["h03-copy-oref-int-ref-later", """
            Option<int> o = Some(4);
            var r0 = o.AsRef();
            if (r0 is Some<int>(var n)) WriteLine(K.RfInt(ref n, 2) + n);
            """ + "\n" + SharedHelpers, "11\n", 0, ""];

        yield return ["h04-copy-optplace-pt-ref-later", """
            Option<Pt> o = Some(new Pt(1, 2));
            if (o is Some<Pt>(var p)) { WriteLine(K.RfPt(ref p, 2) + p.X); p.Bump(3); WriteLine(p.X); }
            WriteLine(o.Unwrap().X);
            """ + "\n" + SharedHelpers, "9\n10\n1\n", 0, ""];

        yield return ["s01-reflocal-ref-later", """
            var x = new Box(1);
            ref var r = ref x;
            WriteLine(K.Rf(ref r, 2) + x.V);
            """ + "\n" + SharedHelpers, "11\n", 0, ""];

        yield return ["s03-span-elem-ref-later", """
            Vec<int> v = [1, 2, 3];
            var s = v.AsSpan();
            WriteLine(K.RfInt(ref s[0], 2) + s[0]);
            """ + "\n" + SharedHelpers, "11\n", 0, ""];

        yield return ["s04-span-foreach-ref-later", """
            Vec<int> v = [1, 2, 3];
            long t = 0;
            foreach (ref int e in v.AsSpan()) t += K.RfInt(ref e, 2);
            WriteLine(t + v[0]);
            """ + "\n" + SharedHelpers, "15\n", 0, ""];

        yield return ["s05-vec-elem-pt-ref-later", """
            Vec<Pt> v = [new Pt(1, 2)];
            WriteLine(K.RfPt(ref v[0], 2) + v[0].X);
            """ + "\n" + SharedHelpers, "9\n", 0, ""];

        yield return ["t08-nonmut-this-ref-later", """
            var s = new S8(new Box(1));
            WriteLine(s.M());
            struct S8(Box a) { public Box A = a; public long M() => K.Rf(ref A, 2); }
            """ + "\n" + SharedHelpers, "2\n", 0, ""];

        // Rows added from the plan reviews (Opus P2-1 / P3-3, Fable F1 / F3 / F4); values measured by the reviewers and re-measured here.
        yield return ["q1k-assign-re-out-other", """
            Option<Box> o = Some(new Box(1));
            var spare = new Box(4);
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                Box t;
                b = K.Re(out t);
                WriteLine(b.V + t.V);
            }
            WriteLine(K.V(in o) + spare.V);
            """ + "\n" + SharedHelpers, "5\n5\n", 0, ""];
    }

    // R1: N139 fixed rows, accepted on base and `VIB004` now at the `ref`/`out` argument.
    public static IEnumerable<object[]> RefOnCursorBindingWithLaterArgsRows()
    {
        yield return ["d04-n139-optmut-ref-binding-later-arg", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b)) WriteLine(Rf(ref b, 2) + b.V);
            static long Rf(ref Box a, long v) { a = new Box(9); return v; }
            """ + "\n" + SignoffHelpers, "VIB004@3:41"];

        yield return ["d07-n139-optmut-ref-binding-branch-later", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b)) WriteLine(Rf(ref b, K.T(true) ? 2 : 3) + b.V);
            static long Rf(ref Box a, long v) { a = new Box(9); return v; }
            """ + "\n" + SignoffHelpers, "VIB004@3:41"];

        yield return ["a01-cur-ref-const", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                WriteLine(K.Rf(ref b, 2) + b.V);
            }
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            """ + "\n" + SharedHelpers, "VIB004@5:20"];

        yield return ["a02-cur-ref-branch", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                WriteLine(K.Rf(ref b, K.T(true) ? 2 : 3) + b.V);
            }
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            """ + "\n" + SharedHelpers, "VIB004@5:20"];

        yield return ["a03-cur-ref-nested-call", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                WriteLine(K.Rf(ref b, K.Id(2)) + b.V);
            }
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            """ + "\n" + SharedHelpers, "VIB004@5:20"];

        yield return ["a04-cur-ref-panic-later", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                WriteLine(K.Rf(ref b, K.Boom(2)) + b.V);
            }
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            """ + "\n" + SharedHelpers, "VIB004@5:20"];

        yield return ["a06-cur-ref-benign-callee", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                WriteLine(K.RfNo(ref b, 2) + b.V);
            }
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            """ + "\n" + SharedHelpers, "VIB004@5:22"];

        yield return ["a07-cur-ref-middle", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                WriteLine(K.Rf3(1, ref b, 2) + b.V);
            }
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            """ + "\n" + SharedHelpers, "VIB004@5:24"];

        yield return ["a10-cur-ref-named-first", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                WriteLine(K.Rf(a: ref b, v: 2) + b.V);
            }
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            """ + "\n" + SharedHelpers, "VIB004@5:20"];

        yield return ["a11-cur-two-refs-first", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                var x = new Box(4);
                WriteLine(K.Rf2(ref b, ref x, 2) + b.V + x.V);
            }
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            """ + "\n" + SharedHelpers, "VIB004@6:21"];

        yield return ["a12-cur-two-refs-second", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                var x = new Box(4);
                WriteLine(K.Rf2(ref x, ref b, 2) + b.V + x.V);
            }
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            """ + "\n" + SharedHelpers, "VIB004@6:28"];

        yield return ["a13-cur-ref-then-out", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                WriteLine(K.RfOut(ref b, out Box y, 2) + b.V + y.V);
            }
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            """ + "\n" + SharedHelpers, "VIB004@5:23"];

        yield return ["a32-cur-refret-later", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                K.Pass2(ref b, 2) = new Box(7);
                WriteLine(b.V);
            }
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            """ + "\n" + SharedHelpers, "VIB004@5:13"];

        yield return ["a33-cur-refret-later-reflocal", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                ref var r = ref K.Pass2(ref b, 2);
                r = new Box(7);
                WriteLine(b.V);
            }
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            """ + "\n" + SharedHelpers, "VIB004@5:29"];

        yield return ["a41-cur-ctor-ref-later", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                var h = new RHold(ref b, 2);
                WriteLine(h.K0 + b.V);
            }
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            """ + "\n" + SharedHelpers, "VIB004@5:23"];

        yield return ["a43-cur-instance-ref-later", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                var h = new Meth();
                WriteLine(h.Rf(ref b, 2) + b.V);
            }
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            """ + "\n" + SharedHelpers, "VIB004@6:20"];

        yield return ["a44-cur-generic-ref-later", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                WriteLine(K.RfG(ref b, new Box(9), 2) + b.V);
            }
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            """ + "\n" + SharedHelpers, "VIB004@5:21"];

        yield return ["a45-cur-ref-self-read-later", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                WriteLine(K.Rf(ref b, b.V) + b.V);
            }
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            """ + "\n" + SharedHelpers, "VIB004@5:20"];

        yield return ["a46-cur-switch-stmt-later", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            switch (m)
            {
                case Some<Box>(var b):
                    WriteLine(K.Rf(ref b, 2) + b.V);
                    break;
                default:
                    WriteLine(0);
                    break;
            }
            """ + "\n" + SharedHelpers, "VIB004@6:24"];

        yield return ["a48-cur-switch-expr-later", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            long r = m switch { Some<Box>(var b) => K.Rf(ref b, 2) + b.V, _ => 0 };
            WriteLine(r);
            """ + "\n" + SharedHelpers, "VIB004@3:46"];

        yield return ["a50-cur-is-and-cond-later", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b) && b.V > 0) WriteLine(K.Rf(ref b, 2) + b.V);
            """ + "\n" + SharedHelpers, "VIB004@3:54"];

        yield return ["a51-rvcur-ref-later", """
            Option<Box> o = Some(new Box(1));
            if (o.AsMut() is Some<Box>(var b)) WriteLine(K.Rf(ref b, 2) + b.V);
            """ + "\n" + SharedHelpers, "VIB004@2:51"];

        yield return ["a54-param-cursor-ref-later", """
            Option<Box> o = Some(new Box(1));
            WriteLine(G(o.AsMut()));
            static long G(OptionMut<Box> m)
            {
                if (m is Some<Box>(var b)) return K.Rf(ref b, 2) + b.V;
                return 0;
            }
            """ + "\n" + SharedHelpers, "VIB004@5:44"];

        yield return ["a56-cur-loop-ref-later", """
            Option<Box> o = Some(new Box(1));
            long s = 0;
            for (int i = 0; i < 3; i++)
            {
                var m = o.AsMut();
                if (m is Some<Box>(var b)) s += K.Rf(ref b, i) + b.V;
            }
            WriteLine(s);
            """ + "\n" + SharedHelpers, "VIB004@6:42"];

        yield return ["a63-cur-ref-later-node", """
            Option<Node> o = Some(new Node(1));
            var m = o.AsMut();
            if (m is Some<Node>(var n)) WriteLine(K.RfNode(ref n, 2) + n.V);
            """ + "\n" + SharedHelpers, "VIB004@3:48"];

        yield return ["a64-cur-nested-next-cursor", """
            var root = new Node(1);
            root.Next = Some(new Node(2));
            Option<Node> o = Some(root);
            var m = o.AsMut();
            if (m is Some<Node>(var n))
            {
                var m2 = n.Next.AsMut();
                if (m2 is Some<Node>(var c)) WriteLine(K.RfNode(ref c, 2) + c.V);
            }
            """ + "\n" + SharedHelpers, "VIB004@8:53"];

        yield return ["a65-cur-ref-later-in-expr-stmt", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                K.Rf(ref b, 2);
            }
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            """ + "\n" + SharedHelpers, "VIB004@5:10"];

        yield return ["b08-cur-branch-earlier-ref-later", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                WriteLine(K.Rf3(K.T(true) ? 1 : 2, ref b, 3) + b.V);
            }
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            """ + "\n" + SharedHelpers, "VIB004@5:40"];

        yield return ["b11-generic-cursor-ref-later", """
            Option<Box> o = Some(new Box(1));
            WriteLine(G(o.AsMut(), new Box(9)));
            static long G<T>(OptionMut<T> m, T n) where T : class
            {
                if (m is Some<T>(var b)) return K.RfG(ref b, n, 2);
                return 0;
            }
            """ + "\n" + SharedHelpers, "VIB004@5:43"];

        yield return ["b12-cur-ref-switch-arg", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                WriteLine(K.Rf(ref b, K.T(true) switch { true => 2, false => 3 }) + b.V);
            }
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            """ + "\n" + SharedHelpers, "VIB004@5:20"];

        yield return ["b13-cur-ref-andalso-arg", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                WriteLine(RfB(ref b, K.T(true) && K.T(false)) + b.V);
            }
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            static long RfB(ref Box a, bool c) { a = new Box(9); return c ? 2 : 3; }
            """ + "\n" + SharedHelpers, "VIB004@5:19"];

        yield return ["b14-cur-while-ref-later", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            long s = 0;
            int i = 0;
            while (i < 2 && m is Some<Box>(var b)) { s += K.Rf(ref b, i) + b.V; i++; }
            WriteLine(s);
            """ + "\n" + SharedHelpers, "VIB004@5:52"];

        yield return ["b15-cur-ref-later-vbox", """
            Option<VBox> o = Some(new VBox([1, 2]));
            var m = o.AsMut();
            if (m is Some<VBox>(var vb)) WriteLine(RfVB(ref vb, 2) + vb.Items.Count);
            static long RfVB(ref VBox a, long v) { a = new VBox([7, 8, 9]); return v; }
            """ + "\n" + SharedHelpers, "VIB004@3:45"];

        yield return ["b16-cur-ref-three-args", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                WriteLine(Rf4(ref b, 1, 2) + b.V);
            }
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            static long Rf4(ref Box a, long u, long v) { a = new Box(9); return u + v; }
            """ + "\n" + SharedHelpers, "VIB004@5:19"];

        yield return ["b17-cur-ternary-pattern-ref-later", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            WriteLine(m is Some<Box>(var b) ? K.Rf(ref b, 2) + b.V : 0);
            """ + "\n" + SharedHelpers, "VIB004@3:40"];

        yield return ["c05-heapfield-cursor-ref-later", """
            var t = new Tree5();
            t.Root = Some(new Node(1));
            var m = t.Root.AsMut();
            if (m is Some<Node>(var n)) WriteLine(K.RfNode(ref n, 2) + n.V);
            sealed class Tree5 { public Option<Node> Root = None; }
            """ + "\n" + SharedHelpers, "VIB004@4:48"];

        yield return ["c06-reflocal-cursor-ref-later", """
            Option<Node> a = Some(new Node(1));
            ref Option<Node> rx = ref a;
            var m = rx.AsMut();
            if (m is Some<Node>(var k)) WriteLine(K.RfNode(ref k, 2) + k.V);
            """ + "\n" + SharedHelpers, "VIB004@4:48"];

        yield return ["c09-cur-ref-later-in-mut-method", """
            var w = new W9();
            WriteLine(w.Run());
            sealed class W9
            {
                public Option<Box> O = Some(new Box(1));
                [Mut] public long Run()
                {
                    var m = O.AsMut();
                    if (m is Some<Box>(var b)) return K.Rf(ref b, 2) + b.V;
                    return 0;
                }
            }
            """ + "\n" + SharedHelpers, "VIB004@9:48"];

        // Rows added from the plan reviews (Opus P2-1 / P3-3, Fable F1 / F3 / F4); values measured by the reviewers and re-measured here.
        yield return ["p22-refret-field-write", """
            Option<Box> o = Some(new Box(1));
            var spare = new Box(4);
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                K.Pass2(ref b, 2).V = 5;
                WriteLine(b.V);
            }
            WriteLine(K.V(in o) + spare.V);
            """ + "\n" + SharedHelpers, "VIB004@6:13"];

        yield return ["p77-refret-nested-later", """
            Option<Box> o = Some(new Box(1));
            var spare = new Box(4);
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                WriteLine(K.Rf(ref spare, K.Pass2(ref b, 2).V) + b.V);
            }
            WriteLine(K.V(in o) + spare.V);
            """ + "\n" + SharedHelpers, "VIB004@6:39"];

        yield return ["q1g-assign-new-then-ref", """
            Option<Box> o = Some(new Box(1));
            var spare = new Box(4);
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                b = new Box(7);
                WriteLine(K.Rf(ref b, 2) + b.V);
            }
            WriteLine(K.V(in o) + spare.V);
            """ + "\n" + SharedHelpers, "VIB004@7:20"];

        yield return ["xa17-refret-compound", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                K.Pass2(ref b, 2).V += 1;
                WriteLine(b.V);
            }
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            """ + "\n" + SharedHelpers, "VIB004@5:13"];

        yield return ["xq21-new-then-ref-later", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                b = new Box(7);
                WriteLine(K.Rf(ref b, 2) + b.V);
            }
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            """ + "\n" + SharedHelpers, "VIB004@6:20"];
    }

    // R2 single-argument / last-position / out twins, R4 user ref locals, R5 assignment and move, R6 shared bindings, R7 N138 reject controls: unchanged.
    public static IEnumerable<object[]> UnchangedRejectRows()
    {
        yield return ["d05-n139-optmut-ref-binding-single-arg", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b)) WriteLine(Rf1(ref b) + b.V);
            static long Rf1(ref Box a) { a = new Box(9); return 2; }
            """ + "\n" + SignoffHelpers, "VIB004@3:42"];

        yield return ["a05-cur-ref-single", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                WriteLine(K.Rf1(ref b) + b.V);
            }
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            """ + "\n" + SharedHelpers, "VIB004@5:21"];

        yield return ["a08-cur-ref-last", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                WriteLine(K.RfLast(2, ref b) + b.V);
            }
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            """ + "\n" + SharedHelpers, "VIB004@5:27"];

        yield return ["a42-cur-ctor-ref-single", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                var h = new RHold(ref b);
                WriteLine(h.K0 + b.V);
            }
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            """ + "\n" + SharedHelpers, "VIB004@5:23"];

        yield return ["a47-cur-switch-stmt-single", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            switch (m)
            {
                case Some<Box>(var b):
                    WriteLine(K.Rf1(ref b) + b.V);
                    break;
                default:
                    WriteLine(0);
                    break;
            }
            """ + "\n" + SharedHelpers, "VIB004@6:25"];

        yield return ["a49-cur-switch-expr-single", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            long r = m switch { Some<Box>(var b) => K.Rf1(ref b) + b.V, _ => 0 };
            WriteLine(r);
            """ + "\n" + SharedHelpers, "VIB004@3:47"];

        yield return ["a52-rvcur-ref-single", """
            Option<Box> o = Some(new Box(1));
            if (o.AsMut() is Some<Box>(var b)) WriteLine(K.Rf1(ref b) + b.V);
            """ + "\n" + SharedHelpers, "VIB004@2:52"];

        yield return ["b09-cur-branch-earlier-ref-last", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                WriteLine(K.RfLast(K.T(true) ? 1 : 2, ref b) + b.V);
            }
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            """ + "\n" + SharedHelpers, "VIB004@5:43"];

        yield return ["a31-cur-refret-single", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                K.Pass(ref b) = new Box(7);
                WriteLine(b.V);
            }
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            """ + "\n" + SharedHelpers, "VIB004@5:12"];

        yield return ["c10-cur-in-then-ref-args", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                WriteLine(InRf(in b, ref b));
            }
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            static long InRf(in Box a, ref Box c) { c = new Box(9); return a.V; }
            """ + "\n" + SharedHelpers, "VIB002@5:26 VIB004@5:26"];

        yield return ["a14-cur-ref-then-out-binding", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                var x = new Box(4);
                WriteLine(K.RfOut(ref x, out b, 2) + b.V + x.V);
            }
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            """ + "\n" + SharedHelpers, "VIB004@6:30"];

        yield return ["a15-cur-out-later", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                WriteLine(K.Out(out b, 2) + b.V);
            }
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            """ + "\n" + SharedHelpers, "VIB004@5:21"];

        yield return ["a16-cur-out-single", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                WriteLine(K.Out1(out b) + b.V);
            }
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            """ + "\n" + SharedHelpers, "VIB004@5:22"];

        yield return ["c03-rvcur-out-later", """
            Option<Box> o = Some(new Box(1));
            if (o.AsMut() is Some<Box>(var b)) WriteLine(K.Out(out b, 2) + b.V);
            """ + "\n" + SharedHelpers, "VIB004@2:52"];

        yield return ["a29-cur-user-ref-local-write", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                ref var r = ref b;
                r = new Box(7);
                WriteLine(b.V);
            }
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            """ + "\n" + SharedHelpers, "VIB004@5:13"];

        yield return ["a30-cur-user-ref-local-pass", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                ref var r = ref b;
                WriteLine(K.Rf(ref r, 2));
            }
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            """ + "\n" + SharedHelpers, "VIB004@5:13"];

        yield return ["a24-cur-assign-move", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                var x = new Box(7);
                b = x;
                WriteLine(b.V);
            }
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            """ + "\n" + SharedHelpers, "VIB004@6:5"];

        yield return ["b01-cur-assign-cond-calls", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                b = K.T(true) ? K.Mk(7) : K.Mk(8);
                WriteLine(b.V);
            }
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            """ + "\n" + SharedHelpers, "VIB004@5:5"];

        yield return ["b02-cur-assign-call-branch-arg", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                b = K.Mk(K.T(true) ? 7 : 8);
                WriteLine(b.V);
            }
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            """ + "\n" + SharedHelpers, "VIB004@5:5"];

        yield return ["c04-rvcur-assign-move", """
            Option<Box> o = Some(new Box(3));
            var x = new Box(7);
            if (o.AsMut() is Some<Box>(var b)) { b = x; WriteLine(b.V); }
            WriteLine(o.Unwrap().V);
            """ + "\n" + SharedHelpers, "VIB004@3:38"];

        yield return ["a26-cur-move-arg", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                K.Eat(b);
            }
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            """ + "\n" + SharedHelpers, "VIB005@5:11"];

        yield return ["a27-cur-move-arg-later", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                WriteLine(K.Eat2(b, 2));
            }
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            """ + "\n" + SharedHelpers, "VIB005@5:22"];

        yield return ["e01-oref-ref-later", """
            Option<Box> o = Some(new Box(1));
            var r0 = o.AsRef();
            if (r0 is Some<Box>(var b))
            {
                WriteLine(K.Rf(ref b, 2) + b.V);
            }
            """ + "\n" + SharedHelpers, "VIB004@5:20"];

        yield return ["e02-oref-ref-single", """
            Option<Box> o = Some(new Box(1));
            var r0 = o.AsRef();
            if (r0 is Some<Box>(var b))
            {
                WriteLine(K.Rf1(ref b) + b.V);
            }
            """ + "\n" + SharedHelpers, "VIB004@5:21"];

        yield return ["e07-oref-duo-ref-later", """
            Option<Duo> o = Some(new Duo(new Box(1), new Box(2)));
            var r0 = o.AsRef();
            if (r0 is Some<Duo>(var d))
            {
                WriteLine(K.RfDuo(ref d, 2) + d.Sum());
            }
            """ + "\n" + SharedHelpers, "VIB004@5:23"];

        yield return ["e12-oref-duo-ref-single", """
            Option<Duo> o = Some(new Duo(new Box(1), new Box(2)));
            var r0 = o.AsRef();
            if (r0 is Some<Duo>(var d))
            {
                WriteLine(K.RfDuo1(ref d) + d.Sum());
            }
            """ + "\n" + SharedHelpers, "VIB004@5:24"];

        yield return ["e14-oref-vec-ref-later", """
            Option<Vec<int>> o = Some<Vec<int>>([1, 2]);
            var r0 = o.AsRef();
            if (r0 is Some<Vec<int>>(var v))
            {
                WriteLine(K.RfVec(ref v, 2) + v.Count);
            }
            """ + "\n" + SharedHelpers, "VIB004@5:23"];

        yield return ["f01-optplace-ref-later", """
            Option<Box> o = Some(new Box(1));
            if (o is Some<Box>(var b)) WriteLine(K.Rf(ref b, 2) + b.V);
            """ + "\n" + SharedHelpers, "VIB004@2:43"];

        yield return ["f02-optplace-ref-single", """
            Option<Box> o = Some(new Box(1));
            if (o is Some<Box>(var b)) WriteLine(K.Rf1(ref b) + b.V);
            """ + "\n" + SharedHelpers, "VIB004@2:44"];

        yield return ["f08-resplace-ok-ref-later", """
            Result<Box, int> r = Ok(new Box(1));
            if (r is Ok<Box>(var b)) WriteLine(K.Rf(ref b, 2) + b.V);
            """ + "\n" + SharedHelpers, "VIB004@2:41"];

        yield return ["f10-heapfield-opt-ref-later", """
            var n = new Node(1);
            n.Next = Some(new Node(2));
            if (n.Next is Some<Node>(var c)) WriteLine(K.RfNode(ref c, 2) + c.V);
            """ + "\n" + SharedHelpers, "VIB004@3:53"];

        yield return ["n17-ref-moved-single", """
            var x = new Box(1);
            K.Eat(x);
            x = K.ReRef(ref x);
            WriteLine(x.V);
            """ + "\n" + SharedHelpers, "VIB001@3:13"];

        yield return ["n20-two-out-same", """
            Box x;
            x = K.Re3(out x, out x);
            WriteLine(x.V);
            """ + "\n" + SharedHelpers, "VIB002@2:18"];

        yield return ["n47-heap-field-self", """
            var h = new Holder(new Box(7));
            h.B = K.Re(out h.B);
            WriteLine(h.B.V);
            """ + "\n" + SharedHelpers, "VIB003@2:12"];

        yield return ["n48-heap-field-self-later", """
            var h = new Holder(new Box(7));
            h.B = K.Re2(out h.B, 2);
            WriteLine(h.B.V);
            """ + "\n" + SharedHelpers, "VIB003@2:13"];

        yield return ["n49-reflocal-dest-out-local", """
            var x = new Box(1);
            ref var r = ref x;
            r = K.Re(out x);
            WriteLine(x.V);
            """ + "\n" + SharedHelpers, "VIB003@3:10"];

        yield return ["n51-reflocal-dest-out-reflocal", """
            var x = new Box(1);
            ref var r = ref x;
            r = K.Re(out r);
            WriteLine(x.V);
            """ + "\n" + SharedHelpers, "VIB003@3:10"];

        yield return ["n52-reflocal-dest-out-reflocal-later", """
            var x = new Box(1);
            ref var r = ref x;
            r = K.Re2(out r, 2);
            WriteLine(x.V);
            """ + "\n" + SharedHelpers, "VIB003@3:11"];

        yield return ["n58-assign-expr-used", """
            Box x;
            WriteLine((x = K.Re(out x)).V);
            WriteLine(x.V);
            """ + "\n" + SharedHelpers, "VIB001@3:11"];

        yield return ["n69-class-this-field", """
            var c = new C69(new Box(1));
            c.M();
            WriteLine(c.A.V);
            sealed class C69(Box a) { public Box A = a; [Mut] public void M() { A = K.Re(out A); } }
            """ + "\n" + SharedHelpers, "VIB003@4:78"];

        yield return ["n71-duo-partial-moved", """
            var d = new Duo(new Box(7), new Box(8));
            K.Eat(d.A);
            d = K.ReDuo(out d);
            WriteLine(d.Sum());
            """ + "\n" + SharedHelpers, "VIB005@2:7"];

        yield return ["n75-ref-maybe-moved-later", """
            var x = new Box(1);
            if (K.T(false)) K.Eat(x);
            x = K.ReRef2(ref x, 2);
            WriteLine(x.V);
            """ + "\n" + SharedHelpers, "VIB001@3:14"];

        yield return ["j03-refret-out-self-copy", """
            Box x;
            var y = new Box(5);
            x = K2.PassOut(out x, ref y);
            WriteLine(x.V);
            static class K2
            {
                public static ref Box PassOut(out Box a, ref Box b) { a = new Box(2); return ref b; }
            }
            """ + "\n" + SharedHelpers, "VIB005@3:5"];
    }

    // R3: already-rejected programs that gain `VIB004` or one more `VIB004` location (ruling Q2 = a).
    public static IEnumerable<object[]> LargerDiagnosticSetRows()
    {
        yield return ["a60-cur-linear-ref-later", """
            Option<Res> o = Some(new Res(1));
            var m = o.AsMut();
            if (m is Some<Res>(var r)) WriteLine(RfRes(ref r, 2));
            static long RfRes(ref Res a, long v) { return v + a.Id; }
            """ + "\n" + SharedHelpers, "VIB004@3:44 VIB006@1:1 VIB006@2:9 VIB006@3:5 VIB006@4:27"];

        yield return ["c01-cur-linear-ref-single", """
            Option<Res> o = Some(new Res(1));
            var m = o.AsMut();
            if (m is Some<Res>(var r)) WriteLine(RfRes1(ref r));
            static long RfRes1(ref Res a) { return 2 + a.Id; }
            """ + "\n" + SharedHelpers, "VIB004@3:45 VIB006@1:1 VIB006@2:9 VIB006@3:5 VIB006@4:28"];

        yield return ["b07-cur-ref-nested-same", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                WriteLine(K.Rf(ref b, K.Rf(ref b, 1)) + b.V);
            }
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            """ + "\n" + SharedHelpers, "VIB003@5:32 VIB004@5:20 VIB004@5:32"];

        yield return ["c02-cur-ref-nested-single-inner", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                WriteLine(K.Rf(ref b, K.Rf1(ref b)) + b.V);
            }
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            """ + "\n" + SharedHelpers, "VIB003@5:33 VIB004@5:20 VIB004@5:33"];

        yield return ["k05-cur-switch-when-ref-later", """
            Option<Box> o = Some(new Box(1));
            var m = o.AsMut();
            switch (m)
            {
                case Some<Box>(var b) when b.V > 0:
                    WriteLine(K.Rf(ref b, 2) + b.V);
                    break;
                default:
                    WriteLine(0);
                    break;
            }
            WriteLine(o is Some<Box>(var z) ? z.V : -1);
            """ + "\n" + SharedHelpers, "VIB003@5:10 VIB004@6:24"];

        // Rows added from the plan reviews (Opus P2-1 / P3-3, Fable F1 / F3 / F4); values measured by the reviewers and re-measured here.
        yield return ["xe11-result-ok-ref-later", """
            Result<Box, int> r = Ok(new Box(1));
            if (r is Ok<Box>(var b))
            {
                WriteLine(K.Rf(ref b, K.T(true) ? 2 : 3) + b.V);
            }
            """ + "\n" + SharedHelpers, "VIB004@4:20 VIB004@4:24"];

        yield return ["p36-ref-b-and-ref-bV", """
            Option<Box> o = Some(new Box(1));
            var spare = new Box(4);
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                int q = 0;
                WriteLine(K.RfRI(ref b, ref b.V) + q);
            }
            WriteLine(K.V(in o) + spare.V);
            """ + "\n" + SharedHelpers, "VIB002@7:29 VIB004@7:22"];

        yield return ["p68-later-interp-string", """
            Option<Box> o = Some(new Box(1));
            var spare = new Box(4);
            var m = o.AsMut();
            if (m is Some<Box>(var b))
            {
                WriteLine(KS.RfS(ref b, $"x{b.V}") + b.V);
            }
            WriteLine(K.V(in o) + spare.V);
            static class KS { public static long RfS(ref Box a, string s) { a = new Box(9); return 2; } }
            """ + "\n" + SharedHelpers, "VIB000@6:29 VIB004@6:22"];
    }

    [Theory]
    [MemberData(nameof(SelfAssignFromOutFixedRows))]
    public Task SelfAssignFromOut_Stage0AsanLsanCleanAtO0AndO3(string shape, string source, string expectedOut, int expectedExit, string expectedErr) =>
        AssertStage0CleanAsync(shape, source, expectedOut, expectedExit, expectedErr);

    [Theory]
    [MemberData(nameof(SelfAssignControlRows))]
    public Task SelfAssignControls_Stage0AsanLsanCleanAtO0AndO3(string shape, string source, string expectedOut, int expectedExit, string expectedErr) =>
        AssertStage0CleanAsync(shape, source, expectedOut, expectedExit, expectedErr);

    [Theory]
    [MemberData(nameof(CursorBindingControlRows))]
    public Task CursorBindingControls_Stage0AsanLsanCleanAtO0AndO3(string shape, string source, string expectedOut, int expectedExit, string expectedErr) =>
        AssertStage0CleanAsync(shape, source, expectedOut, expectedExit, expectedErr);

    [Theory]
    [MemberData(nameof(RefOnCursorBindingWithLaterArgsRows))]
    public Task RefOnCursorBindingWithLaterArgs_Rejected(string shape, string source, string expected) =>
        AssertRoslynDiagnosticsAsync(shape, source, expected);

    [Theory]
    [MemberData(nameof(UnchangedRejectRows))]
    public Task UnchangedRejects_Stage0AndAnalyzerMatch(string shape, string source, string expected) =>
        AssertRoslynDiagnosticsAsync(shape, source, expected);

    [Theory]
    [MemberData(nameof(LargerDiagnosticSetRows))]
    public Task LargerDiagnosticSets_Stage0AndAnalyzerMatch(string shape, string source, string expected) =>
        AssertRoslynDiagnosticsAsync(shape, source, expected);

    // Same as Round12SwitchGuardBorrowTests.AssertRoslynIdsAsync, but the sorted, distinct `ID@line:column` lists of Stage-0
    // and of the Analyzer must both equal `expected` (space-separated, ordinal order): this pins CLI = Analyzer on position
    // and is what tells one location from two on a program whose ID set does not change.
    private static async Task AssertRoslynDiagnosticsAsync(string shape, string source, string expected)
    {
        string dir = Path.Combine(Path.GetTempPath(), $"vibranium-r12-n139n138-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            string path = Path.Combine(dir, "Program.cs");
            File.WriteAllText(path, source, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            var compilation = VibraniumCompilerDriver.CreateCompilationFromPath(path, "Round12N139N138", includeStd: true);
            var csharp = compilation.GetDiagnostics().Where(d => d.Severity >= DiagnosticSeverity.Warning).ToArray();
            Assert.True(csharp.Length == 0, $"{shape}: unexpected C# diagnostics:\n" + string.Join("\n", csharp.Select(d => d.ToString())));

            var stage0 = VibraniumFrontend.CompileAndCheck(compilation).Diagnostics;
            var analyzer = await compilation
                .WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new VibraniumDiagnosticAnalyzer()))
                .GetAnalyzerDiagnosticsAsync();

            string[] stage0Actual = stage0.Select(d => $"{d.Id}@{d.Span.Line}:{d.Span.Column}")
                .Distinct().Order(StringComparer.Ordinal).ToArray();
            string[] analyzerActual = analyzer.Select(d =>
                {
                    var position = d.Location.GetLineSpan().StartLinePosition;
                    return $"{d.Id}@{position.Line + 1}:{position.Character + 1}";
                })
                .Distinct().Order(StringComparer.Ordinal).ToArray();
            Assert.True(string.Join(" ", stage0Actual) == expected,
                $"{shape}: Stage-0 reported [{string.Join(" ", stage0Actual)}], expected [{expected}]:\n" + string.Join("\n", stage0.Select(d => d.ToString())));
            Assert.True(string.Join(" ", analyzerActual) == expected,
                $"{shape}: Analyzer reported [{string.Join(" ", analyzerActual)}], expected [{expected}]:\n" + string.Join("\n", analyzer.Select(d => d.ToString())));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    // Copy of Round12OutLeakTests.AssertStage0CleanAsync and RunProcess (private there): no C# diagnostics; Stage-0 and the
    // Analyzer accept; the managed run gives the expected exit, stdout and stderr; `opt-18 -passes=verify` exits 0; clang-18
    // -O0 and -O3 with -fsanitize=address,leak, run with ASAN_OPTIONS=detect_leaks=1:halt_on_error=1, equal the managed run.
    private static async Task AssertStage0CleanAsync(
        string shape,
        string source,
        string expectedOut,
        int expectedExit = 0,
        string expectedErr = "")
    {
        string temp = Path.Combine(Path.GetTempPath(), $"vibranium-r12-n139n138-{Guid.NewGuid():N}");
        Directory.CreateDirectory(temp);
        try
        {
            string src = Path.Combine(Round11AuditAssertions.RepoRoot, "src");
            string path = Path.Combine(temp, "Program.cs");
            File.WriteAllText(path, source, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

            var compilation = VibraniumCompilerDriver.CreateCompilationFromPath(path, "Round12N139N138", includeStd: true, sysroot: src);
            var csharp = compilation.GetDiagnostics().Where(d => d.Severity >= DiagnosticSeverity.Warning).ToArray();
            Assert.True(csharp.Length == 0, $"{shape}: unexpected C# diagnostics:\n" + string.Join("\n", csharp.Select(d => d.ToString())));

            var stage0Diags = VibraniumFrontend.CompileAndCheck(compilation).Diagnostics;
            Assert.True(stage0Diags.Count == 0, $"{shape}: Stage-0 rejected:\n" + string.Join("\n", stage0Diags.Select(d => d.ToString())));

            var analyzerDiags = await compilation
                .WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new VibraniumDiagnosticAnalyzer()))
                .GetAnalyzerDiagnosticsAsync();
            Assert.True(analyzerDiags.Length == 0, $"{shape}: Analyzer rejected:\n" + string.Join("\n", analyzerDiags.Select(d => d.ToString())));

            string managedDll = Path.Combine(temp, "Round12N139N138Managed.dll");
            string bootstrap = Path.Combine(src, "Vibranium.Core", "Bootstrap", "VibraniumAppBootstrap.cs");
            var managedCompilation = compilation.AddSyntaxTrees(CSharpSyntaxTree.ParseText(
                File.ReadAllText(bootstrap),
                new CSharpParseOptions(LanguageVersion.CSharp15),
                path: bootstrap));
            var emit = managedCompilation.Emit(managedDll);
            Assert.True(emit.Success, $"{shape}: managed emit failed:\n" + string.Join("\n", emit.Diagnostics));

            File.Copy(typeof(Option<>).Assembly.Location, Path.Combine(temp, "Vibranium.Core.dll"));
            File.Copy(typeof(Std.StringBuf).Assembly.Location, Path.Combine(temp, "Vibranium.Std.dll"));
            File.WriteAllText(Path.Combine(temp, "Round12N139N138Managed.runtimeconfig.json"), """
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

