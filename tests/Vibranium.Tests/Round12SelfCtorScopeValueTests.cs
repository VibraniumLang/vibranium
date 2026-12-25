using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Xunit;

namespace Vibranium.Tests;

// A bare name, and the `Name` of `Name.X`, mean in vib-self the declaration C# picks, for reads and folds alike
// (N67, N85, N149). Expected output and C# errors are .NET's.
public sealed class Round12SelfCtorScopeValueTests
{
    public static IEnumerable<object[]> Accepted()
    {
        yield return ["n85-property-over-outer-const", """
            WriteLine(new Outer.Inner().Read());
            static class Outer
            {
                public const int K = 100;
                public class Inner
                {
                    int K => 2;
                    public int Read() => K + 1;
                }
            }
            """, "3\n"];
        yield return ["n85-primary-parameter-over-outer-const", """
            WriteLine(new Outer.C(2).Read());
            static class Outer
            {
                public const int K = 100;
                public class C(int K) { public int Read() => K; }
            }
            """, "2\n"];
        yield return ["n67-field-over-outer-const", """
            WriteLine(new O.C().Read());
            static class O
            {
                public const int n = 9;
                public class C { public int n = 3; public int Read() => n; }
            }
            """, "3\n"];
        yield return ["n149-member-named-like-unrelated-type", """
            WriteLine(new C().R());
            WriteLine(new D().R());
            public static class Box { public const int N = 9; }
            public struct Foo { public int N; public Foo(int n) { N = n; } }
            public class C { public Foo Box => new Foo(3); public int R() => Box.N; }
            public class D { public Foo Box = new Foo(3); public int R() => Box.N + 1; }
            """, "3\n4\n"];
        yield return ["folded-reads-of-a-member-named-like-unrelated-type", """
            WriteLine(new C().R());
            WriteLine(new D().R());
            WriteLine(new P(new Foo(3)).R());
            public static class Box { public const int N = 9; }
            public struct Foo { public int N; public Foo(int n) { N = n; } }
            public class C
            {
                public Foo Box = new Foo(3);
                public long R() => (long)Box.N * 100 + -Box.N;
            }
            public class D
            {
                static Foo Box => new Foo(3);
                readonly int k = Box.N + 1;
                public int R() => (Box.N + 0) switch { 3 => k, _ => 0 };
            }
            public class P(Foo Box)
            {
                static int Read(in int x) => x;
                public int R()
                {
                    ReadOnlySpan<int> a = [Box.N + 1];
                    return Read(Box.N + 1) * 10 + a[0];
                }
            }
            """, "297\n4\n44\n"];
        yield return ["member-typed-as-another-type-of-its-name", """
            WriteLine(new App.F().R());
            WriteLine(new App.P().R());
            WriteLine(new App.P().Call());
            WriteLine(new App.S().R());
            namespace Lib
            {
                public readonly struct Color(int n)
                {
                    public readonly int N = n;
                    public int Show() => N * 10;
                }
            }
            namespace App
            {
                public static class Color { public const int N = 9; public static int Show() => 1; }
                public class F { public Lib.Color Color = new Lib.Color(3); public int R() => Color.N + 1; }
                public class P
                {
                    public Lib.Color Color => new Lib.Color(3);
                    public int R() => Color.N;
                    public int Call() => Color.Show();
                }
                public class S
                {
                    public Lib.Color Color { set { } get => new Lib.Color(3); }
                    public int R() => Color.N + 1;
                }
            }
            """, "4\n3\n30\n4\n"];
        yield return ["member-named-like-a-numeric-type", """
            WriteLine(new H().R());
            WriteLine(new H().F());
            public readonly struct Limits(int lo, int hi)
            {
                public readonly int MinValue = lo;
                public readonly int MaxValue = hi;
            }
            public readonly struct Reals(double max) { public readonly double MaxValue = max; }
            public class H
            {
                public Limits Byte = new Limits(1, 2);
                public Reals Double = new Reals(1.5);
                public int R() => Byte.MaxValue + 1;
                public int F() => unchecked((int)(Double.MaxValue * 4.0));
            }
            """, "3\n6\n"];
        yield return ["inaccessible-members-are-not-imported", """
            using static Limits;
            using static Checks;
            using static Props;
            using static Nested;
            WriteLine(T.F());
            WriteLine(N.U.G());
            static class Limits { public const int Max = 9; }
            static class Checks { static int Max() => 3; public static int Twice() => Max() * 2; }
            static class Props { static int Max => 4; public static int Four() => Max; }
            static class Nested { enum Max { A } public static int One() => 1; }
            static class T { public static int F() => Max + Twice() + Four() + One(); }
            namespace N
            {
                using static Checks;
                static class U { public static int G() => Max + Twice(); }
            }
            """, "20\n15\n"];
        yield return ["property-named-like-its-type", """
            WriteLine(new C().R());
            public struct Point { public const int Zero = 0; public int X; public Point(int x) { X = x; } }
            public class C { public Point Point => new Point(5); public int R() => Point.X + Point.Zero; }
            """, "5\n"];
        yield return ["primary-parameter-behind-a-property-named-like-its-type", """
            var s = new Shape(new Point(3));
            WriteLine(s.Left());
            public readonly struct Point(int x) { public readonly int X = x; }
            public class Shape(Point Point)
            {
                readonly Point at = Point;
                public Point Point => at;
                public int Left() => Point.X;
            }
            """, "3\n"];
        yield return ["primary-parameter-behind-a-property-named-like-unrelated-type", """
            var c = new C(new Foo(3));
            WriteLine(c.R());
            public static class Box { public const int N = 9; }
            public readonly struct Foo(int n) { public readonly int N = n; }
            public class C(Foo Box)
            {
                readonly Foo kept = Box;
                public Foo Box => kept;
                public int R() => Box.N;
            }
            """, "3\n"];
        yield return ["nearer-static-property-import-over-outer-const", """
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
                static class T { public static int F() => K + 1; }
            }
            """, "4\n"];
        yield return ["keyword-typed-members-named-like-their-type", """
            WriteLine(new H().R());
            WriteLine(new G().R());
            WriteLine(new Cell(1).Cap());
            WriteLine(new P().R());
            public class H { public byte Byte => 7; public int R() => Byte.MaxValue + Byte; }
            public class G { public byte Byte = 1; const int Top = Byte.MaxValue; public int R() { const int k = Byte.MaxValue; return k + Byte + Top; } }
            public readonly struct Cell(long v)
            {
                public long Int64 => v;
                public long Cap() => Int64.MaxValue;
            }
            public class P { public int Int32 => 4; public int R() { if (Int32.TryParse("7", out int n)) return n + Int32; return 0; } }
            """, "262\n511\n9223372036854775807\n11\n"];
        yield return ["alias-typed-and-set-only-members-named-like-their-type", """
            using Paint = Lib.Color;
            using Lib;
            WriteLine(new H().R());
            WriteLine(new S().R());
            namespace Lib { public struct Color { public const int Red = 2; } }
            public class H { public Paint Color => new Paint(); public int R() => Color.Red; }
            public class S { public Color Color { set { } } public int R() => Color.Red; }
            """, "2\n2\n"];
        yield return ["imported-extension-method-is-not-a-second-name", """
            using static Limits;
            using static Ext;
            WriteLine(T.F());
            static class Limits { public const int Max = 9; }
            static class Ext { public static int Max(this int x) => x; }
            static class T { public static int F() => Max; }
            """, "9\n"];
    }

