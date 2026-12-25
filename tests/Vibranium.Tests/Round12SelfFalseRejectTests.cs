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
    public Task Accept(string source, string expected) => Round12RuleWitness.AcceptAsync(source, expected);

    [Theory]
    [InlineData("WriteLine(1);\nenum E : System.Int64 { A }\n", "VIB000")]
    [InlineData("WriteLine(1);\nenum E : Int64 { A }\n", "VIB000")]
    [InlineData("WriteLine(1);\nenum E : global::System.Byte { A }\n", "VIB000")]
    [InlineData("WriteLine(1);\nenum E : uint { A }\n", "VIB000")]
    [InlineData("Vec<int> v = [1];\nMove(v).Add(2);\nWriteLine(v.Count);\n", "VIB005")]
    public Task Reject(string source, string id) => Round12RuleWitness.RejectAsync(source, id, exact: true);

    [Theory]
    [InlineData("string x = \"a\";\nif (x is not int) WriteLine(1);\n", "CS8121")]
    [InlineData("bool a = true;\nF(a & a);\nstatic void F(int x) => WriteLine(x);\n", "CS1503")]
    [InlineData("WriteLine(1);\nsealed class C { public new new int GetHashCode() => 1; }\n", "CS1004")]
    [InlineData("int C = 2;\nWriteLine(C);\nWriteLine(global::C.Missing);\nstatic class C { }\n", "CS0117")]
    public Task RejectInvalidCSharp(string source, string csId) => Round12RuleWitness.RejectCSharpAsync(source, csId);

    // vib-self alone: what C# only warns about, and forms whose Roslyn ID the other tests need not pin.
    [Theory]
    [InlineData("WriteLine(1);\nsealed class C { public new int X; }\n")]
    [InlineData("WriteLine(1);\nsealed class C { public new int Equals(C other) => 1; }\n")]
    [InlineData("WriteLine(1);\nsealed class C { public new int GetHashCode<T>() => 1; }\n")]
    [InlineData("int k = 0;\nif (k is not int) WriteLine(1);\n")]
    [InlineData("string x = \"a\";\nif (x is not var y) WriteLine(1);\n")]
    [InlineData("int k = 0;\nWriteLine(k switch { 0 => 1, (int)default => 2, _ => 3 });\n")]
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
