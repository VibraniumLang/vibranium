using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Xunit;

namespace Vibranium.Tests;

// Inside a type, vib-self finds what C# finds (N52, N78, N79): a member hides a primary constructor's parameter, and a
// nested type or a type parameter hides an outer constant. Expected output and C# errors are .NET's.
// "Proof" rows fail without that rule; "control" rows also pass without it.
public sealed class Round12SelfCtorScopeMemberTests
{
    public static IEnumerable<object[]> Accepted()
    {
        // Proof: Read returned the parameter (5).
        yield return ["property-over-primary-parameter", """
            var c = new C(5);
            WriteLine(c.V);
            WriteLine(c.Read());
            class C(int k)
            {
                public int V = k;
                public int k => 99;
                public int Read() => k;
            }
            """, "5\n99\n"];
        // Proof: Read used the parameter (505).
        yield return ["static-property-over-primary-parameter", """
            var c = new C(5);
            WriteLine(c.Read());
            class C(int k)
            {
                public int Seen = k;
                public static int k => 7;
                public int Read() => k * 100 + Seen;
            }
            """, "705\n"];
        // Proof: rejected, Read captured a ref-like parameter.
        yield return ["property-over-ref-like-primary-parameter", """
            Span<int> items = [1, 2, 3];
            var h = new Holder(items);
            WriteLine(h.Len);
            WriteLine(h.Read());
            class Holder(Span<int> p)
            {
                public int Len = p.Length;
                int p => 99;
                public int Read() => p;
            }
            """, "3\n99\n"];
        // Proof: rejected, the parameter moved into the field and again into captured storage.
        yield return ["property-over-moved-primary-parameter", """
            var c = new C([1, 2, 3]);
            WriteLine(c.Total());
            class C(Vec<int> v)
            {
                Vec<int> items = v;
                int v => 10;
                public int Total() => v + items.Count;
            }
            """, "13\n"];
        // Proof: the field and the captured storage had one name, and Read printed 1.
        yield return ["field-spelled-like-captured-storage", """
            var c = new C(1);
            WriteLine(c.Read());
            class C(int v)
            {
                public int __pctor_v = 7;
                public int Read() => v * 10 + __pctor_v;
            }
            """, "17\n"];
        // Proof: rejected, the static members captured the parameter after it had moved into Kept.
        yield return ["color-color-static-members-capture-nothing", """
            var h = new Holder(new Color());
            WriteLine(h.Read());
            WriteLine(h.Kept.Items.Count);
            class Color
            {
                public const int Green = 4;
                public Vec<int> Items = [7];
                public static int Twice(int x) => x * 2;
            }
            class Holder(Color Color)
            {
                public Color Kept = Color;
                public int Read() => Color.Twice(Color.Green);
            }
            """, "8\n1\n"];
        // Control: an instance member of the same shape still captures.
        yield return ["color-color-instance-member-captures", """
            var h = new Holder(new Color());
            WriteLine(h.Read());
            class Color
            {
                public const int Green = 4;
                public int Shade = 6;
            }
            class Holder(Color Color)
            {
                public int Read() => Color.Shade * 10 + Color.Green;
            }
            """, "64\n"];
        // Control: an initializer's owned out variable hides the captured parameter.
        yield return ["out-variable-shadows-captured-owned-parameter", """
            var c = new C([1, 2, 3]);
            WriteLine(c.N);
            WriteLine(c.Count());
            class C(Vec<int> v)
            {
                public int N = Make(out Vec<int> v) + v.Count;
                public int Count() => v.Count;
                static int Make(out Vec<int> r) { r = [4]; return 1; }
            }
            """, "2\n3\n"];
        // Control: a generic nested type is another name than the parameter.
        yield return ["generic-nested-type-beside-primary-parameter", """
            var c = new C(5);
            WriteLine(c.Read());
            class C(int K)
            {
                public class K<T> { }
                public int Read() => K;
            }
            """, "5\n"];
        // Control: nor does a generic nested type hide an outer constant.
        yield return ["generic-nested-type-beside-outer-const", """
            WriteLine(O.C.A);
            static class O
            {
                public const int K = 9;
                public static class C
                {
                    public class K<T> { }
                    public const int A = K;
                }
            }
            """, "9\n"];
        // Control: a method's type parameters are not in scope in its own attributes.
        yield return ["method-type-parameter-outside-its-attribute", """
            int v = 4;
            WriteLine(C.Pick<int>(ref v));
            static class C
            {
                const string K = "x";
                [return: LifetimeOf(K)] public static ref int Pick<K>(ref int x) => ref x;
            }
            """, "4\n"];
        // Control: the same for a local function.
        yield return ["local-type-parameter-outside-its-attribute", """
            int v = 4;
            WriteLine(C.Read(ref v));
            static class C
            {
                const string K = "x";
                public static int Read(ref int v)
                {
                    [return: LifetimeOf(K)] static ref int Pick<K>(ref int x) => ref x;
                    return Pick<int>(ref v);
                }
            }
            """, "4\n"];
    }

