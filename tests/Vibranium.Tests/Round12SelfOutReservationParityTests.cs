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
    public Task RefReturnFromOut_RejectsNextOutWriteWhilePriorAliasIsLive() => AssertExclusiveConflictAsync("""
        using System.Diagnostics.CodeAnalysis;
        Box seed = new Box(0);
        var x = new Box(1);
        ref readonly Box previous = ref seed;
        for (int i = 0; i < 3; i++)
        {
            ref Box current = ref RefOut(out x, 2);
            ref readonly Box next = ref current;
            WriteLine(previous.V);
            previous = ref next;
        }
        """ + "\n" + RefOut);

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
        var result = await Round12RuleWitness.CheckAllAsync(source, requireNoWarnings: true);
        string[] expected = ["VIB003"];
        Assert.Equal(expected, result.Stage0);
        Assert.Equal(expected, result.Analyzer);
        Assert.Equal(expected, result.Self);
    }
}
