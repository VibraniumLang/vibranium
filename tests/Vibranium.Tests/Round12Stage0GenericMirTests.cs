using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Vibranium.Backend.Llvm;
using Vibranium.Compiler.Core;
using Vibranium.Frontend.Roslyn;
using Xunit;

namespace Vibranium.Tests;

// roslyn-generic-mir MR 1 (RC-1, RC-2, RC-3): Stage-0 identity of closed generic members and of local-function type
// parameters. Every row runs Round11AuditAssertions.AssertDifferential, i.e. .NET 11 == Stage-0 -O0/-O3 (plain and
// ASan/LSan) with `opt-18 -passes=verify`, and the vib-self IR on top unless a row is marked self-unasserted.
//   RC-1  N140 silent wrong output: two overloads of a constructed owner (or two generic overloads with the same type
//         arguments) shared one closed MIR key, so one body ran for both.
//   RC-2  "Missing MIR function signature": SubstituteMethod dropped the call's method type arguments on a closed owner.
//   RC-3  "Missing MIR function signature" / clang type mismatch: local-function type parameters differ per SemanticModel.
// MR 2 (RC-4, plus follow-up F-b): a local function in a generic scope is instantiated per closed context.
//   RC-4  `ld` undefined reference / clang type mismatch: a local function of a generic type or generic method was keyed by its
//         OPEN parent (C<T>.Run()@N.L()), so no closed instance was lowered, or it was lowered with the enclosing T still open.
//   F-b   an uninstantiated copy of a static local function in a generic method scope was still emitted and referenced open
//         callees (q40b); the main worklist no longer makes one, and the open analysis covers the definition.
public sealed class Round12Stage0GenericMirTests
{
    // a02: instance method and indexer of P<int> / P<long>.
    private const string A02 = """
        // this[T] vs this[int] and F(T) vs F(int) inside P<T>; from outside P<int> the non-generic declared signature wins the tie.
        var p = new P<int>(3);
        WriteLine(p.Get(3)); WriteLine(p.Lit()); WriteLine(p[3]); WriteLine(p.ViaT(3));
        var q = new P<long>(4L);
        WriteLine(q.Get(4L)); WriteLine(q.Lit()); WriteLine(q[4]); WriteLine(q[4L]); WriteLine(q.ViaT(4L));
        struct P<T> where T : unmanaged {
            public T V;
            public P(T v) { V = v; }
            public int this[T k] => 10;
            public int this[int k] => 20;
            public int F(T a) => 1;
            public int F(int a) => 2;
            public int Get(T x) => F(x);
            public int Lit() => F(1);
            public int ViaT(T x) => this[x] + this[1];
        }
        """;

    // a13: C# 14 operator += overloads T vs int.
    private const string A13 = """
        // C# 14 instance compound-assignment operator overloads (T vs int) selected on the open type.
        var a = new Acc<int>(); a.Run(5); WriteLine(a.Sum);
        var b = new Acc<long>(); b.Run(5L); WriteLine(b.Sum);
        WriteLine(H.Go(3)); WriteLine(H.Go((byte)3));
        class Acc<T> where T : unmanaged {
            public int Sum;
            [Mut] public void operator +=(T x) { Sum += 100; }
            [Mut] public void operator +=(int x) { Sum += x; }
            [Mut] public void Run(T x) { var me = new Acc<T>(); me += x; me += 7; Sum = me.Sum; }
        }
        static class H {
            public static int Go<T>(T x) where T : unmanaged { var a = new Acc<T>(); a += x; a += 1; a += 2; return a.Sum; }
        }
        """;

    // a14: constructor overloads P(T) / P(int).
    private const string A14 = """
        // Constructor overloads P(T) / P(int) / P(T, int) from generic bodies, explicit and target-typed new.
        WriteLine(H.G(5)); WriteLine(H.G(5L)); WriteLine(H.N(1)); WriteLine(H.N(true));
        struct P<T> where T : unmanaged {
            public int Tag;
            public P(T v) { Tag = 1; }
            public P(int v) { Tag = 2; }
            public P(T v, int w) { Tag = 3; }
        }
        struct B<T> { public int Tag; public B(T v) { Tag = 4; } public B(int a, int b) { Tag = 5; } }
        static class H {
            public static int G<T>(T x) where T : unmanaged {
                var a = new P<T>(x);
                P<T> b = new(7);
                P<T> c = new(x, 1);
                return a.Tag * 100 + b.Tag * 10 + c.Tag;
            }
            public static int N<T>(T x) { var a = new B<T>(x); B<T> b = new(1, 2); return a.Tag * 10 + b.Tag; }
        }
        """;

    // k01: primary-constructor generic struct, static F(T, int) vs F(int, T).
    private const string K01 = """
        // Primary-constructor parameters of a generic struct used in members with T/int overload ties.
        var p = new P<int>(5, 6); WriteLine(p.Go()); WriteLine(p.Lit()); WriteLine(p.Both());
        var q = new P<long>(5L, 6); WriteLine(q.Go()); WriteLine(q.Lit()); WriteLine(q.Both());
        struct P<T>(T v, int n) where T : unmanaged {
            public T V = v; public int N = n;
            static int F(T a) => 1;
            static int F(int a) => 2;
            static int F(T a, int b) => 30;
            static int F(int a, T b) => 40;
            public int Go() => F(V);
            public int Lit() => F(N);
            public int Both() => F(V, N) + F(N, V);
        }
        """;

    // k07: [Mut] Set(T) vs Set(int); the first discovery must not win.
    private const string K07 = """
        // [Mut] methods of a generic class mutating T-typed and closed fields; calls through instance overloads and static helpers.
        var c = new Cell<long>(5L); c.Set(9L); c.Set(4); WriteLine(c.Log); WriteLine(c.Get());
        var d = new Cell<int>(5); d.Set(9); WriteLine(d.Log); d.Twice(7); WriteLine(d.Log);
        sealed class Cell<T> where T : unmanaged {
            private T _v; public int Log;
            public Cell(T v) { _v = v; }
            [Mut] public void Set(T v) { _v = v; Log = Log * 10 + 1; }
            [Mut] public void Set(int v) { Log = Log * 10 + 2; }
            [Mut] public void Twice(T v) { Set(v); Set(3); Set(v); }
            public T Get() => _v;
        }
        """;

