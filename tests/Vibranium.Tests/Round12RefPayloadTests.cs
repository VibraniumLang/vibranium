using System.Threading.Tasks;
using Xunit;

namespace Vibranium.Tests;

// `ref s.Value` on a Core wrapper names the wrapper's own storage. Stage-0 accepted these programs and then emitted a
// field address into a type without that field, which LLVM rejects for a scalar or class payload.
public sealed class Round12RefPayloadTests
{
    [Theory]
    [InlineData("int-local", "var s = Some(5);\nref readonly int r = ref s.Value;\nWriteLine(r);\n", "5\n")]
    [InlineData("ok-and-err", "var o = Ok(6);\nref readonly int a = ref o.Value;\nvar e = Err(7);\nref readonly int b = ref e.Error;\nWriteLine(a + b);\n", "13\n")]
    [InlineData("reassigned", "var x = Some(1);\nvar y = Some(2);\nref readonly int r = ref x.Value;\nWriteLine(r);\nr = ref y.Value;\nWriteLine(r);\n", "1\n2\n")]
    [InlineData("returned", "var s = Some(8);\nWriteLine(F(in s));\nstatic ref readonly int F(in Some<int> w) => ref w.Value;\n", "8\n")]
    [InlineData("class-field", "var h = new H();\nref readonly int r = ref h.W.Value;\nWriteLine(r);\nsealed class H { public Some<int> W = Some(4); }\n", "4\n")]
    [InlineData("struct-payload", "var s = Some(new P(7));\nref readonly P r = ref s.Value;\nWriteLine(r.X);\npublic readonly struct P(int x) { public readonly int X = x; }\n", "7\n")]
    [InlineData("class-payload", "var s = Some(new Box(3));\nref readonly Box b = ref s.Value;\nWriteLine(b.V);\nsealed class Box(int v) { public int V = v; }\n", "3\n")]
    public Task AReferenceToAWrapperPayloadReadsTheWrapper(string shape, string source, string expected) =>
        Stage0Parity.AssertCleanAsync(shape, source, expected);

    [Fact]
    public Task AWrapperBorrowedThroughItsPayloadCannotBeOverwritten() => Round12SwitchGuardBorrowTests.AssertRoslynIdsAsync(
        "borrowed-wrapper", "var s = Some(5);\nref readonly int r = ref s.Value;\ns = Some(6);\nWriteLine(r);\n", "VIB003");
}
