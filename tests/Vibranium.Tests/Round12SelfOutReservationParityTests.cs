using System.Threading.Tasks;
using Xunit;

namespace Vibranium.Tests;

public sealed class Round12SelfOutReservationParityTests
{
    private const string RefOut = """
        static ref Box RefOut([UnscopedRef] out Box x, long v)
        {
            x = new Box((int)v + 7);
            return ref x;
        }
        sealed class Box(int v) { public int V = v; }
        """;

    [Fact]
    public Task RefReturnFromOut_AllowsOwnerReadAfterLastRefUse() => Round12RuleWitness.AcceptAsync("""
        using System.Diagnostics.CodeAnalysis;
        int sum = 0;
        for (int i = 0; i < 3; i++)
        {
            Box x;
            ref Box r = ref RefOut(out x, 2);
            sum += r.V + x.V;
        }
        WriteLine(sum);
        """ + "\n" + RefOut, "54\n");

    [Fact]
    public Task ReversedTryParse_AllowsReadOfOutField() => Round12RuleWitness.AcceptAsync("""
        var p = new P(0);
        bool ok = int.TryParse(result: out p.V, s: p.V == 0 ? "5" : "6");
        WriteLine(ok);
        WriteLine(p.V);
        struct P(int v) { public int V = v; }
        """, "True\n5\n");

    [Fact]
    public Task ReversedTryParse_KeepsOutAddressAcrossRefRebind() => Round12RuleWitness.AcceptAsync("""
        var first = new P(1);
        var second = new P(0);
        ref P r = ref first;
        bool ok = int.TryParse(result: out r.V, s: (r = ref second).V == 0 ? "5" : "6");
        WriteLine(ok);
        WriteLine(first.V);
        WriteLine(second.V);
        struct P(int v) { public int V = v; }
        """, "True\n5\n0\n");

    [Fact]
    public Task OrdinaryOut_RejectsReadInLaterArgument() => AssertExclusiveConflictAsync("""
        var p = new P(0);
        F(out p.V, p.V);
        static void F(out int result, int value) { result = value + 1; }
        struct P(int v) { public int V = v; }
        """);

    [Fact]
    public Task RefReturnFromOut_RejectsLaterWriteWhileResultIsBorrowed() => AssertExclusiveConflictAsync("""
        using System.Diagnostics.CodeAnalysis;
        Box x;
        WriteLine(Read(ref RefOut(out x, 2), Replace(out x)));
        static int Read(ref Box x, int v) => x.V + v;
        static int Replace(out Box x) { x = new Box(11); return 1; }
        """ + "\n" + RefOut);

    private static async Task AssertExclusiveConflictAsync(string source)
    {
        var result = await Round12RuleWitness.CheckAllAsync(source);
        string[] expected = ["VIB003"];
        Assert.Equal(expected, result.Stage0);
        Assert.Equal(expected, result.Analyzer);
        Assert.Equal(expected, result.Self);
    }
}