    // k08: instance Score(T) vs Score(int).
    private const string K08 = """
        // Result/Option helpers as instance members of a generic struct with overloads; IsErr/IsNone guards in instance context.
        var p = new Parser<int>(10); WriteLine(p.Run(Ok(5))); WriteLine(p.Run(Err(7))); WriteLine(p.Opt(Some(4))); WriteLine(p.Opt(None));
        var q = new Parser<long>(10L); WriteLine(q.Run(Ok(5L))); WriteLine(q.Opt(Some(4L)));
        struct Parser<T> where T : unmanaged {
            private T _seed;
            public Parser(T seed) { _seed = seed; }
            int Score(T v) => 1;
            int Score(int v) => 2;
            public int Run(Result<T, int> r) { if (r.IsErr(out var ok, out var err)) { return -err.Error * 10 - Score(err.Error); } return Score(ok) * 10 + Score(_seed); }
            public int Opt(Option<T> o) { if (o.IsNone(out var v)) { return -Score(0); } return Score(v) * 100 + Score(1); }
        }
        """;

    // k10: static Sel(T) vs Sel(int) vs Sel(long) at T = int and T = long.
    private const string K10 = """
        // const / static readonly-like members and static methods of a generic type used by its own instance and static members.
        WriteLine(G<int>.Sum(4)); WriteLine(G<long>.Sum(4L)); WriteLine(new G<int>().Inst(4));
        struct G<T> where T : unmanaged {
            public const int K = 7;
            static int Sel(T a) => K;
            static int Sel(int a) => K * 2;
            static int Sel(long a) => K * 3;
            public static int Sum(T x) => Sel(x) * 10000 + Sel(1) * 100 + Sel(1L);
            public int Inst(T x) => Sum(x) + Sel(K);
        }
        """;

    // g16: generic static Tag<U> on Cell<int>.
    private const string G16 = """
        // Guards inside instance methods of a generic class on its own Option<T> field via Take(), plus a generic instance method with its own type parameter.
        var c = new Cell<int>(5); WriteLine(c.TakeOr(9)); WriteLine(c.TakeOr(9)); WriteLine(c.Map(7L));
        class Cell<T> where T : unmanaged {
            public Option<T> Slot;
            public Cell(T v) { Slot = Some(v); }
            static int Tag<U>(U a) => 1;
            static int Tag(int a) => 2;
            [Mut] public T TakeOr(T alt) { if (Slot.Take().IsNone(out var v)) { return alt; } return v; }
            public int Map<U>(U other) where U : unmanaged { Option<U> o = Some(other); if (o.IsNone(out var w)) { return 0; } return Tag(w) * 10 + Tag(3); }
        }
        """;

    // t06: generic static Tag<U> on Stack<int>.
    private const string T06 = """
        // Generic class with static generic factory, instance generic method, property and indexer overloads; calls through this, through a local and through the type name.
        var s = Stack<int>.Of(3); WriteLine(s.Peek()); WriteLine(s.Map(4L)); WriteLine(s[0]); WriteLine(s[0L]); WriteLine(Stack<long>.Of(9L).Map(1));
        class Stack<T> where T : unmanaged {
            public Vec<T> Items;
            public Stack() { Items = []; }
            static int Tag<U>(U a) => 1;
            static int Tag(int a) => 2;
            static int Tag(T a, int pad) => 3;
            public static Stack<T> Of(T x) { var s = new Stack<T>(); s.Push(x); s.Push(x); return s; }
            [Mut] public void Push(T x) { Items.Add(x); }
            public int Peek() => Tag(Items[^1]) * 10 + Tag(Items.Count);
            public int Map<U>(U other) where U : unmanaged => Tag(other) * 100 + Tag(Items[0], 0) * 10 + Tag(1);
            public int this[int i] => 40 + Tag(Items[i]);
            public int this[long i] => 50;
        }
        """;

    // m09: F<U> / G<U>(T, U) vs (U, T) on M<int>.
    private const string M09 = """
        // Classic N119 shape: F<U>(T,U) vs F<U>(U,T) inside M<T>, called from a generic instance method with all types equal at run time.
        var m = new M<int>(); WriteLine(m.Call(1, 2)); WriteLine(m.Call(1, 2L)); var n = new M<long>(); WriteLine(n.Call(1L, 2L));
        struct M<T> where T : unmanaged {
            public int F<U>(T a, U b) where U : unmanaged => 1;
            public int F<U>(U a, T b, int pad) where U : unmanaged => 2;
            public int G<U>(T a, U b) where U : unmanaged => 3;
            public int G<U>(U a, T b) where U : unmanaged => 4;
            public int Call<V>(T t, V v) where V : unmanaged => F(t, v) * 1000 + F(v, t, 0) * 100 + G(t, v) * 10 + G(v, t);
        }
        """;

    // k04: explicit owner and method type arguments, Tag<Bb>(A, Bb) vs Tag(A, int) vs Tag(int, A).
    private const string K04 = """
        // Explicit type arguments mixing the owner's T, the method's U and closed types.
        WriteLine(B<int>.Run<long>(1, 2L)); WriteLine(B<long>.Run<int>(1L, 2)); WriteLine(B<byte>.Run<byte>((byte)1, (byte)2));
        static class K<A> where A : unmanaged {
            public static int Tag<Bb>(A a, Bb b) where Bb : unmanaged => 1;
            public static int Tag(A a, int b) => 2;
            public static int Tag(int a, A b) => 3;
        }
        static class B<T> where T : unmanaged {
            public static int Run<U>(T t, U u) where U : unmanaged {
                int a = K<T>.Tag<U>(t, u);
                int b = K<T>.Tag(t, 5);
                int c = K<U>.Tag(5, u);
                int d = K<int>.Tag<T>(5, t);
                int e = K<long>.Tag(5L, 5);
                return a * 10000 + b * 1000 + c * 100 + d * 10 + e;
            }
        }
        """;

