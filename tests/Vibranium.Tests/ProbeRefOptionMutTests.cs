using System.Threading.Tasks;
using Xunit;

namespace Vibranium.Tests;

public sealed class ProbeRefOptionMutTests
{
    [Theory]
    [InlineData("ref-first-literal", "WriteLine(G(ref b, 2));", "static int G(ref Box a, int k) { a = new Box(k); return k; }")]
    [InlineData("ref-only", "WriteLine(G(ref b));", "static int G(ref Box a) { a = new Box(2); return 2; }")]
    [InlineData("ref-first-local", "int k = 2; WriteLine(G(ref b, k));", "static int G(ref Box a, int k) { a = new Box(k); return k; }")]
    [InlineData("ref-second", "WriteLine(H(2, ref b));", "static int H(int k, ref Box a) { a = new Box(k); return k; }")]
    public async Task RefArgumentCannotReplaceBorrowedOptionPayload(string shape, string call, string callee)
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
        if (result.Self is [expected] && result.Stage0 is [expected]) return;

        string message = $"{shape}: expected [{expected}] on both frontends; " +
            $"vib-self [{string.Join(", ", result.Self)}]; Stage-0 [{string.Join(", ", result.Stage0)}]";

        // The shared native harness requires acceptance by all three frontends.
        if (result.Self.Length == 0 && result.Stage0.Length == 0 && result.Analyzer.Length == 0)
        {
            var nativeError = await Record.ExceptionAsync(() => Round12RuleWitness.AcceptAsync(source, "2\nTrue\n"));
            message += $"\nNative ASan/LSan: {(nativeError is null ? "passed" : nativeError.ToString())}";
        }

        Assert.Fail(message);
    }
}
