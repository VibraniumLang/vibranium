using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Vibranium.Self;
using Interner = Vibranium.Std.Interner;
using Xunit;

namespace Vibranium.Tests;

// vib-self never accepts a program or writes output because it hit an internal limit, cut-off or overflow: over a
// limit it stops with a panic (exit 101, no output).
internal static class LimitBounds
{
    internal const string Program = "Implementation limit: the program is too large for vib-self in Vibranium v0.2; split it into smaller programs.";
    internal const string Method = "Implementation limit: a method is too large for the ownership checker in Vibranium v0.2; split it into smaller methods.";
    internal const string SymbolHead = "Implementation limit: two functions or types get the same shortened symbol name ";
    internal const string SymbolTail = " in vib-self in Vibranium v0.2 (each generic instance counts as one); rename a type or method involved.";

    internal static string Src => Path.Combine(Round11AuditAssertions.RepoRoot, "src");

    // The self compiler's front-end state, for probes that need more than its command line.
    internal sealed class SelfFrontEnd
    {
        public SourceTable Sources = new(64);
        public ManifestBundle Bundle = new(0);
        public DiagnosticBag Diags = new(32);
        public Interner Names = new(512);
        public TokenArena Tokens = new(16384);
        public AstArena Ast = new(4096);
        public BinderCtx Bctx;
        public TypeTable Types = new(256);
        public MirModuleArena Mir = new(256);

        public void Bind()
        {
            Lexer.LexAll(ref Sources, ref Names, ref Tokens, ref Diags);
            Parser.ParseAll(in Sources, in Tokens, ref Names, ref Ast, ref Diags);
            Bctx = new BinderCtx(ref Names, false, Bundle.HasStdUnit);
            DeclBinder.BindDeclarations(ref Ast, in Tokens, ref Names, ref Bctx, ref Types, ref Mir, ref Diags);
        }

        public void Lower() => FuncLowerer.LowerAllReachable(in Ast, in Tokens, ref Names, ref Bctx, ref Types, ref Mir, ref Diags);
    }

    // Loads a one-file application with the sysroot's core and std units, as the driver does.
    internal static SelfFrontEnd Load(string source)
    {
        string temp = Directory.CreateTempSubdirectory("vibranium-limit-front-").FullName;
        try
        {
            string path = Path.Combine(temp, "Program.cs");
            File.WriteAllText(path, source);
            var front = new SelfFrontEnd();
            var pool = new BytePool(1024);
            var inputs = new Vec<ByteSlice>(1);
            inputs.Push(pool.Add(Encoding.UTF8.GetBytes(path)));
            var error = new Vibranium.Std.StringBuf(128);
            bool loaded = ManifestLoader.LoadInputs(in inputs, in pool, Encoding.UTF8.GetBytes(Src), true, ref front.Sources, ref front.Bundle, ref error);
            Assert.True(loaded, Encoding.UTF8.GetString(error.AsUtf8()));
            return front;
        }
        finally
        {
            Directory.Delete(temp, recursive: true);
        }
    }

    // Managed vib-self, and vib-stage2 when VIBRANIUM_TEST_STAGE2 is set, as the release parity gate does.
    internal static IEnumerable<(string Name, string Command, string[] Prefix)> Drivers()
    {
        yield return ("self", Round11AuditAssertions.DotnetExe, [Round11AuditAssertions.SelfCompiler]);
        if (Environment.GetEnvironmentVariable("VIBRANIUM_TEST_STAGE2") is string stage2 && stage2.Length > 0)
            yield return ("stage2", stage2, []);
    }
}

public sealed class Round12LimitBoundsTests
{
    // The walk that ties a returned borrow to a struct receiver stopped at depth 32 and then dropped the loan.
    [Fact]
    public Task DeepStructReceiverStillLendsToItsReturnedView()
    {
        const int levels = 34;
        var source = new StringBuilder("var s0 = new S0(new Vec<int>());\n");
        for (int i = 1; i <= levels; i++) source.Append($"var s{i} = new S{i}(s{i - 1});\n");
        source.Append($"ReadOnlySpan<byte> tag = s{levels}.Tag();\ns{levels}.N = 1;\nWriteLine(tag.Length);\n");
        source.Append("public struct S0(Vec<int> items) { public Vec<int> Items = items; }\n");
        for (int i = 1; i <= levels; i++)
        {
            string members = i == levels ? " public int N = 0; public ReadOnlySpan<byte> Tag() => \"deep\"u8;" : "";
            source.Append($"public struct S{i}(S{i - 1} inner) {{ public S{i - 1} Inner = inner;{members} }}\n");
        }
        return Round12RuleWitness.RejectAsync(source.ToString(), "VIB003");
    }