    // k13: Take<U>(P<U>, long) on P<int>.
    private const string K13 = """
        // Copy semantics of an unmanaged generic struct: this-copies, by-value passing and overloads on P<T> vs P<int>.
        var p = new P<int>(3); WriteLine(p.Run()); var q = new P<long>(3L); WriteLine(q.Run());
        struct P<T> where T : unmanaged {
            public T V; public int N;
            public P(T v) { V = v; N = 0; }
            static int Take(P<T> p) => 1;
            static int Take(P<int> p, int extra) => 2;
            static int Take<U>(P<U> p, long extra) where U : unmanaged => 3;
            public int Run() { P<T> copy = this; copy.N = 5; return Take(this) * 1000 + Take(copy, 1L) * 100 + Take(new P<int>(1), 1) * 10 + N + copy.N; }
        }
        """;

    // a07: generic static local functions, top level and in a generic method.
    private const string A07 = """
        // Generic static local functions: at top level and inside a generic method (not using the outer T), with explicit and inferred type arguments.
        WriteLine(Run(1)); WriteLine(H.Call(2)); WriteLine(H.Call(2L));
        static int Run(int a) {
            static int F<U>(U x) => 1;
            return F(a) * 10 + F<long>(3L);
        }
        static class H {
            static int W<U>(U y) => 7;
            static int W(int y) => 8;
            public static int Call<T>(T x) where T : unmanaged {
                static int L<U>(U y) where U : unmanaged => W(y) * 10 + W(1);
                return L(x) * 100 + L<int>(3);
            }
        }
        """;

    // k03: generic static local functions nested in a generic method.
    private const string K03 = """
        // Static generic local functions (own U) inside a generic method (own T), calling overloaded helpers of another type.
        WriteLine(H.Run(3)); WriteLine(H.Run(3L)); WriteLine(H.Run(true));
        static class K {
            public static int Pick(int a) => 1;
            public static int Pick<V>(V a) => 2;
            public static int Pick<V>(V a, V b) => 3;
            public static int Pick(int a, long b) => 4;
        }
        static class H {
            public static int Run<T>(T x) where T : unmanaged {
                static int L<U>(U u) where U : unmanaged => K.Pick(u) * 10 + K.Pick(7);
                static int M<U>(U u, int i) where U : unmanaged { static int N<W>(W w) where W : unmanaged => K.Pick(w, w) + K.Pick(1, 2L); return N(u) * 100 + N(i); }
                return L(x) * 10000 + L(5) * 100 + M(x, 1) % 100 + M(x, 1) / 100 * 1000000;
            }
        }
        """;

    // c01: generic static local function in a non-generic class.
    private const string C01 = """
        WriteLine(new C().Run());
        class C { int F(int x) => 3; static int F<U>(U x) => 9; public int Run() { static int L<V>(V v) => F(v); return L(5); } }
        """;

    // c02: generic static local function in a generic method.
    private const string C02 = """
        WriteLine(new C().Run(5L));
        class C { int F(int x) => 3; static int F<U>(U x) => 9; public int Run<T>(T t) where T : unmanaged { static int L<V>(V v) => F(v); return L(t); } }
        """;

    // Authored (swap_type_parameter_names): at <int, int>, the two declarations differ by type-parameter position, not by displayed parameter names.
    private const string SWAP = """
        WriteLine(G<int, int>(1, 2) * 10 + H<int, int>(3, 4));
        static int G<X, Y>(X x, Y y) => K.F<X, Y>(x, y);
        static int H<X, Y>(Y y, X x) => K.F<X, Y>(y, x);
        static class K
        {
            public static int F<A, B>(A a, B b) => 1;
            public static int F<B, A>(A a, B b) => 2;
        }
        """;

    // A method type parameter and a global enum have the same source name.
    private const string GLOBAL_TYPE_PARAMETER_NAME = """
        WriteLine(H.Run(Token.One, Token.One));
        enum Token { One }
        static class H {
            static int Pick<Token>(Token x) where Token : unmanaged => 1;
            static int Pick<Token>(global::Token x) where Token : unmanaged => 2;
            public static int Run<X>(X a, Token b) where X : unmanaged =>
                10 * Pick<X>(a) + Pick<X>(b);
        }
        """;

    // An escaped enum name must not share a key with the built-in int.
    private const string KEYWORD_ENUM_NAME = """
        WriteLine(G<@int>.Run(@int.One));
        enum @int { One }
        struct G<T> where T : unmanaged {
            static int Pick(T x) => 1;
            static int Pick(int x) => 2;
            public static int Run(T x) => 10 * Pick(x) + Pick(3);
        }
        """;

    // Distinct raw keys with the same shortened LLVM symbol (48-character prefix and hash f2e85ff0).
    private const string SHORTENED_SYMBOL_COLLISION = """
        WriteLine(LongGenericOwnerForTestingStableFunctionIdentity<@int>.F26326701());
        WriteLine(LongGenericOwnerForTestingStableFunctionIdentity<@int>.F5b73ee9a());

        enum @int { One }
        static class LongGenericOwnerForTestingStableFunctionIdentity<T>
        {
            public static int F26326701() => 1;
            public static int F5b73ee9a() => 2;
        }
        """;

    private const string SHORTENED_CLASS_COLLISION = """
        using var a = new LongGenericOwnerForTestingStableFunctionIdentity<@int, Ef6dd2cde>();
        using var b = new LongGenericOwnerForTestingStableFunctionIdentity<@int, Eff5ddb89>();

        enum @int { One }
        enum Ef6dd2cde { One }
        enum Eff5ddb89 { One }
        sealed class LongGenericOwnerForTestingStableFunctionIdentity<T, U> : System.IDisposable
            where T : unmanaged where U : unmanaged
        {
            public void Dispose() => WriteLine(7);
        }
        """;

    // Authored (in_modifier): F(in T) vs F(in int) collide on the closed signature in G<int>.
    private const string IN_MODIFIER = """
        WriteLine(G<int>.Run(4));
        static class G<T> where T : unmanaged
        {
            static int F(in T a) => 1;
            static int F(in int a) => 2;
            public static int Run(T x) { int k = 3; return F(in x) * 10 + F(in k); }
        }
        """;

    // Authored (nongeneric_owner): non-generic owner: F<A>(A) vs F<B>(int) collide under K.F<int>; F(5) infers A, F<int>(5) picks the more specific F<B>(int).
    private const string NONGENERIC_OWNER = """
        WriteLine(K.F(5) * 10 + K.F<int>(5));
        static class K
        {
            public static int F<A>(A a) => 1;
            public static int F<B>(int a) => 2;
        }
        """;

