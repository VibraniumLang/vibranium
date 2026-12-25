using Xunit;
using Xunit.Abstractions;

namespace Vibranium.Tests;

// Row 9 (255 parameters), row 10 (10,000 members) and row 13 (100 local functions).
[Collection(Round12Limit.TimedChecks)]
public sealed class Round12LimitMemberCheckTests(ITestOutputHelper output)
{
    public static TheoryData<string, string> Rows => Round12Limit.CheckRows("row9-parameters-255-positional", "row9-parameters-255-named", "row10-consts-10000", "row10-methods-10000", "row13-local-functions-100");

    [Theory]
    [MemberData(nameof(Rows))]
    public void Check(string profile, string compiler) => Round12Limit.Check(output, profile, compiler);
}

public sealed class Round12LimitMemberRunTests(ITestOutputHelper output)
{
    public static TheoryData<string> Rows => new()
    {
        "row9-parameters-255-positional",
        "row9-parameters-255-named",
        "row10-consts-10000",
        "row10-methods-10000",
        "row13-local-functions-100",
    };

    [Theory]
    [MemberData(nameof(Rows))]
    public void BuildAndRun(string profile) => Round12Limit.Execute(output, profile);
}
