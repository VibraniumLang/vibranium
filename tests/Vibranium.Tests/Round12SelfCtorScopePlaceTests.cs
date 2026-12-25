using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Xunit;

namespace Vibranium.Tests;

// A written bare name means the declaration a read of it means: the nearest enclosing type that declares it, and
// only then a `using static` member. Expected output and C# errors are .NET's.
public sealed class Round12SelfCtorScopePlaceTests
{
    public static IEnumerable<object[]> Accepted()
    {
        yield return ["field-over-enclosing-setter", """
            var c = new Outer.C();
            c.Run();
            static class Outer
            {
                public static int K { get => 1; set => WriteLine("outer"); }
                public class C
                {
                    public int K;
                    [Mut] public void Run() { K = 8; WriteLine(this.K); }
                }
            }
            """, "8\n"];
        yield return ["own-setter-over-imported-setter", """
            using static Lib;
            C.Run();
            static class Lib { public static int K { get => 1; set => WriteLine("import"); } }
            static class C
            {
                static int K { get => 2; set => WriteLine("own"); }
                public static void Run() { K = 5; WriteLine(K); }
            }
            """, "own\n2\n"];
        yield return ["static-local-writes-own-setter-over-imported", """
            using static Ambient;
            WriteLine(Outer.Inner.Run());
            static class Ambient { public static int Slot { get => 90; set => WriteLine(900 + value); } }
            class Outer
            {
                public class Inner
                {
                    public static int Slot { get => 30; set => WriteLine(300 + value); }
                    public static int Run()
                    {
                        static void Assign(int v) { Slot = v; }
                        Assign(5);
                        return Slot;
                    }
                }
            }
            """, "305\n30\n"];
        yield return ["static-local-writes-own-setter-over-enclosing-const", """
            WriteLine(Outer.Inner.Run());
            class Outer
            {
                public const int Slot = 99;
                public class Inner
                {
                    public static int Slot { get => 30; set => WriteLine(300 + value); }
                    public static int Run()
                    {
                        static void Assign(int v) { Slot = v; }
                        Assign(5);
                        return Slot;
                    }
                }
            }
            """, "305\n30\n"];
        yield return ["static-local-compound-and-increment", """
            C.Run();
            static class C
            {
                private static int N { get => 4; set => WriteLine(value); }
                public static void Run()
                {
                    static void L(int d) { N += d; WriteLine(N++); WriteLine(--N); }
                    L(7);
                }
            }
            """, "11\n5\n4\n3\n3\n"];
        yield return ["static-local-writes-imported-setter", """
            using static Ambient;
            C.Run();
            static class Ambient { public static int N { get => 4; set => WriteLine(10 + value); } }
            static class C
            {
                public static void Run()
                {
                    static void L() { N = 2; N += 3; }
                    L();
                }
            }
            """, "12\n17\n"];
        yield return ["in-argument-nearer-const-or-property", """
            using static Ambient;
            WriteLine(Outer.InnerConst.Run());
            WriteLine(Outer.InnerProp.Run());
            static class Ambient { public static ref readonly byte Slot => ref "A"u8[0]; }
            class Outer
            {
                public const byte Slot = 66;
                public class InnerConst
                {
                    public static byte ReadIn(in byte x) => x;
                    public static byte Run() => ReadIn(Slot);
                }
                public class InnerProp
                {
                    public static byte Slot => 67;
                    public static byte ReadIn(in byte x) => x;
                    public static byte Run() => ReadIn(Slot);
                }
            }
            """, "66\n67\n"];
        yield return ["own-static-ref-property-as-in-argument", """
            WriteLine(Outer.Inner.Run());
            class Outer
            {
                public const byte Slot = 99;
                public class Inner
                {
                    public static ref readonly byte Slot => ref "B"u8[0];
                    public static byte ReadIn(in byte x) => x;
                    public static byte Run() => (byte)(Slot + ReadIn(in Slot) - 60);
                }
            }
            """, "72\n"];
        yield return ["static-local-places", """
            using static Ambient;
            WriteLine(Outer.InnerRef.Run());
            WriteLine(Outer.InnerConst.Run());
            WriteLine(Outer.InnerProp.Run());
            static class Ambient { public static ref readonly byte Slot => ref "A"u8[0]; }
            class Outer
            {
                public const byte Slot = 68;
                public class InnerRef
                {
                    public static ref readonly byte Slot => ref "C"u8[0];
                    public static byte ReadIn(in byte x) => x;
                    public static byte Run()
                    {
                        static byte Local() { ref readonly var r = ref Slot; return (byte)(r + ReadIn(in Slot) - 67); }
                        return Local();
                    }
                }
                public class InnerConst
                {
                    public static byte ReadIn(in byte x) => x;
                    public static byte Run() { static byte Local() => ReadIn(Slot); return Local(); }
                }
                public class InnerProp
                {
                    public static byte Slot => 69;
                    public static byte ReadIn(in byte x) => x;
                    public static byte Run() { static byte Local() => ReadIn(Slot); return Local(); }
                }
            }
            """, "67\n68\n69\n"];
        yield return ["ref-local-to-own-and-enclosing-static-ref-property", """
            using static Ambient;
            WriteLine(Outer.Inner.Own());
            WriteLine(Outer.Inner.Depth2.OuterProp());
            static class Ambient { public static ref readonly byte Slot => ref "A"u8[0]; }
            class Outer
            {
                public static ref readonly byte OuterSlot => ref "D"u8[0];
                public class Inner
                {
                    public static ref readonly byte Slot => ref "E"u8[0];
                    public static byte ReadIn(in byte x) => x;
                    public static byte Own()
                    {
                        ref readonly var x = ref Slot;
                        ref readonly byte y = ref Slot;
                        return (byte)(x + y - ReadIn(in Slot));
                    }
                    public class Depth2
                    {
                        public static byte OuterProp()
                        {
                            ref readonly var z = ref OuterSlot;
                            return (byte)(z + ReadIn(in OuterSlot) - 68);
                        }
                    }
                }
            }
            """, "69\n68\n"];
        yield return ["local-const-over-imported-ref-property", """
            using static Ambient;
            WriteLine(C.Run());
            static class Ambient { public static ref readonly byte Slot => ref "A"u8[0]; }
            static class C
            {
                public static byte ReadIn(in byte x) => x;
                public static byte Run()
                {
                    const byte Slot = 77;
                    return ReadIn(Slot);
                }
            }
            """, "77\n"];
    }