    // Authored (k10_reversed_order): k10 shape with the declarations and the first discovery reversed: the key must not depend on discovery order.
    private const string K10_REVERSED = """
        WriteLine(G<int>.Sum(4));
        WriteLine(new G<int>().Inst(4));
        struct G<T> where T : unmanaged
        {
            public int Inst(T x) => Sel(1) + Sum(x);
            public static int Sum(T x) => Sel(1) * 100 + Sel(x);
            static int Sel(int a) => 2;
            static int Sel(T a) => 1;
        }
        """;

    // ---- MR 2 (RC-4): local functions in generic scopes ----

    // x13: non-generic static local function in a member of a generic type. vib-self accepts it too.
    private const string X13 = """
        WriteLine(new C<int>().Run());
        class C<T> where T : unmanaged { public int Run() { static int L() => 4; return L(); } }
        """;

    // f21: the local function calls a private static method of the generic type.
    private const string F21 = """
        WriteLine(new G<int>(4).Run());
        struct G<T> where T : unmanaged { private T _v; public G(T v) { _v = v; } static int F(int x) => 1; public int Run() { static int L(int y) => F(y) + 5; return L(1); } }
        """;

    // g14: f21 with a public static method.
    private const string G14 = """
        WriteLine(new G<int>(4).Run());
        struct G<T> where T : unmanaged { private T _v; public G(T v) { _v = v; } public static int F(int x) => 1; public int Run() { static int L(int y) => F(y) + 5; return L(1); } }
        """;

    // h37: static method group {instance F(int), static F(long)} of a generic class, called from a local function of a static method.
    private const string H37 = """
        WriteLine(G<int>.Run());
        class G<T> where T : unmanaged { int F(int x) => 3; static int F(long x) => 9; public static int Run() { static int L() => F(1); return L(); } }
        """;

    // h38: static-only method group.
    private const string H38 = """
        WriteLine(new G<int>().Run());
        class G<T> where T : unmanaged { static int F(int x) => 3; static int F(long x) => 9; public int Run() { static int L() => F(1); return L(); } }
        """;

    // o12: local function of a generic class instantiated over long calls a private static method.
    private const string O12 = """
        WriteLine(new Box<long>().Run());
        sealed class Box<T> where T : unmanaged {
            static int F(int a) => a + 1;
            public int Run() { static int L(int y) => F(y) * 10; return L(4); }
        }
        """;

    // q40: the called local function mentions the enclosing method's T in its signature.
    private const string Q40 = """
        WriteLine(H.G(3)); static class H { public static T G<T>(T a) where T : unmanaged { static T Id(T v) => v; return Id(a); } }
        """;

    // Authored (q40b, REVIEW-PLAN F-1): the local function CALLS a generic helper with the enclosing T. An uninstantiated
    // copy lowered with T open would reference the open callee H.Sz<T>(T) (a "Missing MIR function signature").
    private const string Q40B = """
        WriteLine(H.G(3));
        static class H
        {
            static int Sz<X>(X x) where X : unmanaged => 7;
            public static int G<T>(T a) where T : unmanaged { static int L(T v) => Sz(v); return L(a); }
        }
        """;

    // Authored (q40b_nested, REVIEW-PLAN F-1): a non-generic static local function nested in a generic local function of a
    // non-generic scope, calling a generic helper with the outer local function's U.
    private const string Q40B_NESTED = """
        WriteLine(Run(3));
        static int Run(int a)
        {
            static int F<U>(U x) where U : unmanaged { static int N(U u) => Sz(u); return N(x); }
            return F(a);
        }
        static int Sz<X>(X x) where X : unmanaged => 7;
        """;

    // Authored (lf_owner_T): a local function whose signature uses the owner's T next to a G<int> Sz(T) / Sz(int) collision (RC-1).
    private const string LF_OWNER_T = """
        WriteLine(new G<long>().Run(5L)); WriteLine(new G<int>().Run(5));
        struct G<T> where T : unmanaged
        {
            static int Sz(T v) => 1;
            static int Sz(int v) => 2;
            public int Run(T x) { static int L(T v) => Sz(v) * 10 + Sz(3); return L(x); }
        }
        """;

    // Authored (REVIEW-PLAN F-5 a): a local function nested in a local function of a generic type member: the key chain is two deep.
    private const string NESTED_IN_GENERIC_TYPE = """
        WriteLine(new C<int>().Run()); WriteLine(new C<long>().Run());
        class C<T> where T : unmanaged { public int Run() { static int A() { static int B() => 4; return B() + 1; } return A(); } }
        """;

    // Authored (REVIEW-PLAN F-5 a): the same inside a generic method, with T in the signatures and a generic callee.
    private const string NESTED_IN_GENERIC_METHOD = """
        WriteLine(H.Run(3)); WriteLine(H.Run(3L));
        static class H
        {
            static int Mark<X>(X v) where X : unmanaged => 4;
            public static int Run<T>(T x) where T : unmanaged
            {
                static int A(T t) { static int B(T u) => Mark(u) * 2; return B(t) + 1; }
                return A(x);
            }
        }
        """;

    // Authored (REVIEW-PLAN F-5 b): a generic local function that uses the owner's T: its map is the owner's plus its own U.
    private const string GENERIC_LOCAL_USES_OWNER_T = """
        WriteLine(new G<int>().Run(5)); WriteLine(new G<long>().Run(5L));
        struct G<T> where T : unmanaged
        {
            static int Tag(T v) => 1;
            static int Tag<V>(V v) where V : unmanaged => 2;
            public int Run(T x) { static int L<U>(T t, U u) where U : unmanaged => Tag(t) * 10 + Tag(u); return L(x, 3); }
        }
        """;

    // Authored (REVIEW-PLAN F-5 c): a recursive local function in a generic method: the repeated key must end the instantiation.
    private const string RECURSIVE_LOCAL = """
        WriteLine(H.Run(3)); WriteLine(H.Run(3L));
        static class H
        {
            public static int Run<T>(T x) where T : unmanaged
            {
                static int Count(T seed, int n) { if (n == 0) { return 0; } return Count(seed, n - 1) + 1; }
                return Count(x, 5);
            }
        }
        """;