    [Theory]
    [MemberData(nameof(Accepted))]
    public async Task MemberNamesMatchCSharp(string name, string source, string expected)
    {
        await Round12RuleWitness.AcceptAsync(source, expected);
        SelfRefCycleParity.AssertSelfIds(name, source, "", expectedStdout: expected);
    }

    private const string NotConstantField = "Initializer of 'const' field must be a compile-time constant expression (CS0133).";
    private const string NotConstantEnum = "Enum member initializer must be a compile-time constant expression (CS0133).";
    private const string NotConstantName = "LifetimeOf arguments must be string literals or constant string names (CS1503 for non-string arguments).";

    // All rows are proofs: vib-self accepted each. The diagnostic is reported at the /*at*/ mark.
    public static IEnumerable<object[]> CSharpInvalid()
    {
        yield return ["nested-type-over-outer-const", """
            WriteLine(1);
            static class O
            {
                public const int K = 9;
                public static class C
                {
                    public class K { }
                    public const int /*at*/A = K;
                }
            }
            """, "CS0119", NotConstantField];
        yield return ["type-parameter-over-outer-const", """
            WriteLine(1);
            static class O
            {
                public const int K = 9;
                public class C<K> { public const int /*at*/A = K; }
            }
            """, "CS0119", NotConstantField];
        yield return ["nested-type-over-outer-const-in-enum", """
            WriteLine(1);
            static class O
            {
                public const int K = 9;
                public static class C
                {
                    public class K { }
                    public enum E { /*at*/A = K }
                }
            }
            """, "CS0119", NotConstantEnum];
        yield return ["type-parameter-over-outer-const-in-attribute", """
            WriteLine(1);
            static class O
            {
                public const string K = "x";
                public static class C<K>
                {
                    [return: LifetimeOf(/*at*/K)] public static ref int Pick(ref int x) => ref x;
                }
            }
            """, "CS0119", NotConstantName];
        yield return ["method-type-parameter-over-const-in-local-attribute", """
            WriteLine(1);
            static class C
            {
                const string K = "x";
                public static void M<K>()
                {
                    [return: LifetimeOf(/*at*/K)] static ref int Pick(ref int x) => ref x;
                }
            }
            """, "CS0119", NotConstantName];
        yield return ["method-type-parameter-over-primary-parameter", """
            WriteLine(1);
            class C(int p)
            {
                public int F<p>() => /*at*/p;
            }
            """, "CS0119", "Unresolved or captured identifier in Vibranium."];
        yield return ["this-does-not-name-a-primary-parameter", """
            var c = new C(1);
            WriteLine(c.Get());
            WriteLine(c.Own());
            class C(int p)
            {
                public int Get() => p;
                public int Own() => this/*at*/.p;
            }
            """, "CS1061", "Unsupported, unresolved, or inaccessible member access in Vibranium."];
    }

    [Theory]
    [MemberData(nameof(CSharpInvalid))]
    public async Task MemberNamesRejectWhatCSharpRejects(string name, string markedSource, string csharpId, string message)
    {
        const string mark = "/*at*/";
        int start = markedSource.IndexOf(mark, StringComparison.Ordinal);
        string source = markedSource.Remove(start, mark.Length);
        int line = 1 + source[..start].Count(c => c == '\n');
        int column = start - source.LastIndexOf('\n', start);
        await Round12SelfCSharpValidity.RejectAsync(source, csharpId);

        string temp = Directory.CreateTempSubdirectory("vibranium-member-names-").FullName;
        try
        {
            string path = Path.Combine(temp, "Program.cs");
            File.WriteAllText(path, source);
            foreach (var (driver, command, prefix) in LimitBounds.Drivers())
            {
                var (exit, output, error) = Round12RuleWitness.Run(command, null, [.. prefix, "check", path, "--sysroot", LimitBounds.Src]);
                Assert.True(exit == 1, $"{name}: {driver} exit {exit}:\n{output}{error}");
                Assert.Equal(new[] { $"({line},{column}): error VIB000: {message}" },
                    Regex.Matches(output + error, @"\(\d+,\d+\): error VIB\d{3}: [^\r\n]*").Select(match => match.Value).ToArray());
            }
        }
        finally
        {
            Directory.Delete(temp, recursive: true);
        }
    }
}