    [Theory]
    [MemberData(nameof(Accepted))]
    public async Task WrittenNamesMatchCSharp(string name, string source, string expected)
    {
        await Round12RuleWitness.AcceptAsync(source, expected);
        SelfRefCycleParity.AssertSelfIds(name, source, "", expectedStdout: expected);
    }

    private const string Unresolved = "Unresolved or captured identifier in Vibranium.";
    private const string NotVariable = "A readonly reference argument requires a source variable, not a constant or temporary value.";

    // vib-self accepted all but the last, which it rejected as a write to the imported property.
    // Each diagnostic is reported at the matching /*at*/ mark.
    public static IEnumerable<object[]> CSharpInvalid()
    {
        yield return ["read-only-property-over-imported-setter", """
            using static Lib;
            C.Run();
            static class Lib { public static int K { get => 1; set => WriteLine("import"); } }
            static class C
            {
                static int K => 2;
                public static void Run() { /*at*/K = 5; }
            }
            """, "CS0200", new[] { Unresolved }];
        yield return ["method-over-imported-setter", """
            using static Lib;
            C.Run();
            static class Lib { public static int K { get => 1; set => WriteLine("import"); } }
            static class C
            {
                static void K() { }
                public static void Run() { /*at*/K = 5; }
            }
            """, "CS1656", new[] { Unresolved }];
        yield return ["compound-on-read-only-property-over-enclosing-setter", """
            O.C.Bad();
            static class O
            {
                public static int N { get => 5; set => WriteLine(value); }
                public static class C
                {
                    public static int N => 3;
                    public static void Bad() { /*at*/N += 1; }
                }
            }
            """, "CS0200", new[] { Unresolved }];
        yield return ["increment-read-only-property-over-enclosing-setter", """
            O.C.Bad();
            static class O
            {
                public static int N { get => 5; set => WriteLine(value); }
                public static class C
                {
                    public static int N => 3;
                    public static void Bad() { /*at*/N++; }
                }
            }
            """, "CS0200", new[] { Unresolved }];
        yield return ["explicit-in-const-over-imported-ref-property", """
            using static Ambient;
            WriteLine(Outer.Inner.Bad());
            static class Ambient { public static ref readonly byte Slot => ref "A"u8[0]; }
            class Outer
            {
                public const byte Slot = 66;
                public class Inner
                {
                    public static byte ReadIn(in byte x) => x;
                    public static byte Bad() => ReadIn(/*at*/in Slot);
                }
            }
            """, "CS8156", new[] { NotVariable }];
        yield return ["explicit-in-value-property-over-imported-ref-property", """
            using static Ambient;
            WriteLine(Outer.Inner.Bad());
            static class Ambient { public static ref readonly byte Slot => ref "A"u8[0]; }
            class Outer
            {
                public class Inner
                {
                    public static byte Slot => 67;
                    public static byte ReadIn(in byte x) => x;
                    public static byte Bad() => ReadIn(/*at*/in Slot);
                }
            }
            """, "CS8156", new[] { NotVariable }];
        yield return ["explicit-in-local-const-over-imported-ref-property", """
            using static Ambient;
            WriteLine(C.Bad());
            static class Ambient { public static ref readonly byte Slot => ref "A"u8[0]; }
            static class C
            {
                public static byte ReadIn(in byte x) => x;
                public static byte Bad()
                {
                    const byte Slot = 77;
                    return ReadIn(/*at*/in Slot);
                }
            }
            """, "CS8156", new[] { NotVariable }];
        yield return ["ref-argument-value-property-over-imported-ref-property", """
            using static Ambient;
            Outer.Inner.Bad();
            static class Ambient { public static ref readonly byte Slot => ref "A"u8[0]; }
            class Outer
            {
                public class Inner
                {
                    public static byte Slot => 67;
                    public static void Mut(ref byte x) { x = 1; }
                    public static void Bad() { Mut(/*at*/ref /*at*/Slot); }
                }
            }
            """, "CS0206", new[] { "A reference requires the exact referent type.", Unresolved }];
    }

    [Theory]
    [MemberData(nameof(CSharpInvalid))]
    public async Task WrittenNamesRejectWhatCSharpRejects(string name, string markedSource, string csharpId, string[] messages)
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

        string temp = Directory.CreateTempSubdirectory("vibranium-written-names-").FullName;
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