    // Authored (REVIEW-PLAN F-5 d): a local function inside a generic constructor: the parent is .ctor.
    private const string CTOR_LOCAL = """
        var a = new Box<int>(3); WriteLine(a.V);
        var b = new Box<long>(3L); WriteLine(b.V);
        sealed class Box<T> where T : unmanaged
        {
            public int V;
            public Box(T seed) { static int L(T t) => 7; V = L(seed); }
        }
        """;

    // Authored (REVIEW-PLAN F-5 d): local functions inside the accessors of a property and an indexer of a generic struct: the parents are get_Score / get_Item.
    private const string ACCESSOR_LOCAL = """
        var a = new Box<int>(5); WriteLine(a.Score); WriteLine(a[2]);
        var b = new Box<long>(5L); WriteLine(b.Score); WriteLine(b[2]);
        struct Box<T> where T : unmanaged
        {
            public T V;
            public Box(T v) { V = v; }
            public int Score { get { static int Tag(T t) => 3; return Tag(V) + 4; } }
            public int this[int i] { get { static int Shift(T t, int n) => n + 10; return Shift(V, i); } }
        }
        """;

    public static IEnumerable<object[]> GenericOwnerOverloadCollisions()
    {
        yield return ["a02", A02, "1\n2\n20\n30\n1\n2\n20\n10\n30\n"];
        yield return ["a13", A13, "107\n107\n103\n103\n"];
        yield return ["a14", A14, "123\n123\n45\n45\n"];
        yield return ["k01", K01, "1\n2\n70\n1\n2\n70\n"];
        yield return ["k07", K07, "12\n9\n2\n2121\n"];
        yield return ["k08", K08, "11\n-72\n102\n-2\n11\n102\n"];
        yield return ["k10", K10, "71421\n71421\n71435\n"];
    }

    [Theory]
    [MemberData(nameof(GenericOwnerOverloadCollisions))]
    public Task N140_GenericOwnerOverloadCollision_Stage0NativeMatchesNet11(string name, string source, string expected)
    {
        _ = name;
        return Round11AuditAssertions.AssertDifferential(source, expected);
    }

    // Authored rows: no oracle has run vib-self on them, so the vib-self leg is not asserted (includeSelf: false) until
    // CI confirms it; the .NET 11 leg checks the expected values and Stage-0 runs the full native matrix.
    public static IEnumerable<object[]> AuthoredOverloadCollisions()
    {
        yield return ["swap_type_parameter_names", SWAP, "12\n"];
        yield return ["global_type_parameter_name", GLOBAL_TYPE_PARAMETER_NAME, "12\n"];
        yield return ["keyword_enum_name", KEYWORD_ENUM_NAME, "12\n"];
        yield return ["shortened_symbol_collision", SHORTENED_SYMBOL_COLLISION, "1\n2\n"];
        yield return ["shortened_class_collision", SHORTENED_CLASS_COLLISION, "7\n7\n"];
        yield return ["in_modifier", IN_MODIFIER, "12\n"];
        yield return ["nongeneric_owner", NONGENERIC_OWNER, "12\n"];
        yield return ["k10_reversed_order", K10_REVERSED, "201\n203\n"];
    }

    [Theory]
    [MemberData(nameof(AuthoredOverloadCollisions))]
    public Task N140_AuthoredOverloadCollision_Stage0NativeMatchesNet11(string name, string source, string expected)
    {
        _ = name;
        return Round11AuditAssertions.AssertDifferential(source, expected, includeSelf: false);
    }

