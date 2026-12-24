using System.Threading.Tasks;
using Xunit;

namespace Vibranium.Tests;

public sealed class Round12SelfRefArgBindingTests
{
    [Theory]
    [InlineData("WriteLine(G(ref b, 2));", "static int G(ref Box a, int k) { a = new Box(k); return k; }")]
    [InlineData("WriteLine(G(ref b));", "static int G(ref Box a) { a = new Box(2); return 2; }")]
    [InlineData("int k = 2; WriteLine(G(ref b, k));", "static int G(ref Box a, int k) { a = new Box(k); return k; }")]
    [InlineData("WriteLine(H(2, ref b));", "static int H(int k, ref Box a) { a = new Box(k); return k; }")]
    [InlineData("WriteLine(G(out b, 2));", "static int G(out Box a, int k) { a = new Box(k); return k; }")]
    public Task MutableArgumentCannotReplaceBorrowedOptionPayload(string call, string callee)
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

        return Round12RuleWitness.RejectAsync(source, "VIB004", exact: true, requireNoWarnings: true);
    }

    [Fact]
    public Task RefArgumentCanReplaceOwnedLocalBeforeAnotherArgument() => Round12RuleWitness.AcceptAsync("""
        Box x = new Box(1);
        WriteLine(G(ref x, 2));
        WriteLine(x.V);
        static int G(ref Box a, int k) { a = new Box(k); return k; }
        public sealed class Box(int v) { public int V = v; }
        """, "2\n2\n");
}
