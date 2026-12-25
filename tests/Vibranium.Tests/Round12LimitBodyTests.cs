using Xunit;
using Xunit.Abstractions;

namespace Vibranium.Tests;

// Row 5 (10,000 statements) and row 6 (10,000 locals).
[Collection(Round12Limit.TimedChecks)]
public sealed class Round12LimitBodyCheckTests(ITestOutputHelper output)
{
    public static TheoryData<string, string> Rows => Round12Limit.CheckRows("row5-statements-10000", "row5-operator-statements-10000", "row6-locals-10000");

    [Theory]
    [MemberData(nameof(Rows))]
    public void Check(string profile, string compiler) => Round12Limit.Check(output, profile, compiler);
}

public sealed class Round12LimitBodyRunTests(ITestOutputHelper output)
{
    public static TheoryData<string> Rows => new()
    {
        "row5-statements-10000",
        "row5-operator-statements-10000",
        "row6-locals-10000",
    };

    [Theory]
    [MemberData(nameof(Rows))]
    public void BuildAndRun(string profile) => Round12Limit.Execute(output, profile);
}
