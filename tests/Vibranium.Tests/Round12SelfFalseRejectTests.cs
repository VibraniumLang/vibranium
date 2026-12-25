using System;
using System.IO;
using System.Threading.Tasks;
using Xunit;

namespace Vibranium.Tests;

// Valid programs that only vib-self refused, each with its neighbouring forms.
public sealed class Round12SelfFalseRejectTests
{
    [Theory]
    [InlineData("WriteLine((int)A.X + (int)B.Y + (int)C.Z);\nenum A : System.Int32 { X = 1 }\nenum B : global::System.Int32 { Y = 2 }\nenum C : Int32 { Z = 4 }\n", "7\n")]
    [InlineData("string x = \"a\";\nif (x is not string) WriteLine(1); else WriteLine(2);\nWriteLine(x is not string ? 3 : 4);\nif (x is not string s) return;\nWriteLine(s.AsUtf8().Length);\n", "2\n4\n1\n")]
    [InlineData("""
        const int Zero = (int)default;
        int k = 0;
        long big = 0;
        bool flag = false;
        float f = 0;
        char c = 'a';
        E e = E.A;
        switch (k) { case (int)default: WriteLine(1); break; default: WriteLine(2); break; }
        WriteLine(big switch { (long)default => 3, _ => 4 });
        WriteLine(k is (int)default ? 5 : 6);
        WriteLine(Zero);
        switch (e) { case (E)default: WriteLine(7); break; default: WriteLine(8); break; }
        WriteLine(flag switch { (bool)default => 9, true => 10 });
        WriteLine(f switch { (float)default => 11, _ => 12 });
        WriteLine(c is (char)default ? 13 : 14);
        enum E { A, B }
        """, "1\n3\n5\n0\n7\n9\n11\n14\n")]
    [InlineData("""
        bool a = true;
        bool b = false;
        F(a & b);
        F(a | b);
        F(a ^ b);
        var both = a & !b;
        F(both);
        WriteLine(Id(a ^ b) ? 1 : 0);
        P.H(a & b);
        static void F(bool x) => WriteLine(x);
        static T Id<T>(T v) => v;
        static class P
        {
            public static void H(int x) => WriteLine(2);
            public static void H(bool x) => WriteLine(x);
        }
        """, "False\nTrue\nTrue\nTrue\n1\nFalse\n")]
    [InlineData("""
        C c = new C();
        S s = default;
        WriteLine(c.GetHashCode());
        WriteLine(c.ToString());
        WriteLine(s.ToString());
        WriteLine(T.Equals);
        sealed class C
        {
            public new int GetHashCode() => 1;
            new public string ToString() => "c";
        }
        struct S { public new int ToString() => 2; }
        static class T { public new const int Equals = 3; }
        """, "1\nc\n2\n3\n")]
    [InlineData("""
        MkV().Add(1);
        new Vec<int>().Add(2);
        MkV().Push(3);
        MkV().Clear();
        MkV().Reserve(8);
        MkV().Truncate(0);
        MkV().Resize(4, 7);
        MkV().Extend([5, 6]);
        WriteLine(MkV().Pop().UnwrapOr(-1));
        for (int i = 0; i < 100; i++) MkV().Add(i);
        WriteLine(MkV().Count);
        static Vec<int> MkV() => [9];
        """, "9\n1\n")]
    [InlineData("""
        Option<Vec<int>> o = Some(MkV());
        o.Unwrap().Add(1);
        MkV().Add(MkV().Count);
        bool yes = MkV().Count == 1;
        bool no = !yes;
        WriteLine(no && MkV().Pop().IsSome);
        WriteLine(yes && MkV().Pop().IsSome);
        (yes ? MkV() : MkV()).Add(2);
        (MkV().Count switch { 1 => MkV(), _ => MkV() }).Add(3);
        unchecked(MkV()).Add(4);
        G(5);
        Early(true);
        Early(false);
        Vec<int> w = [1];
        R(ref w).Add(5);
        WriteLine(w.Count);
        static Vec<int> MkV() => [9];
        static Vec<T> MkT<T>() where T : unmanaged => new Vec<T>();
        static void G<T>(T item) where T : unmanaged { MkT<T>().Add(item); WriteLine(MkT<T>().Count); }
        static void Early(bool stop) { MkV().Add(1); if (stop) return; MkV().Add(2); WriteLine(8); }
        static ref Vec<int> R(ref Vec<int> v) => ref v;
        """, "False\nTrue\n0\n8\n2\n")]
    [InlineData("""
        WriteLine(A() & B());
        WriteLine(B() | A());
        WriteLine(A() ^ B());
        static bool A() { WriteLine(1); return true; }
        static bool B() { WriteLine(2); return false; }
        """, "1\n2\nFalse\n2\n1\nTrue\n1\n2\nTrue\n")]
    [InlineData("""
        F("ab");
        static void F(string x)
        {
            if (x is not string s || s.AsUtf8().Length == 0) WriteLine(0);
            else WriteLine(s.AsUtf8().Length);
        }
        """, "2\n")]
    [InlineData("""
        C c = new C();
        WriteLine(c.MemberwiseClone());
        sealed class C { public new int MemberwiseClone() => 4; }
        """, "4\n")]
    [InlineData("""
        WriteLine(global::C.V);
        WriteLine(global::C.Twice(4));
        int C = 2;
        WriteLine(C);
        WriteLine(global::C.V + C);
        F();
        static void F() => WriteLine(global::C.V);
        public static class C
        {
            public const int V = 7;
            public static int Twice(int x) => x * 2;
        }
        """, "7\n8\n2\n9\n7\n")]
    // A method or getter of a payload runs on a copy (Stage-0 reads the payload into a temporary), so the wrapper
    // keeps its value.
    [InlineData("""
        var c = Some(new Counter());
        c.Value.Bump();
        WriteLine(c.Value.N);
        var p = Some(new Point(3, 4));
        WriteLine(p.Value.Sum);
        var s = Some(new StringBuf());
        s.Value.Append("x");
        WriteLine(1);
        struct Counter { public int N; public void Bump() => N += 1; }
        public struct Point(int x, int y) { public int X = x; public int Y = y; public int Sum => X + Y; }
        """, "0\n7\n1\n")]
    // A change behind a class field, or in a field of the payload, is not a change of the readonly wrapper field.
    [InlineData("""
        var a = Some(new P(new Box(1)));
        a.Value.B.V = 5;
        var b = Some(new P(new Box(1)));
        b.Value.B.Bump();
        var c = Some(new Q([1]));
        c.Value.Items.Add(2);
        WriteLine(1);
        public struct P(Box b) { public Box B = b; }
        public struct Q(Vec<int> items) { public Vec<int> Items = items; }
        public sealed class Box(int v) { public int V = v; [Mut] public void Bump() => V += 1; }
        """, "1\n")]
    // A value indexer and a value read of a `ref` getter are calls on a payload too.
    [InlineData("""
        var s = Some(new Row(3));
        WriteLine(s.Value[1]);
        var h = Some(new Holder(new Box()));
        WriteLine(h.Value.R);
        public struct Row(int n) { public int N = n; public int this[int i] => N + i; }
        public sealed class Box { public int V = 6; }
        public struct Holder(Box b) { public Box B = b; public ref int R => ref B.V; }
        """, "4\n6\n")]
    // So is a value read of a `ref` indexer.
    [InlineData("""
        var h = Some(new Holder(new Box()));
        WriteLine(h.Value[0]);
        public sealed class Box { public int V = 6; }
        public struct Holder(Box b) { public Box B = b; public ref int this[int i] => ref B.V; }
        """, "6\n")]
    // Neither a `?:` over payloads nor a class payload changes a readonly wrapper field.
    [InlineData("""
        var s = Some(MkV());
        var t = Some(MkV());
        (Pick() ? s.Value : t.Value).Add(1);
        var a = Some(new Box());
        a.Value.V = 5;
        var b = Some(new Box());
        b.Value.Bump();
        WriteLine(1);
        static Vec<int> MkV() => [9];
        static bool Pick() => true;
        public sealed class Box { public int V; [Mut] public void Bump() => V += 1; }
        """, "1\n")]
    [InlineData("""
        if (global::G<int>.V == 7) WriteLine(1);
        public static class G { public const int V = 7; }
        public static class G<T> { public static int V => 7; }
        """, "1\n")]
    [InlineData("""
        WriteLine(B() == default);
        WriteLine(default != B());
        WriteLine(C() == default);
        WriteLine(L() == default);
        WriteLine(U() != default);
        WriteLine(default == D());
        WriteLine(M() == default);
        static bool B() => true;
        static char C() => 'a';
        static long L() => 0L;
        static ulong U() => 1UL;
        static double D() => 0.0;
        static E M() => E.A;
        enum E { A, B }
        """, "False\nTrue\nFalse\nTrue\nTrue\nTrue\nTrue\n")]
    [InlineData("""
        Outer.R.Go();
        namespace N { public static class C { public static int V => 7; } }
        namespace Outer
        {
            namespace N { public static class C { public const int V = 1; } }
            public static class R { public static void Go() { if (global::N.C.V == 7) WriteLine(1); } }
        }
        """, "1\n")]
    [InlineData("""
        var a = -(2147483648);
        var b = a - 1;
        WriteLine(b);
        WriteLine(O.F(-(2147483648)));
        WriteLine(O.F(-2147483648));
        WriteLine(O.F(-(0x80000000)));
        WriteLine(C.K);
        public static class O
        {
            public static string F(int x) => "int";
            public static string F(long x) => "long";
        }
        public static class C { public const long K = -(2147483648) - 1; }
        """, "-2147483649\nlong\nint\nlong\n-2147483649\n")]
    [InlineData("""
        int k = 1;
        var t = new T();
        WriteLine(O.F((1 << 31) >> 31));
        WriteLine(O.F(k switch { 1 => (1 << 31) >> 31, _ => 0 }));
        WriteLine(t[(1 << 31) >> 31]);
        switch (k) { case (int)(System.Int64.MaxValue >> 62): WriteLine("one"); break; default: WriteLine("other"); break; }
        public static class O
        {
            public static long F(byte x) => x + 1000;
            public static long F(long x) => x;
        }
        public struct T
        {
            public int Pad;
            public readonly long this[byte i] => i + 1000;
            public readonly long this[long i] => i;
        }
        """, "-1\n-1\n-1\none\n")]
    // `field` is an ordinary name in an indexer and a constructor, and behind `this.` or `@`
    [InlineData("""
        var s = new S(5);
        WriteLine(s[10]);
        WriteLine(s.P);
        public struct S
        {
            private int field;
            public S(int v) { field = v; }
            public readonly int this[int i] { get { return field + i; } }
            public readonly int P { get { return this.field + @field; } }
        }
        """, "15\n10\n")]
    [InlineData("""
        E e = E.C;
        e -= E.B;
        int i = 0;
        (i)++;
        (i) += 2;
        WriteLine((int)e);
        WriteLine((i));
        public enum E { A, B, C }
        """, "1\n3\n")]
    [InlineData("var c = new C(new Color());\nWriteLine(c.Get());\npublic sealed class Color { public static int M(int x) => 1; public int M(long y) => 2; }\npublic sealed class C(Color Color) { public int Get() => (Color).M(1); }\n", "2\n")]
    // a name with type arguments is never the local or field of that name
    [InlineData("""
        int G = 2;
        WriteLine(G<int>.V + G);
        WriteLine(new H().Get());
        public static class G<T> { public static int V => 7; }
        public sealed class H { private int G = 3; public int Get() => G<int>.V + G; }
        """, "9\n10\n")]
    public Task Accept(string source, string expected) => Round12RuleWitness.AcceptAsync(source, expected);

