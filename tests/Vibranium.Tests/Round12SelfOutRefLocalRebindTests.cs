using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Vibranium.Tests;

public sealed class Round12SelfOutRefLocalRebindTests
{
    private const string Helpers = """
        sealed class Box(int v) { public int V = v; }
        static class H
        {
            public static long F(out Box a, long v) { a = new Box(7); return v * 100; }
        }
        """;

    public static IEnumerable<object[]> ConflictRows()
    {
        yield return ["nl14-ref-local-rebound-later", """
            Box b1 = new Box(1);
            Box b2 = new Box(2);
            ref Box r = ref b1;
            long k = H.F(out r, (r = ref b2).V);
            WriteLine(k + b1.V + b2.V);
            """];

        yield return ["nl15-ref-local-rebind-expr-later", """
            Box b1 = new Box(1);
            Box b2 = new Box(2);
            ref Box r = ref b1;
            long k = H.F(out r, 1 + (r = ref b2).V);
            WriteLine(k + b1.V + b2.V);
            """];

        yield return ["read-without-rebind", """
            Box b1 = new Box(1);
            ref Box r = ref b1;
            long k = H.F(out r, r.V);
            WriteLine(k + b1.V);
            """];

        yield return ["projected-out-same-field-after-rebind", ProjectedFieldWitness("A")];
        yield return ["deep-out-same-leaf-after-rebind", DeepProjectedFieldWitness("X")];
    }

    [Theory]
    [MemberData(nameof(ConflictRows))]
    public async Task LaterArgumentCannotReadReservedRefLocal(string shape, string source)
    {
        var result = await Round12RuleWitness.CheckAllAsync(source + "\n" + Helpers);
        Assert.Equal(new[] { "VIB003" }, result.Stage0);
        Assert.Equal(new[] { "VIB003" }, result.Analyzer);
        Assert.True(result.Self.SequenceEqual(new[] { "VIB003" }), $"{shape}: expected exactly VIB003:\n{result.SelfOutput}");
    }

    [Fact]
    public Task LaterArgumentCanRebindUnrelatedRefLocal() => Round12RuleWitness.AcceptAsync("""
        Box b1 = new Box(1);
        Box b2 = new Box(2);
        Box b3 = new Box(3);
        ref Box r = ref b1;
        long k = H.F(out b3, (r = ref b2).V);
        WriteLine(k + b1.V + r.V + b3.V);
        """ + "\n" + Helpers, "210\n");

    [Fact]
    public Task CanRebindRefLocalAfterOutCall() => Round12RuleWitness.AcceptAsync("""
        Box b1 = new Box(1);
        Box b2 = new Box(2);
        ref Box r = ref b1;
        long k = H.F(out r, 2);
        r = ref b2;
        WriteLine(k + b1.V + r.V);
        """ + "\n" + Helpers, "209\n");

    // N145: `out r.A` keeps both `r.A` and the old `s1.A`, so the rebinding argument may still read the old `s1.B`.
    [Fact]
    public Task CanReadOriginalOwnerSiblingAfterRebindingRefLocal() =>
        Round12RuleWitness.AcceptAsync(OriginalOwnerWitness("B"), "610790\n");

    [Fact]
    public Task CannotReadOriginalOwnerOutFieldAfterRebindingRefLocal() =>
        Round12RuleWitness.RejectAsync(OriginalOwnerWitness("A"), "VIB003", exact: true, requireNoWarnings: true);

    [Fact]
    public Task CanReadSiblingFieldThroughRefLocalUnderOut() => Round12RuleWitness.AcceptAsync("""
        var s = new S(10, 20);
        ref S r = ref s;
        long k = F(out r.A, 1 + r.B);
        WriteLine(k + s.A + s.B);
        static long F(out int a, int b) { a = 700; return b * 10000; }
        struct S(int a, int b) { public int A = a; public int B = b; }
        """, "210720\n");

    // Two `out` targets of different fields, and an `out` named before the input of `TryParse`, which Stage-0 only reserves.
    [Theory]
    [InlineData("Set(out r.X, out r.Y); WriteLine(s.X + s.Y); static void Set(out int a, out int b) { a = 3; b = 4; }", "7\n")]
    [InlineData("Set(out r.X, ref r.Y); WriteLine(s.X + s.Y); static void Set(out int a, ref int b) { a = 3; b += 4; }", "9\n")]
    [InlineData("bool ok = int.TryParse(result: out r.X, s: Text(ref r.Y)); WriteLine(ok); WriteLine(s.X + s.Y); static string Text(ref int y) { y = 7; return \"5\"; }", "True\n12\n")]
    public Task OutFieldThroughRefLocalLeavesTheSiblingFree(string body, string expected) =>
        Round12RuleWitness.AcceptAsync(OutThroughRef(body), expected);

