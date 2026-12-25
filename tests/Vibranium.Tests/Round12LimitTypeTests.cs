using Xunit;
using Xunit.Abstractions;

namespace Vibranium.Tests;

// Row 11 (generic nesting 16, and 17 rejected) and row 12 (struct depth 64, 1,000 leaf fields).
[Collection(Round12Limit.TimedChecks)]
public sealed class Round12LimitTypeCheckTests(ITestOutputHelper output)
{
    public static TheoryData<string, string> Rows => Round12Limit.CheckRows("row11-generic-16", "row12-struct-depth-64", "row12-leaf-fields-1000-flat", "row12-leaf-fields-10x100");

    [Theory]
    [MemberData(nameof(Rows))]
    public void Check(string profile, string compiler) => Round12Limit.Check(output, profile, compiler);

    public static TheoryData<string, string> RejectRows => Round12Limit.CheckRows("row11-generic-17");

    [Theory]
    [MemberData(nameof(RejectRows))]
    public void Reject(string profile, string compiler) =>
        Round12Limit.Reject(output, profile, compiler, "generic type nesting");
}

public sealed class Round12LimitTypeRunTests(ITestOutputHelper output)
{
    public static TheoryData<string> Rows => new()
    {
        "row11-generic-16",
        "row12-struct-depth-64",
        "row12-leaf-fields-1000-flat",
        "row12-leaf-fields-10x100",
    };

    [Theory]
    [MemberData(nameof(Rows))]
    public void BuildAndRun(string profile) => Round12Limit.Execute(output, profile);
}