    // `new` on a member that hides nothing is warning CS0109, which C# does not promote.
    [Theory]
    [InlineData("WriteLine(new C().X);\nsealed class C { public new int X = 1; }\n")]
    [InlineData("WriteLine(new C().Equals(new C()));\nsealed class C { public new int Equals(C other) => 1; }\n")]
    [InlineData("WriteLine(new C().GetHashCode<int>());\nsealed class C { public new int GetHashCode<T>() => 1; }\n")]
    [InlineData("WriteLine(1);\nsealed class C { public new void operator +=(int x) { } }\n")]
    public Task AcceptNeedlessNew(string source) => Round12RuleWitness.AcceptAsync(source, "1\n", csharpWarning: "CS0109");

    [Theory]
    [InlineData("WriteLine(1);\nenum E : System.Int64 { A }\n", "VIB000")]
    [InlineData("WriteLine(1);\nenum E : Int64 { A }\n", "VIB000")]
    [InlineData("WriteLine(1);\nenum E : global::System.Byte { A }\n", "VIB000")]
    [InlineData("WriteLine(1);\nenum E : uint { A }\n", "VIB000")]
    [InlineData("Vec<int> v = [1];\nMove(v).Add(2);\nWriteLine(v.Count);\n", "VIB001")]
    [InlineData("F(new H());\nstatic void F(H h) { Move(h.V).Add(2); }\nsealed class H { public Vec<int> V = [1]; }\n", "VIB005")]
    [InlineData("if (global::C.V == 7) WriteLine(1);\nint C = 2;\nWriteLine(C);\npublic static class C { public const int V = 7; }\n", "VIB000")]
    [InlineData("if (global::G<int>.V == 7) WriteLine(1);\npublic static class G<T> { public const int V = 7; }\n", "VIB000")]
    [InlineData("Some<Vec<int>> some = Some(MkV());\nsome.Value.Add(1);\nstatic Vec<int> MkV() => [9];\n", "VIB004")]
    [InlineData("Some<Vec<int>> some = Some(MkV());\nsome.Value.AsSpan()[0] = 5;\nstatic Vec<int> MkV() => [9];\n", "VIB004")]
    [InlineData("Some<Vec<int>> some = Some(MkV());\nsome.Value[0] = 5;\nstatic Vec<int> MkV() => [9];\n", "VIB004")]
    [InlineData("Some<Vec<int>> some = Some(MkV());\nsome.Value.Slice(0, 1)[0] = 5;\nstatic Vec<int> MkV() => [9];\n", "VIB004")]
    [InlineData("Outer.R.Go();\nnamespace N { public static class C { public const int V = 7; } }\nnamespace Outer\n{\n    namespace N { public static class C { public static int V => 1; } }\n    public static class R { public static void Go() { if (global::N.C.V == 7) WriteLine(1); } }\n}\n", "VIB000")]
    [InlineData("var h = Some(new Holder(new Box()));\nh.Value[0] = 1;\npublic sealed class Box { public int V = 6; }\npublic struct Holder(Box b) { public Box B = b; public ref int this[int i] => ref B.V; }\n", "VIB004")]
    [InlineData("var h = Some(new Holder(new Box()));\nF(ref h.Value[0]);\nstatic void F(ref int x) => x = 1;\npublic sealed class Box { public int V = 6; }\npublic struct Holder(Box b) { public Box B = b; public ref int this[int i] => ref B.V; }\n", "VIB004")]
    [InlineData("var s = new S(5);\ns.P = 7;\nWriteLine(s.P);\nWriteLine(s.Raw());\npublic struct S\n{\n    private int field;\n    public S(int v) { field = v; }\n    public int P { get { return field; } set { field = value; } }\n    public readonly int Raw() => field;\n}\n", "VIB000")]
    [InlineData("var s = new S();\ns.P = 3;\nWriteLine(s.P);\npublic struct S\n{\n    public int P { get { return field; } set { field = value * 2; } }\n}\n", "VIB000")]
    [InlineData("var s = new S(5);\nWriteLine(s.P);\nWriteLine(s.Raw());\npublic struct S\n{\n    private int field;\n    public S(int v) { field = v; }\n    public readonly int P => field;\n    public readonly int Raw() => field;\n}\n", "VIB000")]
    // two arguments of one call that overlap are VIB002 only, with no VIB003 for the same pair
    [InlineData("WriteLine(F(0));\nstatic int F(int p) { Vec<int> v = [p, 2, 3]; int s = Pair(v.AsReadOnlySpan(), ref v[0]); return s * 10 + v.Count; }\nstatic int Pair(ReadOnlySpan<int> a, ref int b) { b += 1; return a[0] * 10 + b; }\n", "VIB002")]
    [InlineData("WriteLine(F(0));\nstatic int F(int p) { Vec<int> v = [p, 2, 3]; Span<int> g = v.AsSpan(); int s = Pair(g, ref g[0]); return s * 10 + g.Length; }\nstatic int Pair(ReadOnlySpan<int> a, ref int b) { b += 1; return a[0] * 10 + b; }\n", "VIB002")]
    [InlineData("WriteLine(F(0));\nstatic int F(int p) { Vec<int> v = [p, 2, 3]; Span<int> g = v.AsSpan(); int s = Pair(g, ref g[0]); return s * 10 + g.Length; }\nstatic int Pair(Span<int> a, ref int b) { b += 1; return a[0] * 10 + b; }\n", "VIB002")]
    public Task Reject(string source, string id) => Round12RuleWitness.RejectAsync(source, id, exact: true);

