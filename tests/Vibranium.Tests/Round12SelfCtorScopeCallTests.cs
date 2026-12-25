using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Xunit;

namespace Vibranium.Tests;

// A call binds to the nearest declaration of its name that can be invoked, and `Name.M()` reaches the type Name
// only if no nearer method is called Name. Expected output and C# errors are .NET's.
public sealed class Round12SelfCtorScopeCallTests
{
    public static IEnumerable<object[]> Accepted()
    {
        yield return ["class-type-parameter-does-not-hide-a-method", """
            WriteLine(O.C<int>.M());
            static class O
            {
                static int F() => 9;
                public static class C<F> { public static int M() => F(); }
            }
            """, "9\n"];
        yield return ["type-arguments-pass-over-a-local", """
            WriteLine(C.M());
            static class C
            {
                static int F<T>() => 7;
                public static int M()
                {
                    int F = 1;
                    return F<int>() + F;
                }
            }
            """, "8\n"];
        yield return ["constant-does-not-hide-an-outer-method", """
            WriteLine(O.C.M());
            static class O
            {
                static int F() => 9;
                public static class C
                {
                    const int F = 1;
                    public static int M() => F() + F;
                }
            }
            """, "10\n"];
        yield return ["namespace-import-before-top-level-function", """
            WriteLine(N.T.G());
            WriteLine(F());
            static int F() => 5;
            namespace N
            {
                using static A;
                static class T { public static int G() => F(); }
            }
            static class A { public static int F() => 1; }
            """, "1\n5\n"];
        yield return ["own-method-before-top-level-function", """
            WriteLine(T.G());
            WriteLine(F());
            static int F() => 5;
            static class T
            {
                static int F() => 2;
                public static int G() => F();
            }
            """, "2\n5\n"];
        yield return ["constant-through-a-type-name", """
            const int k = Box.N;
            byte b = Box.N;
            byte c = global::Box.N;
            WriteLine(k + b + c);
            WriteLine(C.M());
            static class Box { public const int N = 9; }
            static class C
            {
                public static int M()
                {
                    const int k = Box.N;
                    byte b = Box.N;
                    return k + b;
                }
            }
            """, "27\n18\n"];
        yield return ["extension-method-on-a-value-named-like-its-type", """
            WriteLine(new F().R());
            WriteLine(new P().R());
            WriteLine(H.Local() + H.Param(Status.Idle) * 10);
            public enum Status { Idle, Done }
            public static class Ext { public static int Code(this Status s) => (int)s + 1; }
            public class F { Status Status = Status.Done; public int R() => Status.Code(); }
            public class P { public Status Status => Status.Done; public int R() => Status.Code(); }
            public static class H
            {
                static Status Start() => Status.Done;
                public static int Local() { Status Status = Start(); return Status.Code(); }
                public static int Param(Status Status) => Status.Code();
            }
            """, "2\n2\n12\n"];
        yield return ["unreachable-instance-overload-leaves-a-static-call", """
            WriteLine(new H().R());
            public class Color { public static int Make() => 1; private int Make(int x) => x; }
            public class H { Color Color = new Color(); public int R() => Color.Make(); }
            """, "1\n"];
        yield return ["extension-call-on-a-constant-named-like-its-type", """
            WriteLine(H.R());
            public enum Status { Idle, Done }
            public static class Ext { public static int Code(this Status s) => (int)s + 40; }
            public static class H
            {
                const Status Status = Status.Done;
                public static int R() => Status.Code();
            }
            """, "41\n"];
        yield return ["generic-nested-type-of-a-value-named-like-its-type", """
            WriteLine(new H().R());
            public class Color { public static class Box<T> { public static int N() => 5; } }
            public class H { Color Color = new Color(); public int R() => Color.Box<int>.N(); }
            """, "5\n"];
        yield return ["captured-parameter-named-like-its-type-passes-over-an-unreachable-overload", """
            WriteLine(new P(new Color()).R());
            public class Color { public static int Make() => 1; private int Make(int x) => x; }
            public class P(Color Color) { public Color Kept = Color; public int R() => Color.Make(); }
            """, "1\n"];
        yield return ["keyword-typed-value-takes-its-instance-members", """
            WriteLine(new Token("abc").Size());
            WriteLine(new A(4).R());
            WriteLine(new B().R());
            WriteLine(C.R());
            public static class Ext { public static int Twice(this int x) => x * 2; }
            public class Token(string text) { public string String => text; public int Size() => String.AsUtf8().Length; }
            public class A(int seed) { public int Int32 => seed; public int R() => Int32.Twice(); }
            public class B { public int Int32 = 5; public int R() => Int32.Twice(); }
            public static class C { const string String = "hey"; public static int R() => String.AsUtf8().Length; }
            """, "3\n8\n10\n3\n"];
        yield return ["constant-named-like-its-type-is-the-value-in-a-case-label", """
            WriteLine(P.F(Color.Red));
            WriteLine(P.F(Color.Green));
            WriteLine(P.G(Color.Red));
            public enum Color { Red, Green }
            public static class P
            {
                const Color Color = Color.Green;
                public static int F(Color c) { switch (c) { case Color: return 1; default: return 2; } }
                public static int G(Color c) => c switch { Color => 1, _ => 2 };
            }
            """, "2\n1\n2\n"];
        yield return ["mixed-group-with-one-applicable-kind", """
            WriteLine(H.F(new Color()));
            public sealed class Color
            {
                public static int M(int x) => 1;
                public int M(int x, int y) => 2;
                public static int N<T>(T x) => 3;
                public int N(int x) => 4;
            }
            public static class H { public static int F(Color Color) => Color.M(1) * 100 + Color.M(1, 2) * 10 + Color.N<int>(1); }
            """, "123\n"];
        yield return ["constant-before-or-is-not-a-type-test", """
            WriteLine(P.F(Color.Red));
            WriteLine(P.F(Color.Blue));
            public enum Color { Red, Green, Blue }
            public static class P
            {
                const Color Color = Color.Green;
                public static int F(Color c) { return c is Color or Color.Red ? 1 : 2; }
            }
            """, "1\n2\n"];
    }

