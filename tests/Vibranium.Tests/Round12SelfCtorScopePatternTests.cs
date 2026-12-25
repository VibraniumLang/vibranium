using System.Collections.Generic;
using System.Threading.Tasks;
using Xunit;

namespace Vibranium.Tests;

// `Ok.X` in a pattern names whatever `Ok` means, not the union case. Expected output is .NET's.
public sealed class Round12SelfCtorScopePatternTests
{
    public static IEnumerable<object[]> Accepted()
    {
        yield return ["union-case-name-qualifies-a-constant", """
            var e = Ok.E.B;
            switch (e) { case Ok.E.B: WriteLine(1); break; default: WriteLine(2); break; }
            WriteLine(e is Ok.E.A ? 3 : 4);
            namespace Ok { enum E { A, B } }
            """, "1\n4\n"];
        yield return ["some-and-err-qualify-a-constant", """
            int code = 4;
            switch (code) { case Err.Code: WriteLine(3); break; default: WriteLine(5); break; }
            WriteLine(code switch { Err.Code => 6, _ => 7 });
            var s = Some.B;
            WriteLine(s switch { Some.A => 1, Some.B => 2, _ => 0 });
            enum Some { A, B }
            static class Err { public const int Code = 4; }
            """, "3\n6\n2\n"];
    }

    [Theory]
    [MemberData(nameof(Accepted))]
    public async Task PatternsMatchCSharp(string name, string source, string expected)
    {
        await Round12RuleWitness.AcceptAsync(source, expected);
        SelfRefCycleParity.AssertSelfIds(name, source, "", expectedStdout: expected);
    }
}