    // A struct type that repeats among the fields keeps the same Copy, zero-default and move answers.
    [Fact]
    public async Task RepeatedSubstructFieldsKeepTheirCopyZeroAndMoveRules()
    {
        var accepted = await Round12RuleWitness.CheckAllAsync("""
            var p = default(P);
            var q = p;
            WriteLine(p.a.x + q.b.x);
            public struct Q { public int x; }
            public struct P { public Q a; public Q b; }
            """);
        Assert.Empty(accepted.Stage0);
        Assert.Empty(accepted.Analyzer);
        Assert.True(accepted.Self.Length == 0, accepted.SelfOutput);
        await Round12RuleWitness.RejectAsync("""
            var p = default(P);
            WriteLine(p.b.s);
            public struct Q { public string s; }
            public struct P { public Q a; public Q b; }
            """, "VIB008");
        await Round12RuleWitness.RejectAsync("""
            Use(new P(new Q(new Vec<int>()), new Q(new Vec<int>())));
            static void Use(P p) { P q = p; WriteLine(q.a.v.Count); WriteLine(p.a.v.Count); }
            public struct Q(Vec<int> items) { public Vec<int> v = items; }
            public struct P(Q first, Q second) { public Q a = first; public Q b = second; }
            """, "VIB001");
    }

    // 40 levels, each with two fields of the level below: 2^40 paths through 41 types. Each predicate must visit a
    // type once, and still reach a deciding field after the repeated ones.
    [Fact]
    public async Task SharedSubstructsAreWalkedOnce()
    {
        var walk = Task.Run(() =>
        {
            var ast = new AstArena(8);
            ast.Types.Push(default);
            ast.Types.Push(new TypeDecl { Flags = DeclFlags.IsDisposable });
            var types = new TypeTable(64);
            int top = MakeStruct(ref types, 0, "S0", [TypeIds.I32]);
            for (int i = 1; i <= 40; i++) top = MakeStruct(ref types, 0, $"S{i}", [top, top]);
            int withVec = MakeStruct(ref types, 0, "WithVec", [top, top, types.MakeVec(TypeIds.I32)]);
            int withString = MakeStruct(ref types, 0, "WithString", [top, top, TypeIds.Str]);
            int resource = MakeStruct(ref types, 1, "Resource", []);
            int withResource = MakeStruct(ref types, 0, "WithResource", [top, top, resource]);
            return new[]
            {
                types.IsCopy(top, in ast), types.IsZeroSafe(top, in ast), types.IsLinear(top, in ast),
                types.IsCopy(withVec, in ast), types.IsZeroSafe(withString, in ast), types.IsLinear(withResource, in ast),
            };
        });
        Assert.True(await Task.WhenAny(walk, Task.Delay(TimeSpan.FromSeconds(30))) == walk, "shared substructs were walked once per path");
        Assert.Equal(new[] { true, true, false, false, false, true }, await walk);
    }

    internal static int MakeStruct(ref TypeTable types, int declId, string name, int[] fieldTypes)
    {
        int typeId = types.MakeUserType(TypeKinds.Struct, declId, Encoding.UTF8.GetBytes(name), []);
        TypeInfo info = types.Items[typeId];
        info.FieldStart = types.Fields.Count;
        info.FieldCount = fieldTypes.Length;
        foreach (int fieldType in fieldTypes) types.Fields.Push(new ConcreteField(0, fieldType, 0, -1));
        types.Items[typeId] = info;
        return typeId;
    }

    // The exponent stopped growing at ten million, so it could cancel an equally long mantissa.
    [Fact]
    public void LongDecimalExponentsCancelExactly()
    {
        AssertDecimal(Literal("1", 10_000_000, "e-100000000"), fits: true, 0.0);
        AssertDecimal(Literal("1", 10_000_000, "e-10000000"), fits: true, 1.0);
        AssertDecimal(Literal("0.", 9_999_999, "1e+100000000"), fits: false, 0.0);
        AssertDecimal(Literal("0.", 9_999_999, "1e+10000000"), fits: true, 1.0);
        AssertDecimal("1e+999999999999999999999"u8.ToArray(), fits: false, 0.0);
        AssertDecimal("1e-999999999999999999999"u8.ToArray(), fits: true, 0.0);
        AssertDecimal("0e+999999999999999999999"u8.ToArray(), fits: true, 0.0);
        AssertDecimal("0.0001e+0004"u8.ToArray(), fits: true, 1.0);
    }

    private static byte[] Literal(string head, int zeros, string tail)
    {
        var bytes = new byte[head.Length + zeros + tail.Length];
        Encoding.ASCII.GetBytes(head, bytes);
        bytes.AsSpan(head.Length, zeros).Fill((byte)'0');
        Encoding.ASCII.GetBytes(tail, bytes.AsSpan(head.Length + zeros));
        return bytes;
    }

