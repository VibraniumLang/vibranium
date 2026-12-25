using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Xunit;

namespace Vibranium.Tests;

// The constant-condition cut looks a name up as C# does: a nearer import or a type parameter hides an alias,
// and a qualified or nearby type is not the first one of its name. Expected output is .NET's.
public sealed class Round12SelfCtorScopeConditionTests
{
    public static IEnumerable<object[]> Accepted()
    {
        yield return ["the-type-of-the-nearer-namespace-owns-the-name", """
            WriteLine(B.U.F());
            namespace A { static class D { public const int K = 1; } }
            namespace B
            {
                static class D { public static int K => 1; }
                static class U { public static int F() { if (D.K == 1) return 1; return 0; } }
            }
            """, "1\n"];
        yield return ["type-parameter-hides-an-alias", """
            using A = System.Int32;
            WriteLine(5);
            static class T { public static bool F<A>() { if (default(A) == null) return true; return false; } }
            """, "5\n"];
    }

    [Theory]
    [MemberData(nameof(Accepted))]
    public async Task ConditionsMatchCSharp(string name, string source, string expected)
    {
        await Round12RuleWitness.AcceptAsync(source, expected);
        SelfRefCycleParity.AssertSelfIds(name, source, "", expectedStdout: expected);
    }

    private const string ConstantCondition =
        "Constant conditions, guards and switch selectors are not supported in Vibranium v0.2; only while (true), do ... while (true) and for (;;) may use a constant condition.";

    // Each diagnostic is reported at the matching /*at*/ mark.
    public static IEnumerable<object[]> CSharpInvalid()
    {
        yield return ["nearer-import-hides-an-outer-alias", """
            using A = global::S;
            WriteLine(0);
            N.T.F();
            struct S { }
            namespace M { enum A { X } }
            namespace N
            {
                using M;
                static class T { public static void F() { if (/*at*/default(A) == default(A)) { } } }
            }
            """, "VIB000", new[] { ConstantCondition }];
        yield return ["alias-wins-over-an-import-of-its-level", """
            using A = M.E;
            using N;
            WriteLine(0);
            if (/*at*/default(A) == default(A)) { }
            namespace M { enum E { X } }
            namespace N { struct A { } }
            """, "VIB000", new[] { ConstantCondition }];
        yield return ["qualified-owner-is-not-the-first-of-its-name", """
            WriteLine(0);
            if (/*at*/A.D.K == 2) { }
            namespace A { static class D { public const int K = B.D.K + 1; } }
            namespace B { static class D { public const int K = 1; } }
            """, "VIB000", new[] { ConstantCondition }];
    }

    [Theory]
    [MemberData(nameof(CSharpInvalid))]
    public async Task ConditionsRejectWhatCSharpRejects(string name, string markedSource, string csharpId, string[] messages)
    {
        const string mark = "/*at*/";
        string source = markedSource;
        var expected = new List<string>();
        foreach (string message in messages)
        {
            int start = source.IndexOf(mark, StringComparison.Ordinal);
            source = source.Remove(start, mark.Length);
            int line = 1 + source[..start].Count(c => c == '\n');
            int column = start - source.LastIndexOf('\n', start);
            expected.Add($"({line},{column}): error VIB000: {message}");
        }
        await Round12SelfCSharpValidity.RejectAsync(source, csharpId);

        string temp = Directory.CreateTempSubdirectory("vibranium-condition-names-").FullName;
        try
        {
            string path = Path.Combine(temp, "Program.cs");
            File.WriteAllText(path, source);
            foreach (var (driver, command, prefix) in LimitBounds.Drivers())
            {
                var (exit, output, error) = Round12RuleWitness.Run(command, null, [.. prefix, "check", path, "--sysroot", LimitBounds.Src]);
                Assert.True(exit == 1, $"{name}: {driver} exit {exit}:\n{output}{error}");
                Assert.Equal(expected,
                    Regex.Matches(output + error, @"\(\d+,\d+\): error VIB\d{3}: [^\r\n]*").Select(match => match.Value).ToArray());
            }
        }
        finally
        {
            Directory.Delete(temp, recursive: true);
        }
    }
}
