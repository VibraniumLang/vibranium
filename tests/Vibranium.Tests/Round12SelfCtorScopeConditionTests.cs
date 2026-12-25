using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Xunit;

namespace Vibranium.Tests;

// The constant-condition cut looks a name up as C# does: a nearer import hides an alias,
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
        yield return ["property-hides-an-outer-const", """
            WriteLine(new Outer.Inner().F());
            public static class Outer
            {
                public const bool Flag = true;
                public class Inner { bool Flag => false; public int F() { if (Flag) return 1; return 2; } }
            }
            """, "2\n"];
        yield return ["property-and-primary-parameter-over-an-imported-const", """
            using static Defaults;
            WriteLine(new Buf(0).Empty() ? 1 : 2);
            WriteLine(new Cup(3).Empty() ? 1 : 2);
            static class Defaults { public const int Size = 4; }
            public class Buf(int n) { public int Size => n; public bool Empty() { if (Size == 0) return true; return false; } }
            public class Cup(int Size) { public bool Empty() { if (Size == 0) return true; return false; } }
            """, "1\n2\n"];
        yield return ["member-read-through-a-value-named-like-a-type", """
            WriteLine(new C().F());
            WriteLine(new H().F());
            WriteLine(new U().F());
            static class Box { public const int N = 9; }
            static class D { public const int K = 1; }
            public struct Foo { public int N; public Foo(int n) { N = n; } }
            public struct E { public int K; public E(int k) { K = k; } }
            public readonly struct Limits(int hi) { public readonly int MaxValue = hi; }
            public class C { public Foo Box = new Foo(3); public int F() { if (Box.N == 3) return 1; return 2; } }
            public class H { public Limits Byte = new Limits(2); public int F() { if (Byte.MaxValue == 2) return 1; return 0; } }
            public class U { E D = new E(2); public int F() { if (D.K == 1) return 1; return 0; } }
            """, "1\n1\n0\n"];
        yield return ["nearer-property-import-over-an-outer-const-import", """
            using static Lib.Far;
            WriteLine(App.T.F());
            namespace Lib
            {
                static class Far { public const int K = 9; }
                static class Near { public static int K => 3; }
            }
            namespace App
            {
                using static Lib.Near;
                static class T { public static int F() { if (K == 3) return 1; return 2; } }
            }
            """, "1\n"];
        yield return ["alias-of-another-namespace-does-not-reach", """
            WriteLine(B.U.F());
            namespace Lib { static class Far { public const int K = 1; } }
            namespace X { using D = Lib.Far; static class V { public static int G() => D.K; } }
            namespace B
            {
                static class D { public static int K => 1; }
                static class U { public static int F() { if (D.K == 1) return 1; return 0; } }
            }
            """, "1\n"];
        yield return ["parameter-is-read-through-its-own-type", """
            WriteLine(B.U.F(new B.Buf(0)) ? 1 : 2);
            namespace A { public static class Buf { public const int Size = 4; } }
            namespace B
            {
                public readonly struct Buf(int n) { public int Size => n; }
                public static class U { public static bool F(Buf b) { if (b.Size == 0) return true; return false; } }
            }
            """, "1\n"];
        yield return ["local-function-parameter-hides-an-enclosing-const", """
            const int Size = 1;
            WriteLine(F(5) + Size);
            static int F(int Size) { if (Size == 5) return 10; return 20; }
            """, "11\n"];
        yield return ["type-arguments-pick-the-generic-type-over-its-namesake", """
            if (G<int>.V == 7) WriteLine(1);
            public static class G { public const int V = 7; }
            public static class G<T> { public static int V => 7; }
            """, "1\n"];
        yield return ["member-chain-from-new-is-not-read-by-a-type-name", """
            if (new G<Holder>(new Holder()).Item.Box.N == 4) WriteLine(1);
            static class Box { public const int N = 3; }
            sealed class G<T>(T item) { public T Item = item; }
            sealed class Holder { public Inner Box = new Inner(); }
            sealed class Inner { public int N = 4; }
            """, "1\n"];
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
        yield return ["qualified-outer-const-is-still-constant", """
            WriteLine(0);
            static class T { public static void F() { if (/*at*/Outer.Flag) { } } }
            public static class Outer { public const bool Flag = true; }
            """, "VIB000", new[] { ConstantCondition }];
        yield return ["namespace-type-over-an-outer-alias", """
            using D = X.E;
            WriteLine(N.U.F());
            namespace N
            {
                static class D { public const int K = 1; }
                static class U { public static int F() { if (/*at*/D.K == 1) return 1; return 0; } }
            }
            namespace X { static class E { } }
            """, "VIB000", new[] { ConstantCondition }];
        yield return ["value-named-like-its-type-still-reads-a-constant", """
            WriteLine(0);
            struct Color { public const int Max = 2; }
            static class T { public static void F(Color Color) { if (/*at*/Color.Max == 2) { } } }
            """, "VIB000", new[] { ConstantCondition }];
        yield return ["keyword-typed-value-still-reads-its-constant", """
            WriteLine(0);
            class H { byte Byte = 1; public void F() { if (/*at*/Byte.MaxValue == 255) { } } }
            """, "VIB000", new[] { ConstantCondition }];
        yield return ["type-arguments-reach-the-constant-of-the-generic-type", """
            WriteLine(0);
            if (/*at*/G<int>.V == 7) { }
            public static class G { public static int V => 7; }
            public static class G<T> { public const int V = 7; }
            """, "VIB000", new[] { ConstantCondition }];
        yield return ["primary-constructor-does-not-own-a-later-type", """
            WriteLine(0);
            if (/*at*/D.K == 2) { }
            public class C(int n) { public int N => n; }
            static class D { public const int K = J + 1; public const int J = 1; }
            """, "VIB000", new[] { ConstantCondition }];
        yield return ["primary-constructor-does-not-own-a-nested-type", """
            WriteLine(0);
            if (/*at*/C.D.K == 2) { }
            public class C(int n) { public int N => n; public static class D { public const int K = J + 1; public const int J = 1; } }
            """, "VIB000", new[] { ConstantCondition }];
        yield return ["primary-constructor-does-not-own-a-nested-enum", """
            WriteLine(0);
            if (/*at*/C.E.B == C.E.A) { }
            public class C(int n) { public int N => n; public enum E { A = 1, B = A + 1 } }
            """, "VIB000", new[] { ConstantCondition }];
        yield return ["a-local-named-like-a-generic-type-does-not-hide-it", """
            int G = 1;
            WriteLine(G);
            if (/*at*/G<int>.V == 7) { }
            public static class G<T> { public const int V = 7; }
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