    private static void AssertDecimal(byte[] literal, bool fits, double value)
    {
        Assert.Equal(fits, DeclBinder.TryParseExactDecimalFloat(literal, isSingle: false, out long bits));
        if (fits) Assert.Equal(BitConverter.DoubleToInt64Bits(value), bits);
        Assert.Equal(fits, DeclBinder.TryParseExactDecimalFloat(literal, isSingle: true, out bits));
        if (fits) Assert.Equal((long)BitConverter.SingleToInt32Bits((float)value), bits);
    }

    [Fact]
    public Task SignedDecimalExponentsMatchInConstantsAndAtRunTime() => Round12RuleWitness.AcceptAsync("""
        const double K = 1.25e+0002;
        double r = 250.0e-0001;
        WriteLine((long)K);
        WriteLine((long)r);
        """, "125\n25\n");

    // The new packing and keys still carry an argument name and a ref foreach's declared type.
    [Fact]
    public Task NamedArgumentsAndRefForeachStillRoundTrip() => Round12RuleWitness.AcceptAsync("""
        Vec<int> v = [1, 2];
        foreach (ref int x in v.AsSpan()) x *= 10;
        WriteLine(Sub(a: v[1], b: v[0]));
        static int Sub(int a, int b) => a - b;
        """, "10\n");

    [Theory]
    [InlineData("Vec<int> v = [1];\nforeach (ref long x in v.AsSpan()) WriteLine(x);\n", "requires the exact element type")]
    [InlineData("double d = 1.0e+999999999999;\nWriteLine((long)d);\n", "error VIB000")]
    [InlineData("WriteLine(Sub(b: 1, a: 2));\nstatic int Sub(int a, int b) => a - b;\n", "Named arguments out of parameter order")]
    public void SelfStillRejectsWithoutOutput(string source, string message)
    {
        string temp = Directory.CreateTempSubdirectory("vibranium-limit-reject-").FullName;
        try
        {
            string path = Path.Combine(temp, "Program.cs");
            string ir = Path.Combine(temp, "out.ll");
            File.WriteAllText(path, source);
            var run = Round12RuleWitness.Run(Round11AuditAssertions.DotnetExe, null, Round11AuditAssertions.SelfCompiler, "emit-ll", path, "--sysroot", LimitBounds.Src, "-o", ir);
            Assert.Equal(1, run.Exit);
            Assert.Contains("error VIB000", run.Err, StringComparison.Ordinal);
            Assert.Contains(message, run.Err, StringComparison.Ordinal);
            Assert.False(File.Exists(ir));
        }
        finally
        {
            Directory.Delete(temp, recursive: true);
        }
    }

    // 1,024 instances of Body each lower 1,025 one-place lists for Clear, so a list starts past 20 bits.
    [Fact]
    public void DriverStopsWhenAPlaceListStartOverflows() =>
        AssertDriverStops(ManyPlaceLists(32, 1025), LimitBounds.Program, ManyPlaceLists(2, 4));

    private static string ManyPlaceLists(int enums, int clears)
    {
        var source = new StringBuilder("var v = new Vec<int>();\n");
        for (int i = 0; i < enums; i++)
        {
            for (int j = 0; j < enums; j++) source.Append($"P.Body<E{i}, E{j}>(ref v);\n");
        }
        for (int i = 0; i < enums; i++) source.Append($"enum E{i} {{ A }}\n");
        source.Append("static class P\n{\n    public static void Body<T, U>(ref Vec<int> v)\n    {\n");
        for (int i = 0; i < clears; i++) source.Append("        v.Clear();\n");
        source.Append("    }\n}\n");
        return source.ToString();
    }

    // S17 has 393,215 assignment slots and 2,000 branches give over 6,001 blocks: their product passes int.MaxValue.
    [Fact]
    public void DriverStopsWhenADenseTableLengthOverflows() =>
        AssertDriverStops(WideStruct(17, 2000), LimitBounds.Method, WideStruct(3, 4));

    private static string WideStruct(int doublings, int branches)
    {
        var source = new StringBuilder("public struct S0 { public int x; }\n");
        for (int i = 1; i <= doublings; i++) source.Append($"public struct S{i} {{ public S{i - 1} a; public S{i - 1} b; }}\n");
        source.Append($"static class P\n{{\n    static void Main()\n    {{\n        S{doublings} s = default;\n        bool flag = false;\n");
        for (int i = 0; i < branches; i++) source.Append("        if (flag) return;\n");
        source.Append($"        WriteLine(s{string.Concat(Enumerable.Repeat(".a", doublings))}.x);\n    }}\n}}\n");
        return source.ToString();
    }