    [Fact]
    public void TypeTestOfAValueNamedLikeItsTypeIsRefused() => SelfReports("color-color-type-test", """
        WriteLine(P.F(Color.Red));
        public enum Color { Red, Green }
        public static class P
        {
            const Color Color = Color.Green;
            public static int F(Color c) { return c is /*at*/Color ? 1 : 2; }
        }
        """, "Type-testing 'is T' expressions are not supported in Vibranium; use pattern matching instead.");

    [Theory]
    [InlineData("optional-static-parameter", "public static int M(int x, int y = 0) => 1; public int M(long x) => 2;")]
    [InlineData("optional-instance-parameter", "public static int M(long x) => 1; public int M(int x, int y = 0) => 2;")]
    public void CallThatFitsBothKindsWithAnOptionalParameterIsRefused(string name, string members) => SelfRefCycleParity.AssertSelfIds(name, $$"""
        WriteLine(H.F(new Color()));
        public sealed class Color { {{members}} }
        public static class H { public static int F(Color Color) => Color.M(5); }
        """, "VIB000");

    [Fact]
    public void RefReturningCallThatFitsBothKindsIsRefused() => SelfRefCycleParity.AssertSelfIds("color-color-ref-return", """
        WriteLine(H.F(new Color()));
        public struct Cell { public int V; public Cell(int v) { V = v; } }
        public sealed class Color
        {
            Cell own = new Cell(2);
            public static Cell M(int x) => new Cell(1);
            [Mut] public ref Cell M(long y) => ref own;
        }
        public static class H { public static int F(Color Color) => Color.M(1).V; }
        """, "VIB000");

    [Fact]
    public void RefReturningStructCallThatFitsBothKindsIsRefused() => SelfRefCycleParity.AssertSelfIds("color-color-struct-ref-return", """
        using System.Diagnostics.CodeAnalysis;
        WriteLine(H.F(new Color(new S(7))));
        public struct S(int x) { public int X = x; }
        public struct Color(S s)
        {
            public S Slot = s;
            public static S M(int x) => new S(1);
            [UnscopedRef] public ref S M(long x) => ref Slot;
        }
        public static class H { public static int F(Color Color) => Color.M(1).X; }
        """, "VIB000");

    [Fact]
    public void CallThatFitsBothKindsThroughAValueNamedLikeItsTypeIsRefused() => SelfRefCycleParity.AssertSelfIds("color-color-mixed-group", """
        WriteLine(H.F(new Color()));
        public sealed class Color { public static int M(int x) => 1; public int M(long y) => 2; }
        public static class H { public static int F(Color Color) => Color.M(1); }
        """, "VIB000");

    [Theory]
    [MemberData(nameof(Accepted))]
    public async Task CallsMatchCSharp(string name, string source, string expected)
    {
        await Round12RuleWitness.AcceptAsync(source, expected);
        SelfRefCycleParity.AssertSelfIds(name, source, "", expectedStdout: expected);
    }

    private const string NoBareCall = "Unsupported, unresolved, or inapplicable method call in Vibranium.";
    private const string NoMemberCall = "Unsupported, unresolved, or inaccessible method call in Vibranium.";
    private const string Narrowing = "Cannot implicitly convert numeric expression to target type in Vibranium.";
    private const string NotConstant = "Constant initializer must be a compile-time constant expression.";