    [Fact]
    public void LlvmFunctionSymbolCollisionUsesOrdinalKeysForDefinitionAndExternalCall()
    {
        const string owner = "LongGenericOwnerForTestingStableFunctionIdentity";
        const string externalKey = owner + "<@int>.F26326701()";
        const string entryKey = owner + "<@int>.F5b73ee9a()";
        const string shortened = "@vib_fn_" + owner + "_f2e85ff0";
        const string externalSymbol = shortened + "_1";
        const string entrySymbol = shortened + "_2";
        var module = new MirModule();
        var entry = new MirFunctionSignature(entryKey, "F5b73ee9a", [], MirType.Void, false, false);
        module.Signatures.Add(externalKey, new MirFunctionSignature(externalKey, "F26326701", [], MirType.Void, false, false));
        var call = new MirStatement.Call(null, null, false, externalKey, [], default);
        var block = new MirBasicBlock(0, [call], new MirTerminator.Return(null, null, default));
        module.Functions.Add(new MirFunction(entry, true, [], [block], default));

        string ir = Llvm18Backend.EmitModuleIr(module);

        Assert.Contains($"declare void {externalSymbol}()", ir);
        Assert.Contains($"call void {externalSymbol}()", ir);
        Assert.Contains($"define void {entrySymbol}()", ir);
        Assert.Contains($"call void {entrySymbol}()", ir);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LlvmClassStorageAndLinearCleanupCollisionUsesOrdinalKeys(bool reverseDiscovery)
    {
        const string owner = "LongGenericOwnerForTestingStableFunctionIdentity";
        const string shortened = owner + "_ea0d0a6b";
        const string storage = "%class." + shortened;
        const string cleanup = "@__vib_free_linear_" + shortened;
        var module = new MirModule();
        var entry = new MirFunctionSignature("Entry()", "Entry", [], MirType.Void, false, false);
        var vec = new MirFieldDef("Owned", new MirType.VecType(MirType.Int32), false);
        var tag = new MirFieldDef("Tag", MirType.Int32, false);
        var locals = new List<MirLocal>();
        var statements = new List<MirStatement>();

        void AddClass(int id, string name, IReadOnlyList<MirFieldDef> fields)
        {
            string dispose = name + ".Dispose()";
            var type = new MirType.ClassType(name, true);
            var receiver = new MirParamSig("this", type, MirPassKind.ImplicitThisMut, false, false);
            module.Signatures.Add(dispose, new MirFunctionSignature(dispose, "Dispose", [receiver], MirType.Void, false, false));
            module.Classes.Add(name, new MirClassDef(name, true, dispose, fields));
            locals.Add(new MirLocal(id, "resource", type, IsParam: false, PassKind: MirPassKind.ByValue,
                IsScoped: false, IsUsingVar: true, IsRefLocal: false, IsRefMutable: false,
                IsPatternBinding: false, IsCompilerTemp: false, Span: default));
            statements.Add(new MirStatement.Assign(MirPlace.Local(id), new MirRvalue.AllocClass(name, []), default));
            statements.Add(new MirStatement.DisposeResource(id, dispose, default));
        }

        if (reverseDiscovery)
        {
            AddClass(1, owner + "<@int, Eff5ddb89>", [tag, vec]);
            AddClass(0, owner + "<@int, Ef6dd2cde>", [vec]);
        }
        else
        {
            AddClass(0, owner + "<@int, Ef6dd2cde>", [vec]);
            AddClass(1, owner + "<@int, Eff5ddb89>", [tag, vec]);
        }

        var block = new MirBasicBlock(0, statements, new MirTerminator.Return(null, null, default));
        module.Functions.Add(new MirFunction(entry, true, locals, [block], default));

        string ir = Llvm18Backend.EmitModuleIr(module);

        Assert.DoesNotContain($"{storage} = type", ir);
        Assert.DoesNotContain($"{cleanup}(", ir);
        Assert.Contains($"{storage}_1 = type {{ {{ ptr, i32, i32 }} }}", ir);
        Assert.Contains($"{storage}_2 = type {{ i32, {{ ptr, i32, i32 }} }}", ir);
        Assert.Contains($"getelementptr {storage}_1, ptr null, i64 1", ir);
        Assert.Contains($"getelementptr {storage}_2, ptr null, i64 1", ir);
        Assert.Contains($"getelementptr inbounds {storage}_1, ptr %obj, i32 0, i32 0", ir);
        Assert.Contains($"getelementptr inbounds {storage}_2, ptr %obj, i32 0, i32 1", ir);
        Assert.Contains($"define internal void {cleanup}_1(ptr %slot)", ir);
        Assert.Contains($"define internal void {cleanup}_2(ptr %slot)", ir);
        Assert.Contains($"call void {cleanup}_1(ptr %loc_0)", ir);
        Assert.Contains($"call void {cleanup}_2(ptr %loc_1)", ir);
    }

    [Fact]
    public void LlvmWorklistAndStepReferencesUseAllocatedNamesWhenNativeNamesAreReserved()
    {
        const string mangled = "Class_Node_c8cca87f";
        const string drop = "__vib_drop_" + mangled;
        const string worklist = "__vib_drop_wl_" + mangled;
        const string step = "__vib_step_" + mangled;
        var module = new MirModule();
        // Fixed native linkage reserves the original worklist/step names and the first step suffix.
        foreach (string native in new[] { worklist, step, step + "_1" })
        {
            var sig = new MirFunctionSignature("native:" + native, native, [], MirType.Void, false, false, NativeSymbol: native);
            module.Functions.Add(new MirFunction(sig, false, [], [], default));
        }

        var type = new MirType.ClassType("Node", false);
        module.Classes.Add(type.Name, new MirClassDef(type.Name, false, null, []));
        var entry = new MirFunctionSignature("Entry()", "Entry", [], type, false, false);
        var value = new MirOperand.Const(new MirConstant.ZeroDefault(type), type, default);
        var block = new MirBasicBlock(0, [], new MirTerminator.Return(value, null, default));
        module.Functions.Add(new MirFunction(entry, true, [], [block], default));

        string ir = Llvm18Backend.EmitModuleIr(module);

        Assert.Contains($"define internal void @{drop}(ptr %slot)", ir);
        Assert.Contains($"define void @{worklist}()", ir);
        Assert.Contains($"define void @{step}()", ir);
        Assert.Contains($"define void @{step}_1()", ir);
        Assert.Contains($"define internal void @{worklist}_1(ptr %slot, ptr %wl)", ir);
        Assert.Contains($"define internal void @{step}_2(ptr %obj, ptr %wl)", ir);
        Assert.Contains($"call void @{worklist}_1(ptr %slot, ptr %wl)", ir);
        Assert.Contains($"call void @__vib_wl_push(ptr %wl, ptr %obj, ptr @{step}_2)", ir);
    }

    public static IEnumerable<object[]> GenericMemberSignatures()
    {
        yield return ["g16", G16, "5\n9\n12\n"];
        yield return ["t06", T06, "12\n132\n41\n50\n132\n"];
        yield return ["m09", M09, "1234\n1234\n1234\n"];
        yield return ["k04", K04, "12312\n12312\n12312\n"];
        yield return ["k13", K13, "1325\n1325\n"];
    }

    [Theory]
    [MemberData(nameof(GenericMemberSignatures))]
    public Task PE2_GenericMemberOfGenericOwner_Stage0NativeMatchesNet11(string name, string source, string expected)
    {
        _ = name;
        return Round11AuditAssertions.AssertDifferential(source, expected);
    }

    public static IEnumerable<object[]> GenericLocalFunctionTypeParameters()
    {
        yield return ["a07", A07, "11\n7878\n7878\n"];
        yield return ["k03", K03, "7212107\n7212107\n7212107\n"];
        yield return ["c01", C01, "9\n"];
        yield return ["c02", C02, "9\n"];
    }

    [Theory]
    [MemberData(nameof(GenericLocalFunctionTypeParameters))]
    public Task PE2_GenericLocalFunctionTypeParameters_Stage0NativeMatchesNet11(string name, string source, string expected)
    {
        _ = name;
        return Round11AuditAssertions.AssertDifferential(source, expected);
    }

    public static IEnumerable<object[]> LocalFunctionsInGenericScopes()
    {
        yield return ["x13", X13, "4\n"];
    }

    [Theory]
    [MemberData(nameof(LocalFunctionsInGenericScopes))]
    public Task PE2_LocalFunctionInGenericScope_Stage0NativeMatchesNet11(string name, string source, string expected)
    {
        _ = name;
        return Round11AuditAssertions.AssertDifferential(source, expected);
    }

    // vib-self still rejects these local functions in generic scopes with VIB000 (D2 = (a), P8/OPEN.md items 5/8, owner y2a),
    // so the vib-self leg is not part of the matrix. The explicit pin makes each row flip loudly when that deferral closes.
    public static IEnumerable<object?[]> LocalFunctionsInGenericScopesSelfDeferred()
    {
        yield return ["f21", F21, "6\n", "VIB000"];
        yield return ["g14", G14, "6\n", "VIB000"];
        yield return ["h37", H37, "9\n", "VIB000"];
        yield return ["h38", H38, "3\n", "VIB000"];
        yield return ["o12", O12, "50\n", "VIB000"];
        yield return ["q40", Q40, "3\n", "VIB000"];
    }

    [Theory]
    [MemberData(nameof(LocalFunctionsInGenericScopesSelfDeferred))]
    public async Task PE2_LocalFunctionInGenericScope_Stage0NativeMatchesNet11_SelfDeferred(string name, string source, string expected, string? selfId)
    {
        _ = name;
        if (selfId is not null)
        {
            var check = await Round12RuleWitness.CheckAllAsync(source, requireNoWarnings: true);
            Assert.True(check.Self.SequenceEqual(new[] { selfId }), $"vib-self reported [{string.Join(",", check.Self)}], expected exactly [{selfId}]\n{check.SelfOutput}");
        }

        await Round11AuditAssertions.AssertDifferential(source, expected, includeSelf: false);
    }

    // Authored rows (q40b F-1 witnesses and the F-5 shapes): no oracle has run vib-self on them, so the vib-self leg is not asserted.
    public static IEnumerable<object[]> AuthoredLocalFunctionsInGenericScopes()
    {
        yield return ["q40b_generic_callee_with_enclosing_T", Q40B, "7\n"];
        yield return ["q40b_nested_in_generic_local_function", Q40B_NESTED, "7\n"];
        yield return ["lf_owner_T", LF_OWNER_T, "12\n12\n"];
        yield return ["nested_local_in_generic_type", NESTED_IN_GENERIC_TYPE, "5\n5\n"];
        yield return ["nested_local_in_generic_method", NESTED_IN_GENERIC_METHOD, "9\n9\n"];
        yield return ["generic_local_uses_owner_T", GENERIC_LOCAL_USES_OWNER_T, "12\n12\n"];
        yield return ["recursive_local_in_generic_method", RECURSIVE_LOCAL, "5\n5\n"];
        yield return ["local_in_generic_constructor", CTOR_LOCAL, "7\n7\n"];
        yield return ["local_in_generic_accessors", ACCESSOR_LOCAL, "7\n12\n7\n12\n"];
    }

    [Theory]
    [MemberData(nameof(AuthoredLocalFunctionsInGenericScopes))]
    public Task PE2_AuthoredLocalFunctionInGenericScope_Stage0NativeMatchesNet11(string name, string source, string expected)
    {
        _ = name;
        return Round11AuditAssertions.AssertDifferential(source, expected, includeSelf: false);
    }

    [Fact]
    public Task UnusedVectorField_DoesNotDemandElementLayout() =>
        Round11AuditAssertions.AssertDifferential("""
            WriteLine(0);
            public struct Tag<T> { public int Bits; }
            public struct Table {
                public Vec<
                    Tag<Tag<Tag<Tag<
                    Tag<Tag<Tag<Tag<
                    Tag<Tag<Tag<Tag<
                    Tag<Tag<Tag<Tag<
                    Tag<int>
                    >>>> >>>> >>>> >>>> > Items;
            }
            """, "0\n", includeSelf: false);

    // The vector field never supplies Tag<int>'s layout; each row isolates one storage use.
    private const string TAG_VECTOR_FIELD = """

        public struct Tag<T> { public int Bits; }
        public struct Table { public Vec<Tag<int>> Items; }
        """;

    [Theory]
    [InlineData("by_value_parameter", """
        public static class H { public static void Ignore(Tag<int> value) { } }
        """, null)]
    [InlineData("specialized_local_parameter", """
        H.Run(1);
        public static class H {
            public static void Run<T>(T value) where T : unmanaged {
                static void Ignore(Tag<T> value) { }
            }
        }
        """, "CS8321")]
    [InlineData("unassigned_local", """
        public static class H { public static void Ignore() { Tag<int> value; } }
        """, "CS0168")]
    [InlineData("default_value", """
        public static class H { public static void Ignore() { _ = default(Tag<int>); } }
        """, null)]
    public Task NativeStorage_RegistersLayoutWithoutVectorElementWalk(string shape, string body, string? warning)
    {
        _ = shape;
        return Round11AuditAssertions.AssertDifferential("WriteLine(0);\n" + body + TAG_VECTOR_FIELD,
            "0\n", expectedWarning: warning, includeSelf: false);
    }

    [Fact]
    public Task UnusedOpenVectorSignature_DoesNotDemandElementLayout() =>
        Round11AuditAssertions.AssertDifferential("""
            WriteLine(0);
            public struct Tag<T> { public int Bits; }
            public static class H {
                public static int Ignore<T>(in Vec<
                    Tag<Tag<Tag<Tag<
                    Tag<Tag<Tag<Tag<
                    Tag<Tag<Tag<Tag<
                    Tag<Tag<Tag<Tag<
                    Tag<T>
                    >>>> >>>> >>>> >>>> > unused) where T : unmanaged => 0;
            }
            """, "0\n", includeSelf: false);

    [Fact]
    public void UnconstructedRecursiveNestedGenericField_TerminatesWithSubsetCut()
    {
        string temp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"vibranium-generic-mir-nested-{System.Guid.NewGuid():N}");
        System.IO.Directory.CreateDirectory(temp);
        try
        {
            string path = System.IO.Path.Combine(temp, "Program.cs");
            System.IO.File.WriteAllText(path, """
                WriteLine(0);
                sealed class Seed { public Option<Link<int>> First = None; }
                static class Host<T> { public struct Tag { } }
                sealed class Link<T> { public Option<Link<Host<T>.Tag>> Next = None; }
                """);
            var stage0 = Round11AuditAssertions.Run(Round11AuditAssertions.DotnetExe, typeof(Vibranium.Cli.VibraniumCompilerDriver).Assembly.Location,
                "emit-ll", path, "--sysroot", System.IO.Path.Combine(Round11AuditAssertions.RepoRoot, "src"), "-o", System.IO.Path.Combine(temp, "stage0.ll"));
            Assert.NotEqual(0, stage0.Exit);
            Assert.Contains(
                "error VIB000: Types nested inside a generic type are not supported in Vibranium v0.2; declare the type at namespace level.",
                stage0.Out + stage0.Err, System.StringComparison.Ordinal);
        }
        finally
        {
            System.IO.Directory.Delete(temp, recursive: true);
        }
    }