    // 10,000 statements with operators are one block of about 60,000 instructions and 50,000 locals, too many for
    // a liveness table of instructions x locals. In the second row the borrow taken before them is used after them.
    [Theory]
    [InlineData("return x;", 0, "")]
    [InlineData("return x + first;", 1, "error VIB003: Cannot mutate value while borrowed.")]
    public void SelfChecksTenThousandStatementsWithOperators(string end, int exit, string diagnostic)
    {
        var source = new StringBuilder("WriteLine(F(1));\nstatic int F(int x)\n{\n    int y = 1;\n    ref int first = ref y;\n    y = 2;\n");
        for (int i = 0; i < 9_999; i++) source.Append("    x += (x ^ 5) * 3 + 1;\n");
        source.Append($"    {end}\n}}\n");
        string temp = Directory.CreateTempSubdirectory("vibranium-limit-long-").FullName;
        try
        {
            string path = Path.Combine(temp, "Program.cs");
            File.WriteAllText(path, source.ToString());
            foreach (var (_, command, prefix) in LimitBounds.Drivers())
            {
                var run = Round12RuleWitness.Run(command, null, [.. prefix, "check", path, "--sysroot", LimitBounds.Src]);
                Assert.True(run.Exit == exit, run.Err);
                Assert.Equal("", run.Out);
                Assert.Contains(diagnostic, run.Err, StringComparison.Ordinal);
                Assert.Equal(exit, Regex.Matches(run.Err, @"VIB\d{3}").Count);
                if (exit == 0) Assert.Equal("", run.Err);
                else Assert.Contains("Program.cs(6,", run.Err, StringComparison.Ordinal);
            }
        }
        finally
        {
            Directory.Delete(temp, recursive: true);
        }
    }

    // The call marks `s` as used while it runs. A mark that outlived the call would make Add see a live borrow.
    [Fact]
    public Task ACallsLivenessMarksEndWithTheCall() => Round12RuleWitness.AcceptAsync("""
        Vec<int> v = [1, 2];
        ReadOnlySpan<int> s = v.AsReadOnlySpan();
        Use(s);
        v.Add(3);
        WriteLine(v.Count);
        static void Use(ReadOnlySpan<int> view) => WriteLine(view[0]);
        """, "1\n3\n");

