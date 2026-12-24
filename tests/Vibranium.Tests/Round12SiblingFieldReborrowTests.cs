using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Xunit;

namespace Vibranium.Tests;

// D4: a named ref on one struct field of another named ref (`ref int a = ref r.X`) borrows only that field of the whole-local
// owner that `r` exactly denotes, so the owner's other fields stay usable. Stage-0 and the Analyzer now agree with vib-self here.
public sealed class Round12SiblingFieldReborrowTests
{
    private const string SType = "public struct S(int x, int y) { public int X = x; public int Y = y; }";

    private const string OuterType = "public struct Outer(S f) { public S F = f; }";

    private static string Prog(params string[] parts) => string.Join("\n", parts);

    // `s2` is declared only for the bodies that use it.
    private static string OverS(string body) => Prog(
        "var s = new S(1, 2);",
        body.Contains("s2", StringComparison.Ordinal) ? "var s2 = new S(5, 6);" : "",
        "ref S r = ref s;",
        body,
        SType);

    [Theory]
    [InlineData("ref int a = ref r.X; r.Y = 3; WriteLine(a); WriteLine(s.Y);", "1\n3\n")]
    // The borrow stays on the old owner after `r` is re-pointed, and only on its field X.
    [InlineData("ref int a = ref r.X; r = ref s2; s.Y = 3; r.Y = 4; WriteLine(a); WriteLine(s.Y + s2.Y);", "1\n7\n")]
    // Every checker reads the narrowed loan, so a `ref` argument of the sibling field is free too.
    [InlineData("ref int a = ref r.X; Set(ref r.Y); WriteLine(a); WriteLine(s.Y); static void Set(ref int x) { x = 7; }", "1\n7\n")]
    // The borrowed ref may come first in a call; the other order is a known difference below.
    [InlineData("ref int a = ref r.X; WriteLine(Add(ref a, ref r.Y)); static int Add(ref int x, ref int y) { x += 1; return x + y; }", "4\n")]
    public Task SiblingFieldIsFree(string body, string expected) => Round12RuleWitness.AcceptAsync(OverS(body), expected);

    // The loan of a struct method's `ref this` narrows to `this.H`, which reaches the class behind it, so the view may be
    // returned (no VIB007).
    [Fact]
    public Task ViewThroughClassFieldOfRefThisMayBeReturned() => Round12RuleWitness.AcceptAsync("""
        var s = new S(new Holder(7));
        WriteLine(s.View()[0]);
        public struct S(Holder h)
        {
            public Holder H = h;
            public ReadOnlySpan<int> View()
            {
                ref readonly S r = ref this;
                ref readonly Holder held = ref r.H;
                return held.Items.AsReadOnlySpan();
            }
        }
        public sealed class Holder(int v) { public Vec<int> Items = [v, v + 1]; }
        """, "7\n");

    // A field cannot be moved out of its struct (VIB005), so a sibling `Option` is moved with `Take`.
    [Fact]
    public Task SiblingOptionCanBeTaken() => Round12RuleWitness.AcceptAsync("""
        var s = new S(7, Some(new Box(8)));
        ref S r = ref s;
        ref int a = ref r.X;
        Option<Box> t = s.B.Take();
        WriteLine(a);
        WriteLine(t.IsSome);
        WriteLine(s.B.IsSome);
        public sealed class Box(int v) { public int V = v; }
        public struct S(int x, Option<Box> b) { public int X = x; public Option<Box> B = b; }
        """, "7\nTrue\nFalse\n");

    // `c` borrows `In1.P` through `a`, so `a` may be re-pointed to `In2` while the store through `c` is pending.
    [Fact]
    public Task RefMayBeRepointedToASiblingInsideAStoreThroughItsBorrow() => Round12RuleWitness.AcceptAsync("""
        var s = new O(new In(1, 2), new In(3, 4));
        ref O r = ref s;
        ref In a = ref r.In1;
        ref int c = ref a.P;
        c = Get(a = ref r.In2);
        WriteLine(a.P + s.In1.P);
        static int Get(In x) => x.P;
        public struct In(int p, int q) { public int P = p; public int Q = q; }
        public struct O(In i1, In i2) { public In In1 = i1; public In In2 = i2; }
        """, "6\n");