    // A generic containing type is needed to contribute depth, but the subset cuts that declaration.
    // Test the depth calculation with a closed Roslyn symbol independently of the declaration cut.
    [Theory]
    [InlineData(16)]
    [InlineData(17)]
    public void ClosedNestedType_DepthIncludesContainingTypeArgument(int expectedDepth)
    {
        var compilation = CSharpCompilation.Create("NestedTypeDepth",
            new[] { CSharpSyntaxTree.ParseText("public struct Tag<T> { } public class Host<T> { public struct Nested { } }") },
            new[] { MetadataReference.CreateFromFile(typeof(object).Assembly.Location) },
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Empty(compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error));
        var tag = compilation.GetTypeByMetadataName("Tag`1")!;
        ITypeSymbol payload = compilation.GetSpecialType(SpecialType.System_Int32);
        for (int depth = 1; depth < expectedDepth; depth++) payload = tag.Construct(payload);
        var nested = compilation.GetTypeByMetadataName("Host`1")!.Construct(payload).GetTypeMembers("Nested").Single();
        Assert.Equal(expectedDepth, VibraniumFrontend.GetTypeNestingDepth(nested));
    }

    private const string UNUSED_LOCAL_MOVES_BORROWED = """
        WriteLine(0);
        struct Box<U> { public U Value; public Box(U value) { Value = value; } }
        static class H {
            public static Box<Vec<int>> Unused<T>(in Box<Vec<int>> x) {
                static Box<Vec<int>> Bad(in Box<Vec<int>> p) => p;
                return Bad(in x);
            }
        }
        """;

