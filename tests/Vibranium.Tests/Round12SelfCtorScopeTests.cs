using System.Collections.Generic;
using System.Threading.Tasks;
using Xunit;

namespace Vibranium.Tests;

// A field initializer in vib-self sees what C# shows it (N52, N79): a primary constructor's parameters, but no other
// constructor's parameters and no constructor body's local functions. Expected output and C# errors are .NET's.
// "Proof" rows fail without that rule; "control" rows also pass without it.
public sealed class Round12SelfCtorScopeTests
{
    public static IEnumerable<object[]> Accepted()
    {
        // Proof: A read the parameter (99).
        yield return ["const-over-ctor-parameter", """
            var c = new C(99);
            WriteLine(c.A);
            WriteLine(c.B);
            class C
            {
                const int x = 7;
                public int A = x;
                public int B;
                public C(int x) { B = x; }
            }
            """, "7\n99\n"];
        // Proof: A read each overload's parameter.
        yield return ["const-over-ctor-parameter-struct-overloads", """
            var one = new S(3);
            WriteLine(one.A);
            var two = new S(99, 1);
            WriteLine(two.A);
            struct S
            {
                const int x = 7;
                public int A = x;
                public S(int x) { WriteLine(x); }
                public S(int x, int y) { WriteLine(x + y); }
            }
            """, "3\n7\n100\n7\n"];
        // Proof: A read the parameter in the open bind and in the specialization.
        yield return ["const-over-ctor-parameter-generic", """
            WriteLine(new C<int>(99).A);
            class C<T>
            {
                const int x = 7;
                public int A = x;
                public C(int x) { WriteLine(x); }
            }
            """, "99\n7\n"];
        // Proof: A read the parameter.
        yield return ["string-const-over-ctor-parameter", """
            var c = new C("param");
            WriteLine(c.A);
            WriteLine(c.B);
            class C
            {
                const string x = "const";
                public string A = x;
                public string B;
                public C(string x) { B = x; }
            }
            """, "const\nparam\n"];
        // Proof: rejected, the initializer bound the string parameter.
        yield return ["const-over-ctor-parameter-of-another-type", """
            var c = new C("hello");
            WriteLine(c.A);
            class C
            {
                const int x = 7;
                public int A = x;
                public C(string x) { WriteLine(x); }
            }
            """, "hello\n7\n"];
        // Proof: the initializer called the constructor's local function (99).
        yield return ["method-over-ctor-local-function", """
            WriteLine(new C().A);
            class C
            {
                public int A = Pick();
                public static int Pick() => 7;
                public C()
                {
                    WriteLine(Pick());
                    static int Pick() => 99;
                }
            }
            """, "99\n7\n"];
        // Proof: rejected as a second declaration of the parameter.
        yield return ["out-variable-named-like-ctor-parameter", """
            var c = new C(5);
            WriteLine(c.A);
            WriteLine(c.B);
            class C
            {
                public bool A = int.TryParse("1", out int v);
                public bool B = int.TryParse("x", out int v);
                public C(int v) { WriteLine(v); }
            }
            """, "5\nTrue\nFalse\n"];
        // Proof: rejected as a second declaration of the local function.
        yield return ["out-variable-named-like-ctor-local-function", """
            var c = new C();
            WriteLine(c.A);
            class C
            {
                public int A = Read(int.TryParse("41", out int Next), Next);
                static int Read(bool parsed, int value) => parsed ? value : 0;
                public C()
                {
                    WriteLine(Next());
                    static int Next() => 2;
                }
            }
            """, "2\n41\n"];
        // Proof: rejected as a second declaration of the primary parameter.
        yield return ["out-variable-shadows-primary-parameter", """
            var c = new C(8);
            WriteLine(c.Before);
            WriteLine(c.Inner);
            WriteLine(c.After);
            class C(int v)
            {
                public int Before = v;
                public int Inner = Read(int.TryParse("12", out int v), v);
                public int After = v;
                static int Read(bool parsed, int value) => parsed ? value : 0;
            }
            """, "8\n12\n8\n"];
        // Proof: rejected as a second declaration of the primary parameter.
        yield return ["out-variable-shadows-struct-primary-parameter", """
            var s = new S(8);
            WriteLine(s.Parsed);
            WriteLine(s.Value);
            struct S(int v)
            {
                public bool Parsed = int.TryParse("9", out int v);
                public int Value = v;
            }
            """, "True\n8\n"];
        // Control: a primary parameter still wins over a constant of the type in its initializers.
        yield return ["primary-parameter-over-const", """
            var c = new C(1);
            WriteLine(c.B);
            class C(int k)
            {
                public const int k = 7;
                public int B = k + 1;
            }
            """, "2\n"];
    }

    [Theory]
    [MemberData(nameof(Accepted))]
    public async Task InitializerNamesMatchCSharp(string name, string source, string expected)
    {
        await Round12RuleWitness.AcceptAsync(source, expected);
        SelfRefCycleParity.AssertSelfIds(name, source, "", expectedStdout: expected);
    }

    public static IEnumerable<object[]> CSharpInvalid()
    {
        // Proof: accepted, A read the parameter.
        yield return ["ctor-parameter", """
            WriteLine(new C(1).A);
            class C
            {
                public int A = x;
                public C(int x) { WriteLine(x); }
            }
            """, "CS0103"];
        // Proof: accepted, B read the parameter instead of naming the instance field.
        yield return ["ctor-parameter-over-instance-field", """
            WriteLine(new C(1).B);
            class C
            {
                public int k = 7;
                public int B = k;
                public C(int k) { WriteLine(k); }
            }
            """, "CS0236"];
        // Proof: accepted, A called the local function.
        yield return ["ctor-local-function", """
            WriteLine(new C().A);
            class C
            {
                public int A = Only();
                public C()
                {
                    WriteLine(Only());
                    static int Only() => 1;
                }
            }
            """, "CS0103"];
        // Control: the initializer's own out variable hides the primary parameter before its declaration too.
        yield return ["primary-parameter-before-own-out-variable", """
            WriteLine(new C(1).A);
            class C(int k)
            {
                public int A = k + Set(out int k);
                static int Set(out int value) { value = 1; return 2; }
            }
            """, "CS0841"];
    }

    [Theory]
    [MemberData(nameof(CSharpInvalid))]
    public async Task InitializerRejectsWhatCSharpRejects(string name, string source, string csharpId)
    {
        await Round12SelfCSharpValidity.RejectAsync(source, csharpId);
        SelfRefCycleParity.AssertSelfIds(name, source, "VIB000");
    }
}