    // `build` stops with the limit alone on stderr, does not run the C compiler and leaves existing files at both
    // output paths as they were. The small twin builds both with clang-18.
    private static void AssertDriverStops(string source, string message, string smallTwin)
    {
        string temp = Directory.CreateTempSubdirectory("vibranium-limit-build-").FullName;
        try
        {
            string path = Path.Combine(temp, "Program.cs");
            string twin = Path.Combine(temp, "Twin.cs");
            File.WriteAllText(path, source);
            File.WriteAllText(twin, smallTwin);
            string recorder = Path.Combine(temp, "cc.sh");
            File.WriteAllText(recorder, "#!/bin/sh\n: > \"$0.ran\"\nexit 1\n");
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(recorder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            foreach (var (name, command, prefix) in LimitBounds.Drivers())
            {
                string output = Path.Combine(temp, name);
                Directory.CreateDirectory(output);
                string app = Path.Combine(output, "app");
                string ir = Path.Combine(output, "out.ll");
                File.WriteAllText(app, "old binary");
                File.WriteAllText(ir, "old ir");

                var run = Round12RuleWitness.Run(command, null, [.. prefix, "build", path, "--sysroot", LimitBounds.Src, "-o", app, "--emit-ll", ir, "--cc", recorder]);
                Assert.Equal((101, "", $"panic: {message}\n"), run);
                Assert.False(File.Exists(recorder + ".ran"));
                Assert.Equal(new[] { "app", "out.ll" }, Directory.EnumerateFileSystemEntries(output).Select(entry => Path.GetFileName(entry)).Order(StringComparer.Ordinal).ToArray());
                Assert.Equal("old binary", File.ReadAllText(app));
                Assert.Equal("old ir", File.ReadAllText(ir));

                var small = Round12RuleWitness.Run(command, null, [.. prefix, "build", twin, "--sysroot", LimitBounds.Src, "-o", app, "--emit-ll", ir, "--cc", "clang-18"]);
                Assert.True(small.Exit == 0, small.Out + small.Err);
                Assert.NotEqual("old binary", File.ReadAllText(app));
                Assert.NotEqual("old ir", File.ReadAllText(ir));
            }
        }
        finally
        {
            Directory.Delete(temp, recursive: true);
        }
    }

    // LLVM symbol names keep 48 characters and a 32-bit hash of the compiler's key. Each test reads the real keys of
    // a template from the self front end, then picks two type names whose symbols collide.
    private const string LongOwner = "LongGenericOwnerForTestingStableFunctionIdentity";

    [Fact]
    public void DriverStopsWhenTwoFunctionSymbolsCollide()
    {
        static string Source(string first, string second) => $$"""
            WriteLine({{LongOwner}}<{{first}}>.F());
            WriteLine({{LongOwner}}<{{second}}>.F());
            enum {{first}} { One }
            enum {{second}} { One }
            static class {{LongOwner}}<T> where T : unmanaged { public static int F() => 1; }
            """;
        var front = LimitBounds.Load(Source("Q0000000", "R0000000"));
        front.Bind();
        front.Lower();
        var keys = new List<string>();
        for (int i = 0; i < front.Mir.FuncInstances.Count; i++) keys.Add(Encoding.UTF8.GetString(front.Mir.GetFuncKey(i)));
        AssertEmitStops(Source, keys, "@vib_fn_");
    }

    // A disposable class meets in its free function's name.
    [Fact]
    public void DriverStopsWhenTwoClassSymbolsCollide()
    {
        static string Source(string first, string second) => $$"""
            using var a = new {{LongOwner}}<int, {{first}}>();
            using var b = new {{LongOwner}}<int, {{second}}>();
            enum {{first}} { One }
            enum {{second}} { One }
            sealed class {{LongOwner}}<T, U> : System.IDisposable
                where T : unmanaged where U : unmanaged
            {
                public void Dispose() => WriteLine(7);
            }
            """;
        AssertEmitStops(Source, OwnerKeys(Source("Q0000000", "R0000000"), TypeKinds.Class, drop: false), "@__vib_free_linear_");
    }

    // A struct with nothing to drop meets only in its LLVM type name.
    [Fact]
    public void DriverStopsWhenTwoStructTypeNamesCollide()
    {
        static string Source(string first, string second) => $$"""
            {{LongOwner}}<{{first}}> a = default;
            {{LongOwner}}<{{second}}> b = default;
            WriteLine(a.X + b.X);
            enum {{first}} { One }
            enum {{second}} { One }
            public struct {{LongOwner}}<T> where T : unmanaged { public int X; }
            """;
        AssertEmitStops(Source, OwnerKeys(Source("Q0000000", "R0000000"), TypeKinds.Struct, drop: false), "%struct.");
    }

    // A class that owns nothing linear meets first in its LLVM storage type name: its drop hashes another key.
    [Fact]
    public void DriverStopsWhenTwoClassTypeNamesCollide()
    {
        static string Source(string first, string second) => $$"""
            var a = new {{LongOwner}}<{{first}}>();
            var b = new {{LongOwner}}<{{second}}>();
            WriteLine(a.X + b.X);
            enum {{first}} { One }
            enum {{second}} { One }
            sealed class {{LongOwner}}<T> where T : unmanaged { public int X; }
            """;
        AssertEmitStops(Source, OwnerKeys(Source("Q0000000", "R0000000"), TypeKinds.Class, drop: false), "%class.");
    }

    // A struct that owns a Vec has drop glue, which is emitted before the type names.
    [Fact]
    public void DriverStopsWhenTwoDropSymbolsCollide()
    {
        static string Source(string first, string second) => $$"""
            var a = new {{LongOwner}}<{{first}}>(new Vec<int>());
            var b = new {{LongOwner}}<{{second}}>(new Vec<int>());
            WriteLine(a.V.Count + b.V.Count);
            enum {{first}} { One }
            enum {{second}} { One }
            public struct {{LongOwner}}<T>(Vec<int> items) where T : unmanaged { public Vec<int> V = items; }
            """;
        AssertEmitStops(Source, OwnerKeys(Source("Q0000000", "R0000000"), TypeKinds.Struct, drop: true), "Struct_");
    }

    // What the emitter hashes for the template's LongOwner instances: a type or free symbol hashes name$decl<args>,
    // a drop symbol hashes the type's own key.
    private static List<string> OwnerKeys(string source, int kind, bool drop)
    {
        var front = LimitBounds.Load(source);
        front.Bind();
        front.Lower();
        var keys = new List<string>();
        for (int i = 0; i < front.Types.ConcreteUserTypes.Count; i++)
        {
            int typeId = front.Types.ConcreteUserTypes[i];
            TypeInfo info = front.Types.Items[typeId];
            if (info.Kind != kind || front.Types.ContainsTypeParam(typeId) ||
                Encoding.UTF8.GetString(front.Names.Text(front.Ast.Types[info.A].NameId)) != LongOwner) continue;
            var args = new string[info.C];
            for (int a = 0; a < info.C; a++) args[a] = Encoding.UTF8.GetString(front.Types.GetKey(front.Types.TypeArgs[info.B + a]));
            keys.Add(drop ? Encoding.UTF8.GetString(front.Types.GetKey(typeId)) : $"{LongOwner}${info.A}<{string.Join(',', args)}>");
        }
        return keys;
    }

    // `keys` holds what the emitter hashes for the template's Q0000000 and R0000000 instantiations. Other names of the
    // same length keep every declaration id, so only the two names change in the keys.
    private static void AssertEmitStops(Func<string, string, string> source, List<string> keys, string symbolStart)
    {
        string firstKey = Assert.Single(keys, key => key.Contains("Q0000000", StringComparison.Ordinal) && !key.EndsWith(".Dispose", StringComparison.Ordinal));
        string secondKey = Assert.Single(keys, key => key.Contains("R0000000", StringComparison.Ordinal) && !key.EndsWith(".Dispose", StringComparison.Ordinal));
        var (first, second) = CollidingNames(firstKey, secondKey);
        // The one line names the symbol, which ends in the hash both keys share.
        uint hash = Fnv(2166136261u, firstKey.Replace("Q0000000", first, StringComparison.Ordinal));
        string line = $@"\A{Regex.Escape($"panic: {LimitBounds.SymbolHead}{symbolStart}")}[A-Za-z0-9_]*_{hash:x8}{Regex.Escape(LimitBounds.SymbolTail)}\n\z";
        string temp = Directory.CreateTempSubdirectory("vibranium-limit-symbol-").FullName;
        try
        {
            string distinct = Path.Combine(temp, "Distinct.cs");
            string colliding = Path.Combine(temp, "Colliding.cs");
            File.WriteAllText(distinct, source("Q0000000", "R0000000"));
            File.WriteAllText(colliding, source(first, second));
            foreach (var (name, command, prefix) in LimitBounds.Drivers())
            {
                string ir = Path.Combine(temp, name + ".ll");
                var run = Round12RuleWitness.Run(command, null, [.. prefix, "emit-ll", colliding, "--sysroot", LimitBounds.Src, "-o", ir]);
                Assert.Equal((101, ""), (run.Exit, run.Out));
                Assert.Matches(line, run.Err);
                Assert.False(File.Exists(ir));
                var accepted = Round12RuleWitness.Run(command, null, [.. prefix, "emit-ll", distinct, "--sysroot", LimitBounds.Src, "-o", ir]);
                Assert.True(accepted.Exit == 0, accepted.Out + accepted.Err);
            }
        }
        finally
        {
            Directory.Delete(temp, recursive: true);
        }
    }

    // A birthday search over the emitter's 32-bit FNV-1a: about 58 of the 500,000 x 500,000 pairs collide. The names vary in
    // every letter, because FNV spreads too little for names that differ in a few digits.
    private static (string First, string Second) CollidingNames(string firstKey, string secondKey)
    {
        var (head, tail) = Around(firstKey, "Q0000000");
        uint state = Fnv(2166136261u, head);
        var seen = new Dictionary<uint, string>();
        for (int i = 0; i < 500_000; i++)
        {
            string name = Name('Q', i);
            seen[Fnv(Fnv(state, name), tail)] = name;
        }
        (head, tail) = Around(secondKey, "R0000000");
        state = Fnv(2166136261u, head);
        for (int i = 0; i < 500_000; i++)
        {
            string name = Name('R', i);
            if (seen.TryGetValue(Fnv(Fnv(state, name), tail), out string? first)) return (first, name);
        }
        throw new InvalidOperationException("No colliding names.");
    }

    // The i-th of 26^7 names in a fixed scattered order: 5,000,000,029 shares no factor with 26, so no name repeats.
    private static string Name(char first, int i)
    {
        long rest = (long)((UInt128)5_000_000_029 * (uint)(i + 1) % 8_031_810_176);
        return string.Create(8, (first, rest), static (chars, state) =>
        {
            chars[0] = state.first;
            for (int at = 1; at < chars.Length; at++, state.rest /= 26) chars[at] = (char)('A' + state.rest % 26);
        });
    }

    private static (string Head, string Tail) Around(string key, string name)
    {
        int at = key.IndexOf(name, StringComparison.Ordinal);
        // The names must lie past the 48 characters that survive in a symbol.
        Assert.True(at >= 48 && at == key.LastIndexOf(name, StringComparison.Ordinal), key);
        return (key[..at], key[(at + name.Length)..]);
    }

    private static uint Fnv(uint hash, string text)
    {
        foreach (char c in text) hash = unchecked((hash ^ (byte)c) * 16777619u);
        return hash;
    }
}

[CollectionDefinition(nameof(Round12LimitProbeTests), DisableParallelization = true)]
public sealed class Round12LimitProbeCollection
{
}

// Direct probes of the guards. They switch the runtime's process-wide panic mode, so they run alone.
[Collection(nameof(Round12LimitProbeTests))]
public sealed class Round12LimitProbeTests
{
    private static string PanicMessage(Action action)
    {
        bool previous = VibraniumRuntime.InProcessTestMode;
        VibraniumRuntime.InProcessTestMode = true;
        try
        {
            return Assert.Throws<VibraniumPanicException>(action).Message;
        }
        finally
        {
            VibraniumRuntime.InProcessTestMode = previous;
        }
    }

