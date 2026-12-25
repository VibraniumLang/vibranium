using Xunit;
using Xunit.Abstractions;

namespace Vibranium.Tests;

// Row 4 (1,000 switch choices), row 7 (1,000 ref re-points) and row 8 (100 ref or view locals).
[Collection(Round12Limit.TimedChecks)]
public sealed class Round12LimitFlowCheckTests(ITestOutputHelper output)
{
    public static TheoryData<string, string> Rows => Round12Limit.CheckRows("row4-switch-statement-1000", "row4-switch-expression-1000", "row7-repoints-2-owners", "row7-repoints-90-owners", "row8-ref-locals-100", "row8-view-locals-100");

    [Theory]
    [MemberData(nameof(Rows))]
    public void Check(string profile, string compiler) => Round12Limit.Check(output, profile, compiler);
}

public sealed class Round12LimitFlowRunTests(ITestOutputHelper output)
{
    public static TheoryData<string> Rows => new()
    {
        "row4-switch-statement-1000",
        "row4-switch-expression-1000",
        "row7-repoints-2-owners",
        "row7-repoints-90-owners",
        "row8-ref-locals-100",
        "row8-view-locals-100",
    };

    [Theory]
    [MemberData(nameof(Rows))]
    public void BuildAndRun(string profile) => Round12Limit.Execute(output, profile);
}
