using System.Threading.Tasks;
using Xunit;

namespace Vibranium.Tests;

public sealed class Round12SelfRefArgBindingTests
{
    [Theory]
    [InlineData("ref-first-literal", "WriteLine(G(ref b, 2));", "static int G(ref Box a, int k) { a = new Box(k); return k; }")]
    [InlineData("ref-only", "WriteLine(G(ref b));", "static int G(ref Box a) { a = new Box(2); return 2; }")]
    [InlineData("ref-first-local", "int k = 2; WriteLine(G(ref b, k));", "static int G(ref Box a, int k) { a = new Box(k); return k; }")]
    [InlineData("ref-second", "WriteLine(H(2, ref b));", "static int H(int k, ref Box a) { a = new Box(k); return k; }")]
    [InlineData("out-first-literal", "WriteLine(G(out b, 2));", "static int G(out Box a, int k) { a = new Box(k); return k; }")]
    public async Task MutableArgumentCannotReplaceBorrowedOptionPayload(string shape, string call, string callee)
    {
        string source = $$"""
            Option<Box> o = Some(new Box(1));
            OptionMut<Box> om = o.AsMut();
            if (om is Some<Box>(var b))
            {
                {{call}}
            }
            WriteLine(o.IsSome);
            {{callee}}
            public sealed class Box(int v) { public int V = v; }
            """;

        var result = await Round12RuleWitness.CheckAllAsync(source);
        const string expected = "VIB004";
        Assert.True(result.Self is [expected] && result.Stage0 is [expected],
            $"{shape}: expected [{expected}] on both frontends; " +
            $"vib-self [{string.Join(", ", result.Self)}]; Stage-0 [{string.Join(", ", result.Stage0)}]");
    }

    [Fact]
    public Task BorrowedOptionPayloadCanBeAMutableReceiver() => Round12RuleWitness.AcceptAsync("""
        Option<Node> o = Some(new Node());
        if (o.AsMut() is Some<Node>(var n)) { n.V = 5; n.Add(1); }
        WriteLine(o.Unwrap().V);
        sealed class Node { public int V = 1; [Mut] public void Add(int d) { V += d; } }
        """, "6\n");

    [Fact]
    public Task RefArgumentCanReplaceOwnedLocalBeforeAnotherArgument() => Round12RuleWitness.AcceptAsync("""
        Box x = new Box(1);
        WriteLine(G(ref x, 2));
        WriteLine(x.V);
        static int G(ref Box a, int k) { a = new Box(k); return k; }
        public sealed class Box(int v) { public int V = v; }
        """, "2\n2\n");
}