    [Fact]
    public void PlaceListStartPastTwentyBitsStopsBeforeAppending()
    {
        var mir = new MirModuleArena(1);
        mir.PlaceLists.Resize(0xFFFFF, 0);
        Assert.Equal((1 << 20) | 0xFFFFF, mir.PushPlace(7));
        Assert.Equal(LimitBounds.Program, PanicMessage(() => mir.PushPlace(8)));
        Assert.Equal(0x100000, mir.PlaceLists.Count);
    }

    [Fact]
    public void LoweringStopsWhereAPlaceListWouldWrap()
    {
        const string source = "var v = new Vec<int>(); v.Add(1); v.Clear();\n";
        var full = LimitBounds.Load(source);
        full.Bind();
        full.Mir.PlaceLists.Resize(0x100000, 0);
        Assert.Equal(LimitBounds.Program, PanicMessage(full.Lower));

        // The other lists share nothing with the 20-bit start, however long they grow.
        var front = LimitBounds.Load(source);
        front.Bind();
        front.Mir.ExtraLists.Resize(0x100000, 0);
        front.Lower();
        OwnershipChecker.CheckModule(in front.Ast, in front.Tokens, in front.Names, in front.Types, in front.Mir, ref front.Diags);
        Assert.False(front.Diags.HasErrors);
    }

