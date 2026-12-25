using Xunit;
using Xunit.Abstractions;

namespace Vibranium.Tests;

// Background, row 1 (nesting 64), row 2 (100 else-if links) and row 3 (500 operands).
[Collection(Round12Limit.TimedChecks)]
public sealed class Round12LimitNestingCheckTests(ITestOutputHelper output)
{
    public static TheoryData<string, string> Rows => Round12Limit.CheckRows("background", "row1-blocks-64", "row1-calls-64", "row1-guarded-switches-64", "row1-ifs-64", "row2-else-if-100", "row3-sum-500", "row3-and-500");

    [Theory]
    [MemberData(nameof(Rows))]
    public void Check(string profile, string compiler) => Round12Limit.Check(output, profile, compiler);
}

public sealed class Round12LimitNestingRunTests(ITestOutputHelper output)
{
    public static TheoryData<string> Rows => new()
    {
        "background",
        "row1-blocks-64",
        "row1-calls-64",
        "row1-guarded-switches-64",
        "row1-ifs-64",
        "row2-else-if-100",
        "row3-sum-500",
        "row3-and-500",
    };

    [Theory]
    [MemberData(nameof(Rows))]
    public void BuildAndRun(string profile) => Round12Limit.Execute(output, profile);
}