    [Theory]
    [InlineData("Set(out r.X, out r.X); WriteLine(s.X + s.Y); static void Set(out int a, out int b) { a = 3; b = 4; }", "VIB002")]
    [InlineData("bool ok = int.TryParse(result: out r.X, s: Text(ref r.X)); WriteLine(ok); WriteLine(s.X + s.Y); static string Text(ref int y) { y = 7; return \"5\"; }", "VIB003")]
    public Task OutFieldThroughRefLocalStillRejectsTheSameField(string body, string id) =>
        Round12RuleWitness.RejectAsync(OutThroughRef(body), id, exact: true, requireNoWarnings: true);

    // Known sound difference: a branching later argument makes Stage-0 capture the target before it, and that capture borrows
    // the whole owner.
    [Fact]
    public async Task BranchingLaterArgumentIsAKnownDifference()
    {
        var result = await Round12RuleWitness.CheckAllAsync("""
            var s1 = new S(10, 20);
            ref S r = ref s1;
            bool f = true;
            long k = F(out r.A, f ? s1.B : 0);
            WriteLine(k + s1.A);
            static long F(out int a, int b) { a = 700; return b * 10000; }
            struct S(int a, int b) { public int A = a; public int B = b; }
            """, requireNoWarnings: true);
        Assert.Equal(new[] { "VIB003" }, result.Stage0);
        Assert.Equal(new[] { "VIB003" }, result.Analyzer);
        Assert.True(result.Self.Length == 0, $"known sound difference, vib-self accepts:\n{result.SelfOutput}");
    }

    [Fact]
    public Task CanReadSiblingFieldAfterRebindingRefLocal() =>
        Round12RuleWitness.AcceptAsync(ProjectedFieldWitness("B"), "410790\n");

    [Fact]
    public Task CanReadDeepSiblingFieldAfterRebindingRefLocal() =>
        Round12RuleWitness.AcceptAsync(DeepProjectedFieldWitness("Y"), "8\n5\n");

    [Fact]
    public Task CanReadDeepSiblingFieldAfterRebindingRefLocal_WithoutOutReservation() =>
        Round12RuleWitness.AcceptAsync("""
            Root s1 = new Root();
            Root s2 = new Root();
            ref Root r = ref s1;
            ref int a = ref r.M.L.X;
            r = ref s2;
            WriteLine(r.M.L.Y);
            WriteLine(a);
            """ + "\n" + DeepTypes, "0\n0\n");

    private static string OutThroughRef(string body) =>
        "var s = new S(1, 2);\nref S r = ref s;\n" + body + "\npublic struct S(int x, int y) { public int X = x; public int Y = y; }";

    private static string OriginalOwnerWitness(string ownerField) => $$"""
        var s1 = new S(10, 20);
        var s2 = new S(30, 40);
        ref S r = ref s1;
        long k = F(out r.A, 1 + (r = ref s2).B + s1.{{ownerField}});
        WriteLine(k + s1.A + s1.B + s2.A + s2.B);
        static long F(out int a, int b) { a = 700; return b * 10000; }
        struct S(int a, int b) { public int A = a; public int B = b; }
        """;

    private static string ProjectedFieldWitness(string readField) => $$"""
        var s1 = new S(10, 20);
        var s2 = new S(30, 40);
        ref S r = ref s1;
        long k = F(out r.A, 1 + (r = ref s2).{{readField}});
        WriteLine(k + s1.A + s1.B + s2.A + s2.B);
        static long F(out int a, int b) { a = 700; return b * 10000; }
        struct S(int a, int b) { public int A = a; public int B = b; }
        """;

    private static string DeepProjectedFieldWitness(string readField) => $$"""
        Root s1 = new Root();
        Root s2 = new Root();
        s2.M.L.Y = 7;
        ref Root r = ref s1;
        WriteLine(F(out r.M.L.X, 1 + (r = ref s2).M.L.{{readField}}));
        WriteLine(s1.M.L.X);
        static int F(out int a, int b) { a = 5; return b; }
        """ + "\n" + DeepTypes;

    private const string DeepTypes = """
        public struct Root { public Mid M; }
        public struct Mid { public Leaf L; }
        public struct Leaf { public int X; public int Y; }
        """;
}