    [Fact]
    public void DenseTableLengthsAreCheckedInSixtyFourBits()
    {
        Assert.Equal(46340 * 46340, OwnershipChecker.DenseLength(46340, 46340));
        Assert.Equal(0, OwnershipChecker.DenseLength(0, int.MaxValue));
        Assert.Equal(int.MaxValue, OwnershipChecker.DenseLength(1, int.MaxValue));
        // 65536 x 65536 wraps to zero in 32 bits.
        foreach (var (rows, width) in new[] { (46341, 46341), (65536, 65536), (-1, 1), (1, -1) })
        {
            Assert.Equal(LimitBounds.Method, PanicMessage(() => OwnershipChecker.DenseLength(rows, width)));
        }
    }

    // CheckFunction's first table is blocks x locals. A later one can pass int.MaxValue while it stays small:
    // blocks x initialization slots (one struct local with 50,000 fields). The move pass's own blocks x locals
    // table repeats the first product, so no input passes the first check and fails that one.
    [Theory]
    [InlineData(50_000, 50_000, 0)]
    [InlineData(50_000, 1, 50_000)]
    public void OversizedCheckerTablesStop(int blocks, int locals, int fields)
    {
        var ast = new AstArena(1);
        ast.Funcs.Push(default);
        ast.Types.Push(default);
        var types = new TypeTable(32);
        int local = fields == 0 ? TypeIds.I32 : Round12LimitBoundsTests.MakeStruct(ref types, 0, "Wide", Enumerable.Repeat(TypeIds.I32, fields).ToArray());
        var mir = new MirModuleArena(8);
        mir.FuncInstances.Push(new FuncInstance(0, -1, 0, 0, 0, 0, TypeIds.Void, 0, -1));
        for (int i = 0; i < locals; i++) mir.Locals.Push(new MirLocal(-1, local, PassMode.ByValue, 0, 0));
        var end = new MirTerm(MirTermKind.Return, -1, -1, 0, 0, 0, 0, 0);
        for (int i = 0; i < blocks; i++) mir.Blocks.Push(new MirBlock(0, 0, end));
        var function = new MirFunc(0, 0, locals, 0, blocks, 0, 0);
        // The borrow pass reads a block's terminator token before the initialization table is sized.
        var tokens = new TokenArena(1);
        tokens.Tokens.Push(new Token(TokKind.Ident, 0, 0, 1, -1, 0));
        var names = new Interner(1);
        var diags = new DiagnosticBag(1);
        Assert.Equal(LimitBounds.Method, PanicMessage(() => OwnershipChecker.CheckFunction(in function, in ast, in tokens, in names, in types, in mir, ref diags)));
    }