    [Fact]
    public async Task AnOverlapUnderAnOuterBorrowIsBothViolations()
    {
        var check = await Round12RuleWitness.CheckAllAsync(
            "Vec<int> v = [1, 2, 3];\nReadOnlySpan<int> keep = v.AsReadOnlySpan();\nint s = Pair(v.AsReadOnlySpan(), ref v[0]);\nWriteLine(s + keep[0]);\nstatic int Pair(ReadOnlySpan<int> a, ref int b) { b += 1; return a[0] * 10 + b; }\n");
        string[] both = ["VIB002", "VIB003"];
        Assert.Equal(both, check.Stage0);
        Assert.Equal(both, check.Analyzer);
        Assert.Equal(both, check.Self);
    }

    // vib-self adds VIB007 for the reference to the refused place.
    [Fact]
    public Task ForeachByReferenceOverAPayloadIsRejected() => Round12RuleWitness.RejectAsync(
        "Some<Vec<int>> some = Some(MkV());\nforeach (ref var x in some.Value) x = 1;\nstatic Vec<int> MkV() => [9];\n", "VIB004", banned: true);

    [Theory]
    [InlineData("string x = \"a\";\nif (x is not int) WriteLine(1);\n", "CS8121")]
    [InlineData("bool a = true;\nF(a & a);\nstatic void F(int x) => WriteLine(x);\n", "CS1503")]
    [InlineData("WriteLine(1);\nsealed class C { public new new int GetHashCode() => 1; }\n", "CS1004")]
    [InlineData("int C = 2;\nWriteLine(C);\nWriteLine(global::C.Missing);\nstatic class C { }\n", "CS0117")]
    [InlineData("if (\"a\" is not string) WriteLine(1); else WriteLine(2);\n", "CS8519")]
    [InlineData("const string K = \"a\";\nWriteLine(K is not string);\n", "CS8519")]
    [InlineData("const string K = \"a\";\nWriteLine(K is string);\n", "CS0183")]
    [InlineData("const string K = \"a\";\nWriteLine(K is not not string);\n", "CS8793")]
    [InlineData("WriteLine(1);\nenum E : Enumerator { A }\n", "CS0246")]
    [InlineData("int C = 2;\nWriteLine(global::C);\nWriteLine(C);\nstatic class C { }\n", "CS0119")]
    [InlineData("WriteLine(1);\nsealed class C { public new C() { } }\n", "CS0106")]
    [InlineData("(C).M();\nstatic class C { public static void M() { } }\n", "CS0119")]
    [InlineData("(_) = 5;\nWriteLine(2);\n", "CS0103")]
    [InlineData("F(out (_));\nstatic void F(out int x) => x = 1;\n", "CS0103")]
    public Task RejectInvalidCSharp(string source, string csId) => Round12RuleWitness.RejectCSharpAsync(source, csId);

    // vib-self alone: forms whose Roslyn ID these tests need not pin.
    [Theory]
    [InlineData("int k = 0;\nif (k is not int) WriteLine(1);\n")]
    [InlineData("string x = \"a\";\nif (x is not var y) WriteLine(1);\n")]
    [InlineData("int k = 0;\nWriteLine(k switch { 0 => 1, (int)default => 2, _ => 3 });\n")]
    [InlineData("global::F(1);\nstatic void F(int x) => WriteLine(x);\n")]
    public void SelfRejects(string source)
    {
        string temp = Directory.CreateTempSubdirectory("vibranium-r12-false-reject-").FullName;
        try
        {
            string path = Path.Combine(temp, "Program.cs");
            File.WriteAllText(path, source);
            var self = Round12RuleWitness.Run(Round11AuditAssertions.DotnetExe, null, Round11AuditAssertions.SelfCompiler,
                "check", path, "--sysroot", Path.Combine(Round11AuditAssertions.RepoRoot, "src"));
            Assert.True(self.Exit == 1, self.Out + self.Err);
            Assert.Contains("error VIB000", self.Out + self.Err, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(temp, recursive: true);
        }
    }
}