    // vib-self accepted all of these. Each diagnostic is reported at the matching /*at*/ mark.
    public static IEnumerable<object[]> CSharpInvalid()
    {
        yield return ["local-hides-a-method", """
            WriteLine(C.M());
            static class C
            {
                static int F() => 1;
                public static int M()
                {
                    int F = 3;
                    return F/*at*/();
                }
            }
            """, "CS0149", new[] { NoBareCall }];
        yield return ["parameter-hides-a-method", """
            WriteLine(C.M(3));
            static class C
            {
                static int F() => 1;
                public static int M(int F) => F/*at*/();
            }
            """, "CS0149", new[] { NoBareCall }];
        yield return ["local-function-parameter-hides-a-method", """
            WriteLine(C.M());
            static class C
            {
                static int F() => 1;
                public static int M()
                {
                    static int Read(int F) => F/*at*/();
                    return Read(2);
                }
            }
            """, "CS0149", new[] { NoBareCall }];
        yield return ["enclosing-constant-hides-a-method", """
            WriteLine(C.M());
            static class C
            {
                static int F() => 1;
                public static int M()
                {
                    const int F = 3;
                    static int Read() => F/*at*/();
                    return Read() + F;
                }
            }
            """, "CS0149", new[] { NoBareCall }];
        yield return ["primary-parameter-hides-an-outer-method", """
            WriteLine(O.C.Run());
            static class O
            {
                static int F() => 1;
                public class C(int F)
                {
                    public int M() => F/*at*/();
                    public static int Run() => new C(2).M();
                }
            }
            """, "CS0149", new[] { NoBareCall }];
        yield return ["method-type-parameter-hides-a-method", """
            WriteLine(O.C.Run());
            static class O
            {
                static int F() => 1;
                public static class C
                {
                    static int M<F>() => F/*at*/();
                    public static int Run() => M<int>();
                }
            }
            """, "CS0119", new[] { NoBareCall }];
        yield return ["enclosing-method-type-parameter-hides-a-method", """
            WriteLine(C.M<int>());
            static class C
            {
                static int T() => 1;
                public static int M<T>()
                {
                    static int L() => T/*at*/();
                    return L();
                }
            }
            """, "CS0119", new[] { NoBareCall }];
        yield return ["top-level-function-before-a-file-import", """
            using static A;
            WriteLine(T.G());
            static int F() => 5;
            static class A { public static int F() => 1; }
            static class T { public static int G() => F/*at*/(); }
            """, "CS8801", new[] { NoBareCall }];
        yield return ["method-is-not-the-type-of-its-name", """
            WriteLine(C.M());
            static class Box { public static int Nine() => 9; }
            static class C
            {
                static int Box() => 1;
                public static int M() => Box.Nine/*at*/();
            }
            """, "CS0119", new[] { NoMemberCall }];
        yield return ["local-function-is-not-the-type-of-its-name", """
            WriteLine(C.M());
            static class Box { public static int Nine() => 9; }
            static class C
            {
                public static int M()
                {
                    static int Box() => 1;
                    return Box.Nine/*at*/();
                }
            }
            """, "CS0119", new[] { NoMemberCall }];
        yield return ["property-is-not-the-constant-of-the-type", """
            WriteLine(P.M());
            static class Box { public const int N = 9; }
            struct Foo
            {
                public int N;
                public Foo(int n) { N = n; }
            }
            static class P
            {
                static Foo Box => new Foo(300);
                public static byte M()
                {
                    byte b = Box/*at*/.N;
                    return b;
                }
            }
            """, "CS0266", new[] { Narrowing }];
        yield return ["property-field-is-not-constant", """
            WriteLine(P.M());
            static class Box { public const int N = 9; }
            struct Foo
            {
                public int N;
                public Foo(int n) { N = n; }
            }
            static class P
            {
                static Foo Box => new Foo(300);
                public static int M()
                {
                    const int /*at*/k = Box.N;
                    return k;
                }
            }
            """, "CS0133", new[] { NotConstant }];
        yield return ["property-named-like-its-type-is-no-constant-pattern", """
            WriteLine(P.F(Color.Red));
            public enum Color { Red, Green }
            public static class P
            {
                static Color Color => Color.Green;
                public static int F(Color c) { switch (c) { case /*at*/Color: return 1; default: return 2; } }
            }
            """, "CS9135", new[] { "A constant value is expected in a pattern (CS9135)." }];
    }

    [Theory]
    [MemberData(nameof(CSharpInvalid))]
    public async Task CallsRejectWhatCSharpRejects(string name, string markedSource, string csharpId, string[] messages)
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
        AssertDriversReport(name, source, expected);
    }

    private static void SelfReports(string name, string markedSource, string message)
    {
        const string mark = "/*at*/";
        int start = markedSource.IndexOf(mark, StringComparison.Ordinal);
        string source = markedSource.Remove(start, mark.Length);
        int line = 1 + source[..start].Count(c => c == '\n');
        int column = start - source.LastIndexOf('\n', start);
        AssertDriversReport(name, source, [$"({line},{column}): error VIB000: {message}"]);
    }

    private static void AssertDriversReport(string name, string source, List<string> expected)
    {
        string temp = Directory.CreateTempSubdirectory("vibranium-call-names-").FullName;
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