    // Past id 134,217,726 the shifted id reached the sign bit: a named argument read as positional.
    [Fact]
    public void TaggedIdsStayOutOfTheSignBit()
    {
        const int last = TaggedId.MaxId;
        Assert.Equal(134217726, last);
        foreach (PassMode mode in Enum.GetValues<PassMode>())
        {
            foreach (int id in new[] { -1, 0, last })
            {
                var argument = new AstNode(AstKind.CallArg, 0, CallArgBits.Pack(mode, id), 0, 0, 0);
                Assert.Equal(mode, CallArgBits.Mode(in argument));
                Assert.Equal(id, CallArgBits.NameId(in argument));
            }
            foreach (int id in new[] { -2, last + 1, int.MaxValue })
            {
                Assert.Equal(LimitBounds.Program, PanicMessage(() => CallArgBits.Pack(mode, id)));
            }
        }
        // The ref flags of a foreach.
        foreach (int flags in new[] { 0, 2, 4 })
        {
            Assert.Equal(flags, TaggedId.Pack(-1, flags));
            Assert.Equal(16 | flags, TaggedId.Pack(0, flags));
            Assert.Equal(0x7ffffff0 | flags, TaggedId.Pack(last, flags));
        }
        Assert.Equal(LimitBounds.Program, PanicMessage(() => TaggedId.Pack(0, 16)));
        Assert.Equal(LimitBounds.Program, PanicMessage(() => TaggedId.Pack(0, -1)));
    }

    // Arity was cut to 16 bits, so arities 0 and 65,536 of one name shared a key.
    [Fact]
    public void TypeKeysKeepTheWholeArity()
    {
        var names = new Interner(8);
        var bctx = new BinderCtx(ref names, false);
        var ast = new AstArena(1);
        int name = names.Intern("T"u8);
        _ = bctx.AppGlobalTypeByNameArity.Set(DeclBinder.PackNameArity(name, 0), 11);
        _ = bctx.AppGlobalTypeByNameArity.Set(DeclBinder.PackNameArity(name, 65536), 22);
        Assert.Equal(11, DeclBinder.LookupUnqualifiedTypeDecl(name, 0, UnitKinds.App, -1, -1, 0, 0, in ast, in names, in bctx));
        Assert.Equal(22, DeclBinder.LookupUnqualifiedTypeDecl(name, 65536, UnitKinds.App, -1, -1, 0, 0, in ast, in names, in bctx));
    }

    // The builtin using-static key was -1000000 + (id << 16) + type id. Past 65,535 types it met other pairs, and the
    // non-negative user owner keys that share its list: (0, 1000000) was K's key below.
    [Fact]
    public void BuiltinUsingStaticKeysMeetNoOtherOwner()
    {
        var keys = new List<long>();
        foreach (int id in new[] { 0, BuiltinStaticIds.Prelude, BuiltinStaticIds.OptionExtensions })
        {
            foreach (int typeId in new[] { 0, TypeIds.Error, 65535, 65536, 1_000_000, int.MaxValue })
            {
                keys.Add(DeclBinder.StaticUsingKey(id, typeId));
            }
        }
        Assert.All(keys, key => Assert.True(key < 0));
        Assert.Equal(keys.Count, new HashSet<long>(keys).Count);

        // One application and no core unit, so that K is declaration 0.
        var front = new LimitBounds.SelfFrontEnd();
        front.Sources.AddFile("Program.cs"u8, "using static System.Int32;\nusing static K;\nstatic class K { public const int V = 7; }\nstatic class P { static int Main() => V; }\n"u8, UnitKinds.App);
        front.Bind();
        Assert.False(front.Diags.HasErrors);
        int builtin = -1;
        int user = -1;
        for (int u = 0; u < front.Ast.Usings.Count; u++)
        {
            if (front.Bctx.UsingBoundKind[u] == 3 && front.Bctx.UsingBoundTypeId[u] == TypeIds.I32) builtin = u;
            if (front.Bctx.UsingBoundKind[u] == 2 && front.Bctx.UsingBoundId[u] == 0) user = u;
        }
        Assert.True(builtin >= 0 && user >= 0);
        Assert.Equal((0, -1), (front.Bctx.UsingBoundId[user], front.Bctx.UsingBoundTypeId[user]));
        // Test state only: the type id a program with a million types could give the builtin.
        front.Bctx.UsingBoundTypeId[builtin] = 1_000_000;

        TypeDecl owner = front.Ast.Types[1];
        bool reported = false;
        bool found = DeclBinder.TryLookupImportedStaticConst(front.Names.Intern("V"u8), 1, owner.NsId, owner.UsingExtraStart, owner.UsingCount,
            front.Tokens.Tokens[0], false, in front.Ast, in front.Names, in front.Bctx, ref front.Diags, ref reported,
            out _, out _, out _, out long value, out _);
        Assert.True(found);
        Assert.Equal(7, value);
    }
}