    // A loan that is not exact is never narrowed: `GetF` returns `o.F`, so `r2` holds the prefix `o`, not `o.B`.
    [Fact]
    public Task FieldThroughAReturnedRefStillHoldsTheWholeArgument() => Round12RuleWitness.RejectAsync("""
        Vec<int> a0 = [10, 20];
        Vec<int> b0 = [30];
        O o = new O(new H(a0, b0));
        ref H r2 = ref GetF(ref o);
        ref Vec<int> b = ref r2.B;
        o.F.B = Mk(5);
        WriteLine(b.Count);
        static ref H GetF(ref O s) => ref s.F;
        static Vec<int> Mk(int x) { Vec<int> t = [x, x]; return t; }
        public struct H(Vec<int> a, Vec<int> b) { public Vec<int> A = a; public Vec<int> B = b; }
        public struct O(H f) { public H F = f; }
        """, "VIB003", exact: true, requireNoWarnings: true);

    [Theory]
    [InlineData("ref int a = ref r.X; r.X = 3; WriteLine(a);")]
    [InlineData("ref int a = ref r.X; r = new S(8, 9); WriteLine(a);")]
    [InlineData("ref int a = ref r.X; s = new S(8, 9); WriteLine(a);")]
    // The old owner is kept when `r` is re-pointed.
    [InlineData("ref int a = ref r.X; r = ref s2; s.X = 3; WriteLine(a);")]
    // Joined owners: each is kept. The condition does not read `s`, which `r` borrows exclusively.
    [InlineData("bool f = true; if (f) r = ref s2; ref int a = ref r.X; s.X = 3; WriteLine(a);")]
    [InlineData("bool f = true; if (f) r = ref s2; ref int a = ref r.X; s2.X = 3; WriteLine(a);")]
    public Task SiblingReborrowStillRejects(string body) =>
        Round12RuleWitness.RejectAsync(OverS(body), "VIB003", exact: true, requireNoWarnings: true);

    [Fact]
    public Task MovingTheOwnerUnderAFieldReborrowStillRejects() => Round12RuleWitness.RejectAsync("""
        Vec<int> v = [1, 2];
        Vec<int> w = [3];
        var s = new Vecs(v, w);
        ref Vecs r = ref s;
        ref Vec<int> a = ref r.A;
        var t = Move(s);
        WriteLine(a.Count);
        WriteLine(t.B.Count);
        public struct Vecs(Vec<int> a, Vec<int> b) { public Vec<int> A = a; public Vec<int> B = b; }
        """, "VIB003", exact: true, requireNoWarnings: true);

    // Known sound differences: Stage-0 and the Analyzer still reject these nearby forms and vib-self accepts them, because it
    // narrows every inherited loan by up to two fields. Roslyn narrows one struct field of an exact whole-local referent, for a
    // named ref or an `out` target only; the temporaries of a captured target or a reserved argument keep the whole owner.
    public static IEnumerable<object[]> KnownDifferenceRows()
    {
        // A class field.
        yield return ["VIB003", Prog(
            "Node n = new Node(1, 2);",
            "ref Node r = ref n;",
            "ref int a = ref r.V;",
            "r.W = 3;",
            "WriteLine(a);",
            "public sealed class Node(int v, int w) { public int V = v; public int W = w; }")];
        // Two fields.
        yield return ["VIB003", Prog(
            "var s = new Outer(new S(1, 2));",
            "ref Outer r = ref s;",
            "ref int a = ref r.F.X;",
            "r.F.Y = 3;",
            "WriteLine(a);",
            SType,
            OuterType)];
        // Two hops: `r2` also holds `r` whole.
        yield return ["VIB003", OverS("ref S r2 = ref r; ref int a = ref r2.X; r2.Y = 3; WriteLine(a);")];
        // The owner is itself a field.
        yield return ["VIB003", Prog(
            "var o = new Outer(new S(1, 2));",
            "ref S r = ref o.F;",
            "ref int a = ref r.X;",
            "r.Y = 3;",
            "WriteLine(a);",
            SType,
            OuterType)];
        // A conditional value: the target is captured before the branch.
        yield return ["VIB003", OverS("ref int a = ref r.X; bool f = true; r.Y = f ? 3 : 4; WriteLine(a);")];
        // A two-argument call: the first argument is reserved while the second is evaluated.
        yield return ["VIB002", OverS("ref int a = ref r.X; WriteLine(Add(ref r.Y, ref a)); static int Add(ref int x, ref int y) { x += 1; return x + y; }")];
    }

    [Theory]
    [MemberData(nameof(KnownDifferenceRows))]
    public async Task NearbyFormIsAKnownDifference(string id, string source)
    {
        var result = await Round12RuleWitness.CheckAllAsync(source, requireNoWarnings: true);
        Assert.Equal(new[] { id }, result.Stage0);
        Assert.Equal(new[] { id }, result.Analyzer);
        Assert.True(result.Self.Length == 0, $"known sound difference, vib-self accepts:\n{result.SelfOutput}");
    }
}