    // The layout that makes Envelope<Vec<int>> non-Copy is reachable only through its Option field's payload.
    private const string UNUSED_NESTED_LOCAL_MOVES_BORROWED = """
        WriteLine(0);
        struct Box<U> { public U Value; public Box(U value) { Value = value; } }
        struct Envelope<U> { public Option<Box<U>> Value; public Envelope(Option<Box<U>> value) { Value = value; } }
        static class H {
            public static Envelope<Vec<int>> Unused<T>(in Envelope<Vec<int>> x) {
                static Envelope<Vec<int>> Outer(in Envelope<Vec<int>> y) {
                    static Envelope<Vec<int>> Bad(in Envelope<Vec<int>> p) => p;
                    return Bad(in y);
                }
                return Outer(in x);
            }
        }
        """;

    [Theory]
    [InlineData("direct", UNUSED_LOCAL_MOVES_BORROWED)]
    [InlineData("nested_option_field", UNUSED_NESTED_LOCAL_MOVES_BORROWED)]
    [InlineData("open_struct", """
        WriteLine(0);
        public struct Bag<T> where T : unmanaged { public Vec<T> Items; }
        static class H {
            public static Bag<T> Bad<T>(in Bag<T> x) where T : unmanaged => x;
        }
        """)]
    [InlineData("open_affine_field", """
        WriteLine(0);
        public struct __MoveTypeParam_T { public int Bits; }
        public struct Box<T> { public T Value; }
        static class H {
            public static Box<T> Bad<T>(in Box<T> x) => x;
        }
        """)]
    public Task DefinitionSite_RejectsMoveFromBorrowedAggregate(string shape, string source) =>
        Round12SwitchGuardBorrowTests.AssertRoslynIdsAsync(shape, source, "VIB005");

    [Theory]
    [InlineData("open_int_field", """
        WriteLine(0);
        public struct Box<T> { public int Value; }
        static class H {
            public static Box<T> Dup<T>(in Box<T> x) => x;
        }
        """)]
    [InlineData("open_unmanaged_field", """
        WriteLine(0);
        public struct Box<T> where T : unmanaged { public T Value; }
        static class H {
            public static Box<T> Dup<T>(in Box<T> x) where T : unmanaged => x;
        }
        """)]
    [InlineData("unmanaged_placeholder_collision", """
        WriteLine(0);
        public struct __UnmanagedTypeParam_T { public Vec<int> Items; }
        public struct Box<U> { public U Value; }
        static class H {
            public static Box<T> Dup<T>(in Box<T> x) where T : unmanaged => x;
        }
        """)]
    public Task DefinitionSite_AcceptsCopyFromBorrowedAggregate(string shape, string source) =>
        Round12SwitchGuardBorrowTests.AssertRoslynIdsAsync(shape, source, string.Empty);

    private const string UNUSED_LOCAL_CALLS_CLOSED_CALLEE = """
        WriteLine(0);
        static class H {
            static ref int Pick<U>(ref int a, scoped ref int b) => ref a;
            public static int Unused<T>() {
                static int L() {
                    int a = 1; int b = 2;
                    ref int r = ref Pick<int>(ref a, ref b);
                    b = 3;
                    return r + b;
                }
                return L();
            }
        }
        """;

    private const string UNUSED_NESTED_LOCAL_CALLS_CLOSED_CALLEE = """
        WriteLine(0);
        static class H {
            static ref int Pick<U>(ref int a, scoped ref int b) => ref a;
            public static int Unused<T>() {
                static int Outer() {
                    static int L() {
                        int a = 1; int b = 2;
                        ref int r = ref Pick<int>(ref a, ref b);
                        b = 3;
                        return r + b;
                    }
                    return L();
                }
                return Outer();
            }
        }
        """;

    [Theory]
    [InlineData(UNUSED_LOCAL_CALLS_CLOSED_CALLEE)]
    [InlineData(UNUSED_NESTED_LOCAL_CALLS_CLOSED_CALLEE)]
    public Task UninstantiatedLocalFunction_UsesClosedCalleeScopedParameters(string source) =>
        Round11AuditAssertions.AssertDifferential(source, "0\n", includeSelf: false);
}