    [Theory]
    [MemberData(nameof(Accepted))]
    public async Task ValueNamesMatchCSharp(string name, string source, string expected)
    {
        await Round12RuleWitness.AcceptAsync(source, expected);
        SelfRefCycleParity.AssertSelfIds(name, source, "", expectedStdout: expected);
    }

    private const string NotConstantField = "Initializer of 'const' field must be a compile-time constant expression (CS0133).";
    private const string Unresolved = "Unresolved or captured identifier in Vibranium.";
    private const string Narrowing = "Cannot implicitly convert numeric expression to target type in Vibranium.";

    // vib-self accepted each of these. The diagnostic is reported at the /*at*/ mark.
    public static IEnumerable<object[]> CSharpInvalid()
    {
        yield return ["member-over-type-root-in-const", """
            WriteLine(1);
            static class Box { public const int N = 9; }
            static class C
            {
                public static int Box => 1;
                public const int /*at*/X = Box.N;
            }
            """, "CS1061", NotConstantField];
        yield return ["member-named-like-unrelated-type-is-not-its-constant", """
            WriteLine(new C().R());
            public static class Box { public const int N = 9; }
            public struct Foo { public int N; public Foo(int n) { N = n; } }
            public class C
            {
                public Foo Box = new Foo(300);
                public byte R() { byte b = Box/*at*/.N; return b; }
            }
            """, "CS0266", Narrowing];
        yield return ["static-body-primary-parameter-over-outer-const", """
            WriteLine(Outer.C.F());
            static class Outer
            {
                public const int K = 9;
                public class C(int K) { public static int F() => /*at*/K; }
            }
            """, "CS9105", Unresolved];
        yield return ["child-namespace-over-imported-const", """
            using static Lib.Far;
            WriteLine(App.T.F());
            namespace App.K { class Z { } }
            namespace Lib { static class Far { public const int K = 9; } }
            namespace App { static class T { public static int F() => /*at*/K; } }
            """, "CS0118", Unresolved];
        yield return ["alias-over-imported-const", """
            using static Lib.Far;
            using K = Lib.Other;
            WriteLine(T.F());
            namespace Lib
            {
                static class Far { public const int K = 9; }
                static class Other { }
            }
            static class T { public static int F() => /*at*/K; }
            """, "CS0119", Unresolved];
        yield return ["top-level-local-over-imported-const", """
            using static A;
            int K = 5;
            WriteLine(K);
            WriteLine(T.F());
            static class A { public const int K = 9; }
            static class T { public static int F() => /*at*/K; }
            """, "CS8801", Unresolved];
        yield return ["set-only-property-over-type-root-in-const", """
            WriteLine(1);
            static class Box { public const int N = 9; }
            public struct Foo { public int N; }
            static class C
            {
                public static Foo Box { set { } }
                public const int /*at*/X = Box.N;
            }
            """, "CS0154", NotConstantField];
        yield return ["top-level-out-variable-over-imported-const", """
            using static A;
            if (Try(out var K)) WriteLine(K);
            WriteLine(T.F());
            static bool Try(out int v) { v = 5; return true; }
            static class A { public const int K = 9; }
            static class T { public static int F() => /*at*/K; }
            """, "CS8801", Unresolved];
        yield return ["global-type-over-imported-const", """
            using static Lib.Far;
            WriteLine(App.T.F());
            namespace Lib { static class Far { public const int K = 9; } }
            static class K { }
            namespace App { static class T { public static int F() => /*at*/K; } }
            """, "CS0119", Unresolved];
        yield return ["bare-call-of-an-imported-extension-method", """
            using static Ext;
            WriteLine(T.F());
            static class Ext { public static int Max(this int x) => x; }
            static class T { public static int F() => Max/*at*/(3); }
            """, "CS0103", "Unsupported, unresolved, or inapplicable method call in Vibranium."];
    }

    [Theory]
    [MemberData(nameof(CSharpInvalid))]
    public async Task ValueNamesRejectWhatCSharpRejects(string name, string markedSource, string csharpId, string message)
    {
        const string mark = "/*at*/";
        int start = markedSource.IndexOf(mark, StringComparison.Ordinal);
        string source = markedSource.Remove(start, mark.Length);
        int line = 1 + source[..start].Count(c => c == '\n');
        int column = start - source.LastIndexOf('\n', start);
        await Round12SelfCSharpValidity.RejectAsync(source, csharpId);

        string temp = Directory.CreateTempSubdirectory("vibranium-value-names-").FullName;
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
