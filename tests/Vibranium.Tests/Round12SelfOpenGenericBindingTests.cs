using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Vibranium.Analyzer;
using Vibranium.Backend.Llvm;
using Vibranium.Cli;
using Xunit;

namespace Vibranium.Tests;

// Open-generic Step 2a binding + Step 2b replay parity tests for self-fix-generic (N119 + N137).
public sealed class Round12SelfOpenGenericBindingTests
{
    // vib-self leg always; Stage-0 `vib build` leg (opt-18 verify, -O0 and -O3 with ASan/LSan against .NET 11) only when
    // stage0Native. Rows whose Stage-0 build is still blocked by roslyn-generic-mir RC-4 stay check-only until MR 2.
    internal static async Task AssertSelfRuntimeAndStage0Async(string source, string expected, string? csharpWarning, bool stage0Native)
    {
        var check = await Round12RuleWitness.CheckAllAsync(source, requireNoWarnings: csharpWarning is null);
        Assert.True(check.Stage0.Length == 0, "Stage-0 check rejected: " + string.Join(",", check.Stage0));
        Assert.True(check.Analyzer.Length == 0, "Analyzer rejected: " + string.Join(",", check.Analyzer));
        Assert.True(check.Self.Length == 0, "vib-self rejected:\n" + check.SelfOutput);

        string src = Path.Combine(Round11AuditAssertions.RepoRoot, "src");
        string temp = Path.Combine(Path.GetTempPath(), $"vibranium-r12-open-generic-{Guid.NewGuid():N}");
        Directory.CreateDirectory(temp);
        try
        {
            string path = Path.Combine(temp, "Program.cs");
            File.WriteAllText(path, source, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            var compilation = VibraniumCompilerDriver.CreateCompilationFromPath(path, "OpenGenericSelfParity", includeStd: true);
            if (csharpWarning is not null)
            {
                var reported = compilation.GetDiagnostics().Where(d => d.Severity >= DiagnosticSeverity.Warning).ToArray();
                Assert.True(reported.Length > 0 && reported.All(d => d.Id == csharpWarning && d.Severity == DiagnosticSeverity.Warning),
                    $"Expected C# warning {csharpWarning} only:\n" + string.Join("\n", reported.Select(d => d.ToString())));
            }

            string managedDll = Path.Combine(temp, "OpenGenericSelfParity.dll");
            string bootstrap = Path.Combine(src, "Vibranium.Core", "Bootstrap", "VibraniumAppBootstrap.cs");
            var emit = compilation.AddSyntaxTrees(CSharpSyntaxTree.ParseText(
                File.ReadAllText(bootstrap), new CSharpParseOptions(LanguageVersion.CSharp15), path: bootstrap)).Emit(managedDll);
            Assert.True(emit.Success, string.Join("\n", emit.Diagnostics));
            File.Copy(typeof(Vibranium.Option<>).Assembly.Location, Path.Combine(temp, "Vibranium.Core.dll"));
            File.Copy(typeof(Vibranium.Std.StringBuf).Assembly.Location, Path.Combine(temp, "Vibranium.Std.dll"));
            File.WriteAllText(Path.Combine(temp, "OpenGenericSelfParity.runtimeconfig.json"), """
                {"runtimeOptions":{"tfm":"net11.0","framework":{"name":"Microsoft.NETCore.App","version":"11.0.0"},"configProperties":{"System.Globalization.Invariant":true}}}
                """);
            string dotnet = Round11AuditAssertions.DotnetExe;
            var managed = Round12RuleWitness.Run(dotnet, null, managedDll);
            Assert.Equal((0, expected, ""), managed);

            if (stage0Native)
            {
                var stage0 = VibraniumCompilerDriver.CheckAndEmitIr(compilation, new LlvmEmitOptions(AddressSanitizer: true));
                Assert.True(stage0.Success, string.Join("\n", stage0.Errors));
                string stage0Ir = Path.Combine(temp, "stage0.ll");
                File.WriteAllText(stage0Ir, stage0.LlvmIr);
                var stage0Verify = Round12RuleWitness.Run("opt-18", null, "-passes=verify", "-disable-output", stage0Ir);
                Assert.True(stage0Verify.Exit == 0, stage0Verify.Err);
                string stage0Binary = Path.Combine(temp, "stage0-program");
                foreach (string optimization in new[] { "-O0", "-O3" })
                {
                    var stage0Build = Round12RuleWitness.Run("clang-18", null, optimization, stage0Ir, "-o", stage0Binary, "-fsanitize=address,leak");
                    Assert.True(stage0Build.Exit == 0, stage0Build.Err);
                    Assert.Equal(managed, Round12RuleWitness.Run(stage0Binary, null));
                }
            }

            string ir = Path.Combine(temp, "self.ll");
            var lower = Round12RuleWitness.Run(dotnet, null, Round11AuditAssertions.SelfCompiler,
                "emit-ll", path, "--sysroot", src, "--asan", "-o", ir);
            Assert.True(lower.Exit == 0, lower.Out + lower.Err);
            var verify = Round12RuleWitness.Run("opt-18", null, "-passes=verify", "-disable-output", ir);
            Assert.True(verify.Exit == 0, verify.Err);
            string native = Path.Combine(temp, "program");
            foreach (string optimization in new[] { "-O0", "-O3" })
            {
                var build = Round12RuleWitness.Run("clang-18", null, optimization, ir, "-o", native, "-fsanitize=address,leak");
                Assert.True(build.Exit == 0, build.Err);
                Assert.Equal(managed, Round12RuleWitness.Run(native, null));

                // The release parity gate provides the independently bootstrapped native compiler.
                if (Environment.GetEnvironmentVariable("VIBRANIUM_TEST_STAGE2") is string stage2 && stage2.Length > 0)
                {
                    var nativeBuild = Round12RuleWitness.Run(stage2, null, "build", path, "--sysroot", src,
                        optimization, "--asan", "--cc", "clang-18", "-o", native);
                    Assert.True(nativeBuild.Exit == 0, nativeBuild.Out + nativeBuild.Err);
                    Assert.Equal(managed, Round12RuleWitness.Run(native, null));
                }
            }
        }
        finally
        {
            Directory.Delete(temp, recursive: true);
        }
    }

    public static IEnumerable<object[]> OpenGenericAccepted()
    {
        yield return ["or-s13-pos-generic-inst", "WriteLine(T.G(true, 1, 2));\nWriteLine(T.G(false, 1.5, 2.5));\nWriteLine(T.G(true, 7L, 8L));\nstatic class T { public static long G<X>(bool c, X a, X b) => H.Show(c ? a : b); }\nstatic class H { public static long Show<X>(X x) => 1; public static long Show(int x) => x; public static long Show(double x) => -1; }\n", "1\n1\n1\n"];
        yield return ["s13-pos-generic-inst", "WriteLine(T.G(true, 1, 2));\nWriteLine(T.G(false, 1.5, 2.5));\nWriteLine(T.G(true, 7L, 8L));\nstatic class T { public static long G<X>(bool c, X a, X b) => H.Show(c ? a : b); }\nstatic class H { public static long Show<X>(X x) => 1; public static long Show(int x) => x; public static long Show(double x) => -1; }\n", "1\n1\n1\n"];
        yield return ["s13b-generic-inst-nocond", "WriteLine(T.G(1.5));\nstatic class T { public static long G<X>(X a) => H.Show(a); }\nstatic class H { public static long Show<X>(X x) => 1; public static long Show(double x) => -1; }\n", "1\n"];
        yield return ["r4-16-span-slice-intrinsic-vs-ext-in-gbody", "WriteLine(Q.G(1));\nstatic class Ext\n{\n    public static Span<int> Slice<U>(this Span<int> s, U x) where U : unmanaged => s.Slice(0, 1);\n}\nstatic class Q\n{\n    public static int G<T>(T x) where T : unmanaged\n    {\n        Span<int> s = [10, 20, 30];\n        return s.Slice(x)[0];\n    }\n}\n", "10\n"];
        yield return ["g30-body-owner-tp-two-arg", "var p = new P<int>(); WriteLine(p.Call(5));\nstruct P<T> where T : unmanaged { public int Call(T x) => F(x, 1); public int F(T a, int b) => 1; public int F(int a, int b) => 2; }\n", "1\n"];
        yield return ["g31-body-generic-in-generic-ext", "WriteLine(H.G(5));\nstatic class H { public static int G<T>(T x) where T : unmanaged { Span<T> s = [x]; return s.F(x); } }\nstatic class X { public static int F<U>(this Span<U> s, U b) where U : unmanaged => 1; public static int F<U>(this Span<int> s, U b) where U : unmanaged => 2; }\n", "1\n"];
        yield return ["g32-body-method-tp-nested-call", "WriteLine(H.G(5));\nstatic class H { public static int G<T>(T x) where T : unmanaged { Option<T> o = Some(x); return F(o, x); } static int F<U>(Option<U> a, U b) where U : unmanaged => 1; static int F<U>(Option<int> a, U b) where U : unmanaged => 2; }\n", "1\n"];
        yield return ["e01-gbody-move-in", "using static X;\nWriteLine(H.G(5));\nstatic class H { public static int G<T>(T x) where T : unmanaged { Vec<int> v = Move<Vec<int>>([4]); return v[0]; } }\nstatic class X { public static Vec<int> Move<T>(in Vec<int> value) => [81]; }\n", "81\n"];
        yield return ["e03-gbody-writeline-ext-in", "using static X<byte>;\nH.G(5);\nstatic class H { public static void G<U>(U x) where U : unmanaged { WriteLine([65, 66]); } }\nstatic class X<T> where T : unmanaged { public static void WriteLine(in ReadOnlySpan<T> utf8) { Prelude.WriteLine(901); } }\n", "AB\n"];
        yield return ["e12-gclass-move-in", "using static X;\nWriteLine(new P<int>(5).Go());\nstruct P<T> where T : unmanaged { T v; public P(T x) { v = x; } public int Go() { Vec<int> w = Move<Vec<int>>([4]); return w[0]; } }\nstatic class X { public static Vec<int> Move<T>(in Vec<int> value) => [81]; }\n", "81\n"];
        yield return ["e14-gbody-some-opt-in", "using static X;\nWriteLine(H.G(5));\nstatic class H { public static int G<U>(U x) where U : unmanaged { Option<int> v = Prelude.Some(73); var q = Some(v); return q.Value.UnwrapOr(-5); } }\nstatic class X { public static Some<Option<T>> Some<T>(in Option<T> value) => Prelude.Some<Option<T>>(None); }\n", "-5\n"];
        yield return ["e26-lfunc-generic-move-in", "using static X;\nWriteLine(G(5));\nstatic int G<T>(T x) where T : unmanaged { Vec<int> v = Move<Vec<int>>([4]); return v[0]; }\nstatic class X { public static Vec<int> Move<T>(in Vec<int> value) => [81]; }\n", "81\n"];
        yield return ["N-nearer-extension-only", "WriteLine(Home.Inner.Q.G(5));public struct Box{}namespace NearSpace{public static class N{public static int Pick(this Box b,int x)=>42;}}namespace FarSpace{public static class F{public static int Pick<U>(this Box b,U x)=>72;}}namespace Home{using FarSpace;namespace Inner{using NearSpace;public static class Q{public static int G<T>(T unused){var b=new Box();return b.Pick(3);}}}}\n", "42\n"];
        yield return ["r5-02-p0-nearer-ns-concrete-ext-hides-outer-ns-generic-ext", "WriteLine(Home.Inner.Q.G(5));\npublic struct Box { public int Pick(int x) => 41; }\nnamespace NearSpace { public static class N { public static int Pick(this Box b, int x) => 42; } }\nnamespace FarSpace { public static class F { public static int Pick<U>(this Box b, U x) where U : unmanaged => 72; } }\nnamespace Home\n{\n    using FarSpace;\n    namespace Inner\n    {\n        using NearSpace;\n        public static class Q\n        {\n            public static int G<T>(T x) where T : unmanaged { var b = new Box(); return b.Pick(x); }\n        }\n    }\n}\n", "72\n"];
        yield return ["n137_box_unmanaged", "WriteLine(H.F(new Box<int>(5)));\nstruct Box<T> where T : unmanaged { public T V; public Box(T v) { V = v; } }\nstatic class H { public static int F<T>(Box<T> b) where T : unmanaged => 1; public static int F(int x) => 0; }\n", "1\n"];
        yield return ["n137_box_class", "WriteLine(H.F(new Box<string>(\"a\")));\nsealed class Box<T> where T : class { public T V; public Box(T v) { V = v; } }\nstatic class H { public static int F<T>(Box<T> b) where T : class => 2; public static int F(int x) => 0; }\n", "2\n"];
        yield return ["n137_box_struct", "WriteLine(H.F(new Box<int>(5)));\nstruct Box<T> where T : struct { public T V; public Box(T v) { V = v; } }\nstatic class H { public static int F<T>(Box<T> b) where T : struct => 3; public static int F(int x) => 0; }\n", "3\n"];
        yield return ["p09_chained_var", "WriteLine(H.G(5));\nstatic class H {\n    public static int G<T>(T x) where T : unmanaged {\n        var y = Pick(x);\n        return Use(y);\n    }\n    static Option<U> Pick<U>(U a) where U : unmanaged => Some(a);\n    static int Pick(int a) => a;\n    static int Use<U>(Option<U> o) where U : unmanaged => 1;\n    static int Use(Option<int> o) => 2;\n    static int Use(int v) => 3;\n}\n", "1\n"];
        yield return ["p10_chained_out_var", "WriteLine(H.G(5));\nstatic class H {\n    public static int G<T>(T x) where T : unmanaged {\n        Make(x, out var y);\n        return Use(y);\n    }\n    static void Make<U>(U a, out U b) where U : unmanaged { b = a; }\n    static void Make(int a, out int b) { b = a; }\n    static int Use<U>(U a) where U : unmanaged => 1;\n    static int Use(int a) => 2;\n}\n", "1\n"];
        yield return ["p11_chained_pattern", "Option<int> o = Some(5);\nWriteLine(H.G(o));\nstatic class H {\n    public static int G<T>(Option<T> o) where T : unmanaged {\n        if (o is Some<T>(var v)) return Use(v);\n        return 0;\n    }\n    static int Use<U>(U a) where U : unmanaged => 1;\n    static int Use(int a) => 2;\n}\n", "1\n"];
        yield return ["p12_chained_cond", "WriteLine(H.G(true, 5, 6));\nstatic class H {\n    public static int G<T>(bool c, T x, T y) where T : unmanaged {\n        var z = c ? x : y;\n        return Use(z);\n    }\n    static int Use<U>(U a) where U : unmanaged => 1;\n    static int Use(int a) => 2;\n}\n", "1\n"];
        yield return ["p14_chained_switch_expr", "WriteLine(H.G(0, 5));\nstatic class H {\n    public static int G<T>(int k, T x) where T : unmanaged {\n        var z = k switch { 0 => x, _ => x };\n        return Use(z);\n    }\n    static int Use<U>(U a) where U : unmanaged => 1;\n    static int Use(int a) => 2;\n}\n", "1\n"];
        yield return ["p16_chained_coll_elem", "WriteLine(H.G(5));\nstatic class H {\n    public static int G<T>(T x) where T : unmanaged {\n        Span<T> s = [x];\n        var e = s[0];\n        return Use(e);\n    }\n    static int Use<U>(U a) where U : unmanaged => 1;\n    static int Use(int a) => 2;\n}\n", "1\n"];
        yield return ["p76_prelude_some_ok_err_open_T", "WriteLine(H.G(5));\nstatic class H {\n    public static int G<T>(T x) where T : unmanaged {\n        Option<T> o = Some(x);\n        Result<T, int> r = Ok(x);\n        Result<int, T> e = Err(x);\n        int a = o is Some<T>(var v1) ? Use(v1) : 0;\n        int b = r is Ok<T>(var v2) ? Use(v2) : 0;\n        int c = e is Err<T>(var v3) ? Use(v3) : 0;\n        return a * 100 + b * 10 + c;\n    }\n    static int Use<U>(U a) where U : unmanaged => 1;\n    static int Use(int a) => 2;\n}\n", "111\n"];
        yield return ["p77_foreach_open_span_T", "Span<int> s = [1, 2, 3];\nWriteLine(H.G(s));\nstatic class H {\n    public static int G<T>(Span<T> s) where T : unmanaged {\n        int sum = 0;\n        foreach (var item in s) sum += Use(item);\n        return sum;\n    }\n    static int Use<U>(U a) where U : unmanaged => 1;\n    static int Use(int a) => 2;\n}\n", "3\n"];
        yield return ["p78_foreach_open_vec_T", "Vec<int> v = [1, 2];\nWriteLine(H.G(in v));\nstatic class H {\n    public static int G<T>(in Vec<T> v) where T : unmanaged {\n        int sum = 0;\n        foreach (var item in v) sum += Use(item);\n        return sum;\n    }\n    static int Use<U>(U a) where U : unmanaged => 1;\n    static int Use(int a) => 2;\n}\n", "2\n"];
        yield return ["p79_outvar_in_nested_expr_open_T", "WriteLine(H.G(5));\nstatic class H {\n    public static int G<T>(T x) where T : unmanaged => Take(Make(x, out var y), y);\n    static int Make<U>(U a, out Option<U> b) where U : unmanaged { b = Some(a); return 1; }\n    static int Make(int a, out int b) { b = a; return 2; }\n    static int Take<U>(int k, Option<U> b) where U : unmanaged => k * 10 + 1;\n    static int Take(int k, Option<int> b) => k * 10 + 2;\n    static int Take(int k, int b) => k * 10 + 3;\n}\n", "11\n"];
        yield return ["q02_target_typed_new_open_T", "WriteLine(H.G(5));\nstruct P<T> where T : unmanaged {\n    public int Tag;\n    public P(T a) { Tag = 1; }\n    public P(int a) { Tag = 2; }\n}\nstatic class H {\n    public static int G<T>(T x) where T : unmanaged {\n        P<T> p = new(x);\n        return p.Tag;\n    }\n}\n", "1\n"];
        yield return ["q03_chained_ext_return_open_T", "WriteLine(H.G(5));\nstruct B { public int Wrap(int a) => a; }\nstatic class Ext { public static Option<U> Wrap<U>(this B b, U a) where U : unmanaged => Some(a); }\nstatic class H {\n    public static int G<T>(T x) where T : unmanaged {\n        var b = new B();\n        var r = b.Wrap(x);\n        return Use(r);\n    }\n    static int Use<U>(Option<U> o) where U : unmanaged => 1;\n    static int Use(Option<int> o) => 2;\n    static int Use(int v) => 3;\n}\n", "1\n"];
        yield return ["q06_indexer_set_open_T", "var p = new P<int>();\nWriteLine(p.Go(5));\nstruct P<T> where T : unmanaged {\n    public int Tag;\n    public int this[T i] { get => Tag; [Mut] set { Tag = 10 + value; } }\n    public int this[int i] { get => Tag; [Mut] set { Tag = 20 + value; } }\n    [Mut] public int Go(T x) { this[x] = 7; return Tag; }\n}\n", "17\n"];
        yield return ["branchdecl", "WriteLine(H.G(4,true)); static class H { static bool P<T>(T a, out int y) { y=7; return true; } static int F(bool a,int b) => b; public static int G<T>(T x,bool c) { return F(c ? P(x,out var y) : P(x,out y),y); } }\n", "7\n"];
        yield return ["r14_ctor_out_var_overload", "using Vibranium;\nusing static Vibranium.Prelude;\nstruct Box<T> {\n    public int V;\n    public Box(T x, out int y) { V = 1; y = 10; }\n    public Box(int x, out long y) { V = 2; y = 20L; }\n}\nclass P {\n    static int G<T>(T x) {\n        var r = new Box<T>(x, out var y).V + y;\n        return r;\n    }\n    static void Main() => WriteLine(G(5));\n}\n", "11\n"];
        yield return ["r15_indexer_arg_out_var", "using Vibranium;\nusing static Vibranium.Prelude;\nstruct Arr<T> {\n    public int this[int i] => i + 1;\n}\nclass P {\n    static int Make(int x, out int y) { y = 100; return 1; }\n    static int Make<U>(U x, out int y) { y = 10; return 2; }\n    static int G<T>(Arr<T> a, T x) {\n        var v = a[Make(x, out var y)] + y;\n        return v;\n    }\n    static void Main() => WriteLine(G(new Arr<int>(), 5));\n}\n", "13\n"];
        yield return ["r25_cond_out_var_in_generic", "using Vibranium;\nusing static Vibranium.Prelude;\nclass P {\n    static int Make(int x, out int a) { a = 100; return 1; }\n    static int Make<U>(U x, out int a) { a = 10; return 2; }\n    static int G<T>(bool c, T x) {\n        var z = (Make(x, out var a) > 0 ? a : a + 1) + a;\n        return z;\n    }\n    static void Main() => WriteLine(G(true, 5));\n}\n", "20\n"];
        yield return ["r31_chained_recv_out_var_ctor", "using Vibranium;\nusing static Vibranium.Prelude;\nstruct S {\n    public int V;\n    public S(int v) { V = v; }\n    public int Pick(int a) => V + a;\n}\nclass P {\n    static S Make(int x, out int a) { a = x + 1; return new S(10); }\n    static S Make<U>(U x, out int a) { a = 20; return new S(100); }\n    static int G<T>(T x) {\n        var z = Make(x, out var a).Pick(a) + a;\n        return z;\n    }\n    static void Main() => WriteLine(G(5));\n}\n", "140\n"];
        yield return ["outindex", "WriteLine(H.G(4)); static class H { static int N(out int y) { y=72; return 0; } static bool Set(out int z) { z=10; return true; } static int F(bool b,int y) => y; public static int G<T>(T x) { Span<int> a=[1]; var z=F(Set(out a[N(out var y)]),y); return z; } }\n", "72\n"];
        yield return ["outplace", "WriteLine(H.G(4)); class C { public int V; public C(int v){V=v;} } static class H { static C Get(out int y) { y=72; return new C(7); } static bool Set(out int z) { z=10; return true; } static int F(bool b,int y) => y; public static int G<T>(T x) { var z=F(Set(out Get(out var y).V),y); return z; } }\n", "72\n"];
        yield return ["outtry", "WriteLine(H.G(4)); static class H { static string S(out int z) { z=72; return \"20\"; } static int F(bool a,int b)=>b; public static int G<T>(T x) => F(int.TryParse(S(out var y),out var parsed),y); }\n", "72\n"];
        yield return ["returnfields", "WriteLine(H.G(4L)); struct Box<U> where U : unmanaged { public U V; public Box(U x) { V=x; } } static class H { static Box<U> Make<U>(U x) where U : unmanaged => new Box<U>(x); public static T G<T>(T x) where T : unmanaged { var y=Make(x).V; return y; } }\n", "4\n"];
        yield return ["ctrl_setter_only_indexer", "var p = new P<int>();\nWriteLine(p.Go(5));\nstruct P<T> where T : unmanaged {\n    public int Tag;\n    public int this[T i] { [Mut] set { Tag = 10 + value; } }\n    public int this[int i] { [Mut] set { Tag = 20 + value; } }\n    [Mut] public int Go(T x) { this[x] = 7; return Tag; }\n}\n", "17\n"];
        yield return ["ctrl_ref_getter_indexer", "var p = new P<int>(1);\nWriteLine(p.Go(5));\nsealed class P<T> where T : unmanaged {\n    public int A;\n    public int B;\n    public P(int v) { A = v; B = 2; }\n    public ref int this[T i] { [Mut] [return: LifetimeOf(\"this\")] get => ref A; }\n    public ref int this[int i] { [Mut] [return: LifetimeOf(\"this\")] get => ref B; }\n    [Mut] public int Go(T x) { this[x] = 42; return A * 10 + B; }\n}\n", "422\n"];
        yield return ["ctrl_target_new_no_natural", "WriteLine(H.G(true, 5));\nstruct P<T> where T : unmanaged {\n    public int Tag;\n    public P(T a) { Tag = 1; }\n    public P(int a) { Tag = 2; }\n}\nstatic class H {\n    public static int G<T>(bool c, T x) where T : unmanaged {\n        P<T> p = c ? new(x) : new P<T>(x);\n        return p.Tag;\n    }\n}\n", "1\n"];
        yield return ["p21_same_tp_name_caller_callee", "WriteLine(H.G(5));\nstatic class H {\n    public static int G<T>(T x) where T : unmanaged => K(x);\n    static int K<T>(T a) where T : unmanaged => Use(a);\n    static int Use<T>(T a) where T : unmanaged => 1;\n    static int Use(int a) => 2;\n}\n", "1\n"];
        yield return ["p21b_outer_T_vs_inner_T_same_name_distinct", "WriteLine(H.G(5, 6));\nstatic class H {\n    public static int G<T, U>(T x, U y) where T : unmanaged where U : unmanaged => Pick(x, y);\n    static int Pick<T, U>(T a, U b) where T : unmanaged where U : unmanaged => F([a], b);\n    static int F<A, B>(Span<A> s, B b) where A : unmanaged where B : unmanaged => 1;\n    static int F<A, B>(ReadOnlySpan<B> s, B b) where A : unmanaged where B : unmanaged => 2;\n}\n", "1\n"];
        yield return ["p51_constraint_elim_struct_vs_unconstrained", "var b = new Box();\nWriteLine(H.G(b));\nsealed class Box { }\nstatic class H {\n    public static int G<T>(T x) where T : class => F(x, 1);\n    static int F<U>(U x, int y) where U : struct => 1;\n    static int F<U>(U x, long y) => 2;\n}\n", "2\n"];
        yield return ["p52_constraint_elim_struct_not_unmanaged", "WriteLine(H.G(5));\nstatic class H {\n    public static int G<T>(T x) where T : struct => F(x, 1);\n    static int F<U>(U x, int y) where U : unmanaged => 1;\n    static int F<U>(U x, long y) where U : struct => 2;\n}\n", "2\n"];
        yield return ["p53_constraint_unmanaged_satisfies_struct", "WriteLine(H.G(5));\nstatic class H {\n    public static int G<T>(T x) where T : unmanaged => F(x);\n    static int F<U>(U x) where U : struct => 1;\n}\n", "1\n"];
        yield return ["refview", "WriteLine(H.G(0));\nstatic class H { static int F<U>(U u) => 11; static int F(ReadOnlySpan<int> u) => 22; public static int G<T>(T a) { Span<int> s = [1]; return F(s); } }\n", "22\n"];
        yield return ["r01_span_anti_constraint", "using System;\nusing Vibranium;\nusing static Vibranium.Prelude;\nclass P {\n    static int F<U>(U x) => 1;\n    static int F(ReadOnlySpan<int> x) => 2;\n    static void Main() {\n        var v = new Vec<int>(); v.Push(1);\n        Span<int> s = v.AsSpan();\n        WriteLine(F(s));\n    }\n}\n", "2\n"];
        yield return ["r26b_span_anti_constraint_generic_body", "using System;\nusing Vibranium;\nusing static Vibranium.Prelude;\nclass P {\n    static int F<U>(U x) => 1;\n    static int F<U>(ReadOnlySpan<U> x) where U : unmanaged => 2;\n    static int G<T>(Span<T> s) where T : unmanaged => F(s);\n    static void Main() {\n        var v = new Vec<int>(); v.Push(1);\n        WriteLine(G(v.AsSpan()));\n    }\n}\n", "2\n"];
        yield return ["r47b_ref_struct_overload", "using System;\nusing Vibranium;\nusing static Vibranium.Prelude;\nclass P {\n    static int F<U>(U x, int y) => 1;\n    static int F<U>(ReadOnlySpan<U> x, long y) where U : unmanaged => 2;\n    static void Main() {\n        var v = new Vec<int>(); v.Push(1);\n        Span<int> s = v.AsSpan();\n        WriteLine(F(s, 1));\n    }\n}\n", "2\n"];
        yield return ["ctrl_prelude_move_view", "WriteLine(H.G(0));\nstatic class H {\n    public static int G<T>(T unused) {\n        Span<int> a = [7, 8];\n        Span<int> b = Prelude.Move(a);\n        Span<int> c = Move<Span<int>>(b);\n        return c[0] + c[1];\n    }\n}\n", "15\n"];
        yield return ["q31_local_func_calls_enclosing_private_static", "WriteLine(H.G(4));\nstatic class H {\n    static int F(int a) => 1;\n    public static int G(int x) {\n        static int M(int y) => F(y) + 5;\n        return M(x);\n    }\n}\n", "6\n"];
        yield return ["q32_local_func_in_generic_calls_enclosing_private_static", "WriteLine(H.G(4L));\nstatic class H {\n    static int F(int a) => 1;\n    public static int G<T>(T x) where T : unmanaged {\n        static int M(int y) => F(y) + 5;\n        return M(1);\n    }\n}\n", "6\n"];
        yield return ["q35_local_func_calls_enclosing_public_static", "WriteLine(H.G(4));\nstatic class H {\n    public static int F(int a) => 1;\n    public static int G(int x) {\n        static int M(int y) => F(y) + 5;\n        return M(x);\n    }\n}\n", "6\n"];
        yield return ["n04_local_func_qualified_private_const_and_prop", "WriteLine(H.G());\nstatic class H {\n    const int K = 3;\n    static int Cnt => 4;\n    public static int G() { static int L() => H.K + H.Cnt; return L(); }\n}\n", "7\n"];
        yield return ["n07_local_func_calls_private_countable_via_method", "WriteLine(H.G(new W(70)));\nstruct W { private int _n; public W(int n) { _n = n; } private int Count => 11; private int this[int i] => i; public int Self() => this[^1]; }\nstatic class H { public static int G(W w) { static int L(W x) => x.Self(); return L(w); } }\n", "10\n"];
        yield return ["x01_closed_T_length_toplevel", "var w = new W<int>(70);\nWriteLine(w[^1]);\nstruct W<T> where T : unmanaged { private T _n; public W(T n) { _n = n; } public T Length => _n; public int Count => 11; public int this[int i] => i; }\n", "10\n"];
        yield return ["x02_closed_T_length_in_generic_body", "WriteLine(H.G(5L));\nstatic class H { public static int G<T>(T unused) where T : unmanaged { var w = new W<int>(70); return w[^1]; } }\nstruct W<T> where T : unmanaged { private T _n; public W(T n) { _n = n; } public T Length => _n; public int Count => 11; public int this[int i] => i; }\n", "10\n"];
        yield return ["x03_closed_slice_T_int_toplevel", "var v = new V<int>(70);\nWriteLine(v[1..4]);\nstruct V<T> where T : unmanaged { private T _n; public V(T x) { _n = x; } public int Length => 12; public int Slice(T a, int len) => 81; public int Slice(int a, int len) => 72; }\n", "72\n"];
        yield return ["x15_slice_first_declared_wins", "var v = new V(70);\nWriteLine(v[1..4]);\nWriteLine(H.G(new V(1), 2L));\nstruct V { private int _n; public V(int x) { _n = x; } public int Length => 12; public int Slice(long a, int len) => 81; public int Slice(int a, int len) => 72; public int Slice(int a, long len) => 63; }\nstatic class H { public static int G<T>(V v, T d) => v[2..5]; }\n", "72\n72\n"];
        yield return ["x17_open_T_length_generic_body", "WriteLine(H.Last(new W<int>(70)));\nWriteLine(H.Cut(new W<int>(70)));\nstruct W<T> where T : unmanaged {\n    private T _n; public W(T n) { _n = n; }\n    public T Length => _n; public int Count => 11;\n    public int this[int i] => i;\n    public int Slice(T a, int len) => 81;\n    public int Slice(int a, int len) => a * 100 + len;\n}\nstatic class H {\n    public static int Last<T>(W<T> w) where T : unmanaged => w[^1];\n    public static int Cut<T>(W<T> w) where T : unmanaged => w[1..4];\n}\n", "10\n103\n"];
        yield return ["n01_alias_myint_control", "using MyInt = int;\nvar w = new W<int>(70);\nWriteLine(w[^1]);\nWriteLine(w[1..4]);\nstruct W<T> where T : unmanaged { private T _n; public W(T n) { _n = n; } public MyInt Length => 12; public MyInt this[MyInt i] => i; public MyInt Slice(MyInt a, MyInt len) => a * 100 + len; }\n", "11\n103\n"];
        yield return ["n02_alias_named_T_shadows_alias", "using T = int;\nvar w = new W<int>(70);\nWriteLine(w[^1]);\nstruct W<T> where T : unmanaged { private T _n; public W(T n) { _n = n; } public T Length => _n; public int Count => 11; public int this[int i] => i; }\n", "10\n"];
        yield return ["n06_slice_returns_T_ok", "var v = new V<long>(70L);\nWriteLine(v[1..4]);\nstruct V<T> where T : unmanaged { private T _n; public V(T x) { _n = x; } public int Length => 12; public T Slice(int a, int len) => _n; }\n", "70\n"];
        yield return ["guardvalue", "Option<int> o = Some(3); WriteLine(H.G(o)); static class H { public static int G<T>(T x) { if(x.IsNone(out var y)) return 71; return 82; } } static class Ex { public static bool IsNone<T>(this T x, out int value) { value=71; return true; } }\n", "71\n"];
        yield return ["closedguard", "Option<int> o = Some(3); WriteLine(H.G(o)); static class H { public static int G<T>(T x) { if(x.IsNone(out var y)) return y; return 82; } } static class Ex { public static bool IsNone<T>(this T x, out int value) { value=71; return true; } }\n", "71\n"];
        yield return ["guardtwice", "WriteLine(H.G(2)); struct S { public bool IsNone(out int value) { value=71; return true; } } static class H { static S Get<T>(T x) { WriteLine(19); return new S(); } public static int G<T>(T x) where T : unmanaged { if(Get(x).IsNone(out var y)) return y; return 72; } }\n", "19\n71\n"];
        yield return ["r06_isnone_ext_in_generic", "using Vibranium;\nusing static Vibranium.Prelude;\nstatic class Ext {\n    public static bool IsNone<T>(this Option<T> o, out int x) { x = 42; return true; }\n}\nclass P {\n    static int G<T>(Option<T> o) {\n        if (o.IsNone(out int x)) return x;\n        return 0;\n    }\n    static void Main() {\n        Option<int> o = Some(5);\n        WriteLine(G(o));\n    }\n}\n", "42\n"];
        yield return ["r07_isnone_non_out_ext", "using Vibranium;\nusing static Vibranium.Prelude;\nstatic class Ext {\n    public static int IsNone<T>(this Option<T> o, int k) => k + 1;\n}\nclass P {\n    static int G<T>(Option<T> o) => o.IsNone(9);\n    static void Main() {\n        Option<int> o = Some(5);\n        WriteLine(G(o));\n    }\n}\n", "10\n"];
        yield return ["r08_iserr_ext_in_generic", "using Vibranium;\nusing static Vibranium.Prelude;\nstatic class Ext {\n    public static bool IsErr<T, E>(this Result<T, E> r, out int ok, out Err<int> err) {\n        ok = 77; err = Err(0); return true;\n    }\n}\nclass P {\n    static int G<T>(Result<T, int> r) {\n        if (r.IsErr(out int ok, out Err<int> err)) return ok;\n        return 0;\n    }\n    static void Main() {\n        Result<int, int> r = Ok(5);\n        WriteLine(G(r));\n    }\n}\n", "77\n"];
        yield return ["ctrl_real_isnone_iserr_in_generic", "Option<int> o1 = Some(5);\nOption<int> o2 = None;\nResult<int, int> r1 = Ok(9);\nResult<int, int> r2 = Err(4);\nWriteLine(H.G(o1, r1) * 100 + H.G(o2, r2));\nstatic class H {\n    public static int G<T>(Option<T> o, Result<T, int> r) where T : unmanaged {\n        int a;\n        if (o.IsNone(out var v)) a = 1; else a = 2;\n        int b;\n        if (r.IsErr(out var ok, out var err)) b = err.Error; else b = 3;\n        return a * 10 + b;\n    }\n}\n", "2314\n"];
        yield return ["ctrl_real_isnone_recv_decl", "WriteLine(H.G(5));\nstatic class H {\n    static Option<U> Pick<U>(U x, out int tag) where U : unmanaged { tag = 30; return Some(x); }\n    public static int G<T>(T x) where T : unmanaged {\n        if (Pick(x, out var tag).IsNone(out var v)) return tag;\n        return tag + 1;\n    }\n}\n", "31\n"];
        yield return ["ctrl_real_iserr_recv_decl", "WriteLine(H.G(5));\nstatic class H {\n    static Result<U, int> Pick<U>(U x, out int tag) where U : unmanaged { tag = 30; return Err(7); }\n    public static int G<T>(T x) where T : unmanaged {\n        if (Pick(x, out var tag).IsErr(out var ok, out var err)) return tag + err.Error;\n        return 0;\n    }\n}\n", "37\n"];
        yield return ["fromend", "WriteLine(H.G(70)); static class H { public static int G<T>(T x) where T : unmanaged { var v = new V<T>(x); return v[^1]; } } struct V<T> where T : unmanaged { private T _n; public V(T x) { _n=x; } public T Length => _n; public int Count => 11; public int this[int i] => i; }\n", "10\n"];
        yield return ["rangeslice", "WriteLine(H.G(70)); static class H { public static int G<T>(T x) where T : unmanaged { var v = new V<T>(x); return v[1..4]; } } struct V<T> where T : unmanaged { private T _n; public V(T x) { _n=x; } public int Length => 12; public int Slice(T a,int len) => 81; public int Slice(int a,int len) => 72; }\n", "72\n"];
        yield return ["ctrl_fromend_set_compound", "var v = new V<int>(70);\nWriteLine(v.Go());\nstruct V<T> where T : unmanaged {\n    private T _n;\n    private int _slot;\n    public V(T x) { _n = x; _slot = 5; }\n    public T Length => _n;\n    public int Count => 10;\n    public int this[int i] { get => i + _slot; [Mut] set { _slot = i + value; } }\n    [Mut] public int Go() { this[^2] = 3; this[^1] += 4; return _slot; }\n}\n", "33\n"];
        yield return ["ctrl_rangeslice_forms_once", "WriteLine(H.G(70));\nstatic class H {\n    static int Next(ref int n, int v) { n += 1; return v; }\n    public static int G<T>(T x) where T : unmanaged {\n        var v = new V<T>(x);\n        int calls = 0;\n        int a = v[..Next(ref calls, 3)];\n        int b = v[Next(ref calls, 2)..];\n        int c = v[^Next(ref calls, 4)..^Next(ref calls, 1)];\n        return a + b + c + calls * 1000;\n    }\n}\nstruct V<T> where T : unmanaged {\n    private T _n;\n    public V(T x) { _n = x; }\n    public int Length => 12;\n    public int Slice(T a, int len) => 81;\n    public int Slice(int a, int len) => a * 10 + len;\n}\n", "4116\n"];
        yield return ["asutf8", "WriteLine(N.H.G(0));\nnamespace N { static class H { public static int G<T>(T x) => \"hi\".AsUtf8(); }\nstatic class Ext { public static int AsUtf8(this string text) => 71; } }\n", "71\n"];
        yield return ["asmut", "WriteLine(N.H.G(0)); namespace N { static class H { public static int G<T>(T x) { Option<int> o = Some(5); return o.AsMut(); } } static class Ext { public static int AsMut(this in Option<int> v) => 71; } }\n", "71\n"];
        yield return ["take", "WriteLine(H.G(2)); static class H { public static int G<T>(T a) where T : unmanaged { Option<T> o = Some(a); Option<T> b = o.Take<T>(); return b.IsSome ? 17 : 98; } }\n", "17\n"];
        yield return ["sentinel", "WriteLine(H.G(4)); static class H { public static int G<T>(T x) { ReadOnlySpan<byte> s = \"ABC\".AsUtf8(); return s.Length; } }\n", "3\n"];
        yield return ["syntie", "using Other;\nWriteLine(H.G(4)); static class H { public static int G<T>(T x) { Option<int> o = Some(1); return o.Take(); } } namespace Other { public static class E { public static int Take(this ref Option<int> o) => 72; } }\n", "72\n"];
        yield return ["syngen", "using Other;\nWriteLine(H.G(4)); static class H { public static int G<T>(T x) { Option<int> o = Some(1); var t = o.Take(); return t.Unwrap(); } } namespace Other { public static class E { public static int Take<U>(this U u) => 72; } }\n", "1\n"];
        yield return ["syntakenested", "using Other;\nWriteLine(H.G(4)); static class H { public static int G<T>(T x) where T : unmanaged { Option<T> a = Some(x); Option<Option<T>> o = Some(a); return o.Take(); } } namespace Other { public static class E { public static int Take<U>(this ref Option<Option<U>> o) where U : unmanaged => 72; } }\n", "72\n"];
        yield return ["r09_unwrapmut_generic_ext", "using Vibranium;\nusing static Vibranium.Prelude;\nstatic class Ext {\n    public static int UnwrapMut<T, U>(this Option<T> o) => 99;\n}\nclass P {\n    static int G<T>(Option<T> o) => o.UnwrapMut<T, int>();\n    static void Main() {\n        Option<int> o = Some(5);\n        WriteLine(G(o));\n    }\n}\n", "99\n"];
        yield return ["r35b_span_lines_ext_in_generic_ro", "using System;\nusing Vibranium;\nusing static Vibranium.Prelude;\nstatic class Ext {\n    public static int Lines<U>(this ReadOnlySpan<U> s) where U : unmanaged => 99;\n}\nclass P {\n    static int G<T>(ReadOnlySpan<T> s) where T : unmanaged => s.Lines();\n    static void Main() {\n        var v = new Vec<byte>(); v.Push(65);\n        WriteLine(G(v.AsReadOnlySpan()));\n    }\n}\n", "99\n"];
        yield return ["r44_str_asutf8_ext_in_generic", "using Vibranium;\nusing static Vibranium.Prelude;\nstatic class Ext {\n    public static int AsUtf8<T>(this T x) => 88;\n}\nclass P {\n    static int G<T>(T x) => x.AsUtf8();\n    static void Main() => WriteLine(G(\"hi\"));\n}\n", "88\n"];
        yield return ["ioflat", "H.G(2); static class H { public static void G<T>(T unused) { Io.WriteLine([65,66]); } }\n", "AB\n"];
        yield return ["p24_vec_int_push_open_T_vs_ext", "WriteLine(Q.G(9));\nstatic class Ext {\n    public static int Push<U>(this ref Vec<int> v, U x) where U : unmanaged => 42;\n}\nstatic class Q {\n    public static int G<T>(T x) where T : unmanaged {\n        Vec<int> v = [1, 2];\n        return v.Push(x);\n    }\n}\n", "42\n"];
        yield return ["p67_option_int_unwrapor_open_T_vs_ext", "WriteLine(Q.G(9));\nstatic class Ext {\n    public static int UnwrapOr<U>(this Option<int> o, U x) where U : unmanaged => 77;\n}\nstatic class Q {\n    public static int G<T>(T x) where T : unmanaged {\n        Option<int> o = Some(1);\n        return o.UnwrapOr(x);\n    }\n}\n", "77\n"];
        yield return ["p68_result_int_unwrapor_open_T_vs_ext", "WriteLine(Q.G(9));\nstatic class Ext {\n    public static int UnwrapOr<U>(this Result<int, int> r, U x) where U : unmanaged => 77;\n}\nstatic class Q {\n    public static int G<T>(T x) where T : unmanaged {\n        Result<int, int> r = Ok(1);\n        return r.UnwrapOr(x);\n    }\n}\n", "77\n"];
        yield return ["q05_span_T_slice_with_T_vs_ext", "Span<int> s = [10, 20, 30];\nWriteLine(Q.G(s, 1));\nstatic class Ext {\n    public static Span<U> Slice<U>(this Span<U> s, U x) where U : unmanaged => s.Slice(0, 1);\n}\nstatic class Q {\n    public static T G<T>(Span<T> s, T x) where T : unmanaged => s.Slice(x)[0];\n}\n", "10\n"];
        yield return ["resize", "WriteLine(H.G(6)); static class H { static int N(int n,out int b) { b=72; return n; } public static int G<T>(T unused) { var v = new Vec<int>(); v.Resize(N(1,out var y),y); return v[0]; } }\n", "72\n"];
        yield return ["r51_vec_resize_out_var_arg0_to_arg1", "using Vibranium;\nusing static Vibranium.Prelude;\nclass P {\n    static int GetLen(out int k) { k = 2; return 1; }\n    static int G<T>(Vec<T> v, T x) where T : unmanaged {\n        v.Resize(GetLen(out var k), x);\n        return k + v.Count;\n    }\n    static void Main() {\n        var v = new Vec<int>();\n        WriteLine(G(v, 5));\n    }\n}\n", "3\n"];
        yield return ["r52_vec_slice_out_var_arg0_to_arg1", "using Vibranium;\nusing static Vibranium.Prelude;\nclass P {\n    static int GetStart(out int len) { len = 1; return 0; }\n    static int G<T>(Vec<T> v) where T : unmanaged {\n        return v.Slice(GetStart(out var len), len).Length;\n    }\n    static void Main() {\n        var v = new Vec<int>(); v.Push(5); v.Push(6);\n        WriteLine(G(v));\n    }\n}\n", "1\n"];
        yield return ["ctrl_asref_same_tier_vs_generic_u", "WriteLine(Vibranium.H.G(4));\nnamespace Vibranium {\n    public static class H {\n        public static int G<T>(T x) {\n            Option<int> o = Some(1);\n            var r = o.AsRef();\n            return r is Some<int>(var v) ? v : 0;\n        }\n    }\n    public static class E { public static int AsRef<U>(this U u) => 72; }\n}\n", "1\n"];
        yield return ["ctrl_asref_same_tier_concrete_wins", "WriteLine(Vibranium.H.G(4));\nnamespace Vibranium {\n    public static class H {\n        public static int G<T>(T x) {\n            Option<int> o = Some(1);\n            return o.AsRef();\n        }\n    }\n    public static class E { public static int AsRef(this in Option<int> o) => 72; }\n}\n", "72\n"];
        yield return ["ctrl_intrinsic_fail_rollback_ext", "WriteLine(H.G(5));\nstatic class E {\n    public static int Resize(this Vec<int> v, int len, string s) => s.AsUtf8().Length + len;\n}\nstatic class H {\n    static int Make(out int a) { a = 99; return 2; }\n    static string Wrap(int n) => n > 0 ? \"hi\" : \"no\";\n    public static int G<T>(T x) {\n        Vec<int> v = [1];\n        return v.Resize(Make(out var a), Wrap(a)) + a;\n    }\n}\n", "103\n"];
        yield return ["p23_span_T_slice_intrinsic", "Span<int> s = [10, 20, 30];\nWriteLine(Q.G(s));\nstatic class Q {\n    public static T G<T>(Span<T> s) where T : unmanaged => s.Slice(1)[0];\n}\n", "20\n"];
        yield return ["r19_vec_extend_ext_in_generic", "using Vibranium;\nusing static Vibranium.Prelude;\nstatic class Ext {\n    public static int Extend<U>(this Vec<U> v, U x) where U : unmanaged => 77;\n}\nclass P {\n    static int G<T>(Vec<T> v, T x) where T : unmanaged => v.Extend(x);\n    static void Main() {\n        var v = new Vec<int>();\n        WriteLine(G(v, 5));\n    }\n}\n", "77\n"];
        yield return ["r42_option_expect_ext_in_generic", "using Vibranium;\nusing static Vibranium.Prelude;\nstatic class Ext {\n    public static int Expect<T>(this Option<T> o, T x) => 55;\n}\nclass P {\n    static int G<T>(Option<T> o, T x) => o.Expect(x);\n    static void Main() {\n        Option<string> o = Some(\"hi\");\n        WriteLine(G(o, \"msg\"));\n    }\n}\n", "55\n"];
        yield return ["r43_result_expect_ext_in_generic", "using Vibranium;\nusing static Vibranium.Prelude;\nstatic class Ext {\n    public static int Expect<T, E>(this Result<T, E> r, T x) => 66;\n}\nclass P {\n    static int G<T>(Result<T, int> r, T x) => r.Expect(x);\n    static void Main() {\n        Result<string, int> r = Ok(\"hi\");\n        WriteLine(G(r, \"msg\"));\n    }\n}\n", "66\n"];
        yield return ["r45_vec_resize_ext_in_generic", "using Vibranium;\nusing static Vibranium.Prelude;\nstatic class Ext {\n    public static int Resize<T>(this Vec<T> v, T a, T b) where T : unmanaged => 44;\n}\nclass P {\n    static int G<T>(Vec<T> v, T x) where T : unmanaged => v.Resize(x, x);\n    static void Main() {\n        var v = new Vec<int>();\n        WriteLine(G(v, 1));\n    }\n}\n", "44\n"];
        yield return ["p64_ext_direct_not_app_falls_to_import_same_ns", "WriteLine(App.Q.G(5));\npublic struct B { }\nnamespace Far { public static class Ext { public static int F<U>(this B b, U x) where U : unmanaged => 17; } }\nnamespace App {\n    using Far;\n    public static class Near { public static int F(this B b, int x) => 42; }\n    public static class Q { public static int G<T>(T x) where T : unmanaged { var b = new B(); return b.F(x); } }\n}\n", "17\n"];
        yield return ["p65_ext_direct_app_hides_import_same_ns", "WriteLine(App.Q.G(5));\npublic struct B { }\nnamespace Far { public static class Ext { public static int F(this B b, int x) => 17; } }\nnamespace App {\n    using Far;\n    public static class Near { public static int F(this B b, int x) => 42; }\n    public static class Q { public static int G<T>(T x) where T : unmanaged { var b = new B(); return b.F(5); } }\n}\n", "42\n"];
        yield return ["p66_ext_direct_worse_hides_import_better_same_ns", "WriteLine(App.Q.G(5));\npublic struct B { }\nnamespace Far { public static class Ext { public static int F(this B b, int x) => 17; } }\nnamespace App {\n    using Far;\n    public static class Near { public static int F(this B b, long x) => 42; }\n    public static class Q { public static int G<T>(T x) where T : unmanaged { var b = new B(); return b.F(5); } }\n}\n", "42\n"];
        yield return ["enclosing", "using static Other;\nWriteLine(H.G(6));\nstatic class Other { public static int F<U>(U a) => 72; }\nstatic class H { static int F(int a) => 11; public static int G<T>(T a) => F<T>(a); }\n", "72\n"];
        yield return ["r29_enclosing_type_arity_mismatch", "using Vibranium;\nusing static Vibranium.Prelude;\nnamespace N {\n    using static OuterExt;\n    static class OuterExt { public static int F<T>(T x) => 2; }\n    class P {\n        static int F<T, U>(T x, U y) => 1;\n        static void Main() => WriteLine(F<int>(1));\n    }\n}\n", "2\n"];
        yield return ["r30_using_static_prelude_arity1", "using Vibranium;\nnamespace Outer {\n    using static Helper;\n    static class Helper {\n        public static int WriteLine<T>(T x) => 88;\n    }\n    namespace Inner {\n        using static Vibranium.Prelude;\n        class P {\n            static void Main() {\n                int r = WriteLine<int>(1);\n                Vibranium.Prelude.WriteLine(r);\n            }\n        }\n    }\n}\n", "88\n"];
        yield return ["p62_using_static_same_tier_open_T", "using static NearSpace.N;\nusing static FarSpace.F;\nWriteLine(Q.G(5));\nnamespace NearSpace { public static class N { public static int Pick(int x) => 42; } }\nnamespace FarSpace { public static class F { public static int Pick<U>(U x) where U : unmanaged => 72; } }\nstatic class Q { public static int G<T>(T x) where T : unmanaged => Pick(x); }\n", "72\n"];
        yield return ["u01_using_static_arity_diff", "WriteLine(Home.Inner.Q.G(5));\nnamespace Far { public static class F { public static int M<U>(U x) where U : unmanaged => 72; } }\nnamespace Near { public static class N { public static int M(int x) => 42; } }\nnamespace Home {\n    using static Far.F;\n    namespace Inner {\n        using static Near.N;\n        public static class Q { public static int G<T>(T x) where T : unmanaged => M<T>(x); }\n    }\n}\n", "72\n"];
        yield return ["u03_using_static_same_tier_two_classes", "WriteLine(Home.Q.G(5));\nnamespace A { public static class X { public static int M(int x) => 42; } }\nnamespace B { public static class Y { public static int M<U>(U x) where U : unmanaged => 72; } }\nnamespace Home {\n    using static A.X;\n    using static B.Y;\n    public static class Q { public static int G<T>(T x) where T : unmanaged => M(x); }\n}\n", "72\n"];
        yield return ["ownstatic", "WriteLine(H<int>.G(4)); static class H<T> { static int F(T a) => 72; public static int G(T a) => F(a); }\n", "72\n"];
        yield return ["r04_static_enclosing_generic", "using Vibranium;\nusing static Vibranium.Prelude;\nclass Box<T> {\n    static int Helper(T x) => 1;\n    public int Run(T x) => Helper(x);\n}\nclass P {\n    static void Main() {\n        var b = new Box<int>();\n        WriteLine(b.Run(5));\n    }\n}\n", "1\n"];
        yield return ["p25_nearer_concrete_ext_vs_far_generic_ext", "using Foreign;\nWriteLine(Q.Go(5));\nstatic class Q { public static int Go<T>(T x) where T : unmanaged { var b = new B(); return b.F(x); } }\npublic struct B { public int F(int x) => 82; }\nstatic class Near { public static int F(this B b, int x) => 17; }\nnamespace Foreign { public static class Far { public static int F<U>(this B b, U x) where U : unmanaged => 27; } }\n", "27\n"];
        yield return ["p26_nearer_ext_only_closed_arg", "WriteLine(Home.Inner.Q.G(5));\npublic struct Box {}\nnamespace NearSpace { public static class N { public static int Pick(this Box b, int x) => 42; } }\nnamespace FarSpace { public static class F { public static int Pick<U>(this Box b, U x) => 72; } }\nnamespace Home {\n    using FarSpace;\n    namespace Inner {\n        using NearSpace;\n        public static class Q { public static int G<T>(T unused) { var b = new Box(); return b.Pick(3); } }\n    }\n}\n", "42\n"];
        yield return ["r28_using_static_arity1_vs_arity2", "using Vibranium;\nusing static Vibranium.Prelude;\nnamespace Outer {\n    using static B;\n    static class B { public static int F<T>(T x) => 2; }\n    namespace Inner {\n        using static A;\n        static class A { public static int F<T, U>(T x, U y) => 1; }\n        class P {\n            static void Main() => WriteLine(F<int>(1));\n        }\n    }\n}\n", "2\n"];
        yield return ["r33_ext_same_ns_using_vs_using_static", "using Vibranium;\nusing static Vibranium.Prelude;\nnamespace A {\n    public static class ExtA {\n        public static int F(this int x, int y) => 1;\n    }\n}\nnamespace B {\n    public static class ExtB {\n        public static int F(this int x, long y) => 2;\n    }\n}\nnamespace Use {\n    using A;\n    using static B.ExtB;\n    class P {\n        static void Main() => WriteLine(5.F(1));\n    }\n}\n", "1\n"];
        yield return ["r34_ext_same_ns_direct_vs_using_static", "using Vibranium;\nusing static Vibranium.Prelude;\nnamespace A {\n    public static class ExtA {\n        public static int F(this int x, int y) => 1;\n    }\n}\nnamespace Use {\n    using static A.ExtA;\n    public static class ExtDirect {\n        public static int F(this int x, long y) => 2;\n    }\n    class P {\n        static void Main() => WriteLine(5.F(1));\n    }\n}\n", "2\n"];
        yield return ["r41_using_static_generic_type_in_generic_body", "using Vibranium;\nusing static Vibranium.Prelude;\nnamespace N {\n    using static Holder<int>;\n    static class Holder<T> {\n        public static int F(T x) => 1;\n    }\n    class P {\n        static int G<U>(U x) => F(1);\n        static void Main() => WriteLine(G(5));\n    }\n}\n", "1\n"];
        yield return ["p46_recursive_generic_method", "WriteLine(H.G(5, 3));\nstatic class H {\n    public static int G<T>(T x, int n) where T : unmanaged => n <= 0 ? 1 : 1 + G(x, n - 1);\n}\n", "4\n"];
        yield return ["p32_prelude_move_open_T_vs_user", "using static X;\nWriteLine(H.G(5));\nstatic class H { public static int G<T>(T x) where T : unmanaged { T y = Move(x); return 1; } }\nstatic class X { public static int Move(in int v) { Prelude.WriteLine(-3); return v; } }\n", "1\n"];
        yield return ["p01_basic_T_vs_int", "WriteLine(H.G(5));\nstatic class H {\n    public static int G<T>(T x) where T : unmanaged => F(x);\n    static int F<U>(U a) where U : unmanaged => 1;\n    static int F(int a) => 2;\n}\n", "1\n"];
        yield return ["p02_owner_T_vs_int", "WriteLine(new P<int>(5).Call());\nstruct P<T> where T : unmanaged {\n    T v;\n    public P(T x) { v = x; }\n    public int Call() => F(v);\n    public int F(T a) => 1;\n    public int F(int a) => 2;\n}\n", "1\n"];
        yield return ["p03_two_owner_tp_coll", "WriteLine(new P<int, int>().Go(5));\nstruct P<T, S> where T : unmanaged where S : unmanaged {\n    public int F(Span<T> s) => 1;\n    public int F(ReadOnlySpan<S> s) => 2;\n    public int Go(T x) => F([x]);\n}\n", "1\n"];
        yield return ["p04_span_T_vs_rospan_T", "WriteLine(H.G(5));\nstatic class H {\n    public static int G<T>(T x) where T : unmanaged => F([x]);\n    static int F<U>(Span<U> s) where U : unmanaged => 1;\n    static int F<U>(ReadOnlySpan<U> s) where U : unmanaged => 2;\n}\n", "2\n"];
        yield return ["p05_span_T_vs_rospan_int", "WriteLine(H.G(5));\nstatic class H {\n    public static int G<T>(T x) where T : unmanaged => F([x]);\n    static int F<U>(Span<U> s) where U : unmanaged => 1;\n    static int F(ReadOnlySpan<int> s) => 2;\n}\n", "1\n"];
        yield return ["p08_in_ref_out_T", "int a = 5;\nWriteLine(H.G(5, ref a));\nstatic class H {\n    public static int G<T>(T x, ref T r) where T : unmanaged {\n        int s1 = F(x);\n        int s2 = R(ref r);\n        int s3 = O(x, out var y);\n        return s1 * 100 + s2 * 10 + s3;\n    }\n    static int F<U>(U a) where U : unmanaged => 1;\n    static int F(in int a) => 2;\n    static int R<U>(ref U a) where U : unmanaged => 1;\n    static int R(ref int a) => 2;\n    static int O<U>(U a, out U b) where U : unmanaged { b = a; return 1; }\n    static int O(int a, out long b) { b = a; return 2; }\n}\n", "111\n"];
        yield return ["p48_more_specific_open_T_vs_U", "WriteLine(H.G(5));\nstatic class H {\n    public static int G<T>(T x) where T : unmanaged => F(Some(x));\n    static int F<U>(U a) where U : unmanaged => 1;\n    static int F<U>(Some<U> a) where U : unmanaged => 2;\n}\n", "2\n"];
        yield return ["p80_owner_T_beats_method_U", "WriteLine(new P<int>().Go(5));\nstruct P<T> where T : unmanaged {\n    public int F(T a) => 1;\n    public int F<U>(U a) where U : unmanaged => 2;\n    public int Go(T x) => F(x);\n}\n", "1\n"];
        yield return ["p59_generic_field_init_overload", "var b = new Box<int>(5);\nWriteLine(b.Tag);\nstruct Box<T> where T : unmanaged {\n    public int Tag;\n    public Box(T x) { Tag = H.F(x); }\n}\nstatic class H {\n    public static int F<U>(U a) where U : unmanaged => 1;\n    public static int F(int a) => 2;\n}\n", "1\n"];
        yield return ["p60_generic_primary_ctor_field_init", "var b = new Box<int>(5);\nWriteLine(b.Tag);\nsealed class Box<T>(T x) where T : unmanaged {\n    public int Tag = H.F(x);\n}\nstatic class H {\n    public static int F<U>(U a) where U : unmanaged => 1;\n    public static int F(int a) => 2;\n}\n", "1\n"];
        yield return ["p69_cross_generic_type_substitution", "WriteLine(new P<int>().Go(5));\nstruct Q<U> where U : unmanaged {\n    public int F(U a) => 1;\n    public int F(int a) => 2;\n}\nstruct P<T> where T : unmanaged {\n    public int Go(T x) { var q = new Q<T>(); return q.F(x); }\n}\n", "1\n"];
        yield return ["p70_ref_return_open_T_ext", "WriteLine(Q.Go(5));\npublic static class Q {\n    public static int Go<T>(T x) {\n        var b = new B();\n        int z = 7;\n        ref int r = ref b.At(x, ref z);\n        r = 13;\n        return z;\n    }\n}\npublic struct B {\n    [return: LifetimeOf(\"slot\")]\n    public ref int At(int x, ref int slot) { WriteLine(82); return ref slot; }\n}\npublic static class E {\n    [return: LifetimeOf(\"slot\")]\n    public static ref int At<U>(this B b, U x, ref int slot) { WriteLine(17); return ref slot; }\n}\n", "17\n13\n"];
        yield return ["p72_explicit_type_args_in_generic_body", "WriteLine(H.G(5));\nstatic class H {\n    public static int G<T>(T x) where T : unmanaged => F<T>(x) * 10 + F<T>([x]);\n    static int F<U>(U a) where U : unmanaged => 1;\n    static int F<U>(Span<U> s) where U : unmanaged => 2;\n    static int F<U>(ReadOnlySpan<U> s) where U : unmanaged => 3;\n}\n", "13\n"];
        yield return ["p75_infer_span_T_and_rospan_T", "Span<int> s = [1, 2];\nWriteLine(H.G(s));\nstatic class H {\n    public static int G<T>(Span<T> s) where T : unmanaged {\n        ReadOnlySpan<T> r = s;\n        return F(s, r);\n    }\n    static int F<U>(ReadOnlySpan<U> a, ReadOnlySpan<U> b) where U : unmanaged => a.Length + b.Length;\n}\n", "4\n"];
        yield return ["r37_explicit_ta_with_open_t", "using Vibranium;\nusing static Vibranium.Prelude;\nclass P {\n    static int Pick(Option<int> x) => 1;\n    static int Pick<U>(Option<U> x) => 2;\n    static int G<T>(T x) => Pick<T>(Some(x));\n    static void Main() => WriteLine(G(5));\n}\n", "2\n"];
        yield return ["r46_nested_generic_wrap_unmanaged_ctor", "using Vibranium;\nusing static Vibranium.Prelude;\nstruct Wrap<T> { public T X; public Wrap(T x) { X = x; } }\nclass P {\n    static int F<U>(Wrap<U> w) where U : unmanaged => 1;\n    static int F(Wrap<string> w) => 2;\n    static void Main() => WriteLine(F(new Wrap<string>(\"hi\")));\n}\n", "2\n"];
        yield return ["ctrl_std_isolation", "var m = new StrMap<int>(4);\nm.Set(\"k\", 7);\nvar im = new IntMap<int>(4);\nim.Set(1, 3);\nWriteLine(m.Get(\"k\").Unwrap() + im.Get(1).Unwrap());\nstatic class AppExt {\n    public static int AsUtf8(this string s) => 999;\n    public static int Push<U>(this ref Vec<U> v, U x) where U : unmanaged => 999;\n}\n", "10\n"];
        yield return ["ctrl_vec_t_pluseq_t", "WriteLine(H.G(5));\nstatic class H {\n    public static int G<T>(T x) where T : unmanaged {\n        Vec<T> v = [x];\n        v += x;\n        return v.Count;\n    }\n}\n", "2\n"];
        yield return ["F48_alias_vibranium_ns_should_not_import_ext", "WriteLine(Outer.Inner.Q.G(1));\nnamespace Outer {\n    public static class UserExt {\n        public static Option<U> Take<U>(this ref Option<U> o) => None;\n    }\n    namespace Inner {\n        using V = Vibranium;\n        public static class Q {\n            public static int G<T>(T x) where T : unmanaged {\n                Option<T> o = Some(x);\n                Option<T> r = o.Take();\n                return r.IsSome ? 99 : 71;\n            }\n        }\n    }\n}\n", "71\n"];
        yield return ["F49_alias_optionext_type_should_not_import_ext", "WriteLine(Outer.Inner.Q.G(1));\nnamespace Outer {\n    public static class UserExt {\n        public static Option<U> Take<U>(this ref Option<U> o) => None;\n    }\n    namespace Inner {\n        using OE = Vibranium.OptionExtensions;\n        public static class Q {\n            public static int G<T>(T x) where T : unmanaged {\n                Option<T> o = Some(x);\n                Option<T> r = o.Take();\n                return r.IsSome ? 99 : 71;\n            }\n        }\n    }\n}\n", "71\n"];
        yield return ["F55_non_generic_alias_vibranium_wrong_out", "WriteLine(Outer.Inner.Q.G(1));\nnamespace Outer {\n    public static class UserExt {\n        public static Option<U> Take<U>(this ref Option<U> o) => None;\n    }\n    namespace Inner {\n        using V = Vibranium;\n        public static class Q {\n            public static int G(int x) {\n                Option<int> o = Some(x);\n                Option<int> r = o.Take();\n                return r.IsSome ? 99 : 71;\n            }\n        }\n    }\n}\n", "71\n"];
        yield return ["core_ext_alias_ns", "WriteLine(Outer.Inner.Q.G(0));\nnamespace Outer {\n    public static class UserExt {\n        public static int AsUtf8(this string s) => 71;\n    }\n    namespace Inner {\n        using V = Vibranium;\n        public static class Q {\n            public static int G<T>(T x) => \"hi\".AsUtf8();\n        }\n    }\n}\n", "71\n"];
        yield return ["core_ext_alias_type", "WriteLine(Outer.Inner.Q.G(0));\nnamespace Outer {\n    public static class UserExt {\n        public static int Take<U>(this ref Option<U> o) => 71;\n    }\n    namespace Inner {\n        using OE = Vibranium.OptionExtensions;\n        public static class Q {\n            public static int G<T>(T x) where T : unmanaged {\n                Option<T> o = Some(x);\n                return o.Take();\n            }\n        }\n    }\n}\n", "71\n"];
        yield return ["F17_3step_chained_outvar", "WriteLine(H.G(5));\nstatic class H {\n    static int A<U>(U x, out Option<U> o) where U : unmanaged { o = Some(x); return 1; }\n    static int A(int x, out int o) { o = x; return 9; }\n    static int B<U>(int k, Option<U> o, out Result<U, int> r) where U : unmanaged { r = Ok(o.Unwrap()); return k * 10 + 2; }\n    static int B(int k, Option<int> o, out int r) { r = 0; return 99; }\n    static int C<U>(int k, Result<U, int> r) where U : unmanaged => k * 10 + 3;\n    static int C(int k, Result<int, int> r) => 999;\n    public static int G<T>(T x) where T : unmanaged => C(B(A(x, out var o), o, out var r), r);\n}\n", "123\n"];
        yield return ["leak_a4_inferred_out", "WriteLine(H.G(5));\nstatic class H {\n    static int Mk(int x, out int y) { y = x; return 1; }\n    static int Take(int a, int b) => a + b;\n    public static int G<T>(T unused) => Take(Mk(5, out var y), y);\n}\n", "6\n"];
        yield return ["leak_a5_non_generic_out", "WriteLine(H.G());\nstatic class H {\n    static int Mk(int x, out int y) { y = x; return 1; }\n    static int Take(int a, int b) => a + b;\n    public static int G() => Take(Mk(5, out var y), y);\n}\n", "6\n"];
        yield return ["35_field_precedence", "WriteLine(H.Read(new W<int>(70), 5));\nstruct W<T> { public int Length; public W(int length) { Length = length; } public int Count => 11; public int this[int i] => i; }\nstatic class H { public static int Read<T>(W<T> w, T dummy) => w[^1]; }\n", "10\n"];
        yield return ["22_asan", "WriteLine(\"attributes #2 = { nounwind }\"); WriteLine(\") nounwind {\"); WriteLine(\"define ) #2 { ) noreturn cold nounwind {\");\n", "attributes #2 = { nounwind }\n) nounwind {\ndefine ) #2 { ) noreturn cold nounwind {\n"];
        yield return ["F52_driver_asan_ir_string_literals", "WriteLine(\") nounwind {\");\nWriteLine(\") #2 {\");\nWriteLine(\") noreturn cold nounwind {\");\nWriteLine(\"attributes #2 = { nounwind }\");\nWriteLine(\"define internal i32 @__vib_entry() #2 {\");\n", ") nounwind {\n) #2 {\n) noreturn cold nounwind {\nattributes #2 = { nounwind }\ndefine internal i32 @__vib_entry() #2 {\n"];
        yield return ["m14a_cast_bare_outvar", "WriteLine(H.G(5));\nstatic class H {\n    static bool Mk<U>(U x, out Some<U> y) where U : unmanaged { y = Some(x); return true; }\n    public static int G<T>(T x) where T : unmanaged {\n        Option<T> o = (Option<T>)(Mk(x, out var y) ? y : None);\n        return o.IsSome ? 72 : 0;\n    }\n}\n", "72\n"];
        yield return ["m14a_cast_bare_outindex", "WriteLine(H.G(4));\nstatic class H {\n    static int N(out Some<int> y) { y = Some(72); return 0; }\n    static bool Set(out int z) { z = 10; return true; }\n    public static int G<T>(T x) {\n        Span<int> a = [1];\n        Option<int> o = (Option<int>)(Set(out a[N(out var y)]) ? y : None);\n        return o.UnwrapOr(0);\n    }\n}\n", "72\n"];
        yield return ["m14a_cast_bare_outtry", "WriteLine(H.G(4));\nstatic class H {\n    static string S(out Some<int> z) { z = Some(72); return \"20\"; }\n    public static int G<T>(T x) {\n        Option<int> o = (Option<int>)(int.TryParse(S(out var y), out var parsed) ? y : None);\n        return o.UnwrapOr(0);\n    }\n}\n", "72\n"];
        yield return ["m14b_cast_cond_branchfacts", "WriteLine(H.G(5, true));\nstatic class H {\n    public static int G<T>(T x, bool c) where T : unmanaged {\n        Option<T> o = (Option<T>)(c ? Some(x) : None);\n        return o.IsSome ? 72 : 0;\n    }\n}\n", "72\n"];
        yield return ["g05_static_better_than_instance_control", "WriteLine(new C().Run());\nclass C { int F(long x) => 3; static int F(int x) => 9; public int Run() { static int L() => F(1); return L(); } }\n", "9\n"];
        yield return ["g07_nested_outer_mixed_overloads_static_ctx", "WriteLine(O.C.Run());\nclass O { int F(int x) => 3; static int F(long x) => 9; public class C { public static int Run() { static int L() => F(1); return L(); } } }\n", "9\n"];
        yield return ["g09_static_method_ctx_mixed_overloads_control", "WriteLine(C.Run());\nclass C { int F(int x) => 3; static int F(long x) => 9; public static int Run() { static int L() => F(1); return L(); } }\n", "9\n"];
        yield return ["g20_f30_valid_twin_static_only", "WriteLine(new C().Run());\nclass C { static int F(int x) => 3; static int F(long x) => 9; public int Run() { static int L() => F(1); return L(); } }\n", "3\n"];
        yield return ["g12_f30_no_local_function_static_method_direct_control", "WriteLine(C.Run());\nclass C { int F(int x) => 3; static int F(long x) => 9; public static int Run() => F(1); }\n", "9\n"];
        yield return ["g13_f30_instance_method_direct_control", "WriteLine(new C().Run());\nclass C { int F(int x) => 3; static int F(long x) => 9; public int Run() => F(1); }\n", "3\n"];
        yield return ["h03_refro_static_method_ctx_control", "WriteLine(C.Run());\nclass C { int _v = 3; ref readonly int F(int x, in int a) => ref _v; static ref readonly int F(long x, in int a) => ref a;\n  public static int Run() { int k = 9; static int L(in int k0) { ref readonly int r = ref F(1, in k0); return r; } return L(in k); } }\n", "9\n"];
        yield return ["h05_refro_static_wins_in_static_local_control", "var c = new C(); WriteLine(c.Run());\nclass C { int _v = 3; ref readonly int F(long x, in int a) => ref _v; static ref readonly int F(int x, in int a) => ref a;\n  public int Run() { int k = 9; static int L(in int k0) { ref readonly int r = ref F(1, in k0); return r; } return L(in k); } }\n", "9\n"];
        yield return ["h27_tie_instance_vs_static_in_static_method_control", "WriteLine(C.Run());\nclass C { int F(int x, long y) => 3; static int F(long x, int y) => 9; public static int Run() { static int L() => F(1, 1); return L(); } }\n", "9\n"];
        yield return ["h32_var_infer_in_static_local_in_static_method_control", "WriteLine(C.Run());\nclass C { int F(int x) => 3; static int F(long x) => 9; public static int Run() { static int L() { var r = F(1); return r; } return L(); } }\n", "9\n"];
        yield return ["h46_static_local_in_property_setter_static_wins_control", "var c = new C(); c.P = 4;\nclass C { int F(long x) => 3; static int F(int x) => 9; public int P { get => 0; set { static int L() => F(1); WriteLine(L() + value); } } }\n", "13\n"];
        yield return ["e16_local_func_private_pattern_members", "WriteLine(new W(70).Run());\nstruct W { private int _n; public W(int n) { _n = n; } private int Count => 11; private int this[int i] => i; private int Slice(int a, int len) => a * 100 + len;\n  public int Run() { static int L(W x) => x[^1] * 1000 + x[1..4]; return L(this); } }\n", "10103\n"];
        yield return ["r02_refro_length_class", "var w = new W(70);\nWriteLine(w[^1]);\nsealed class W { private int _n; public W(int n) { _n = n; } public ref readonly int Length => ref _n; public int Count => 11; public int this[int i] => i; }\n", "10\n"];
        yield return ["r06_mut_ref_length_getter", "var w = new W(70);\nWriteLine(w[^1]);\nsealed class W { private int _n; public W(int n) { _n = n; } public ref int Length { [Mut] get => ref _n; } public int Count => 11; public int this[int i] => i; }\n", "10\n"];
        yield return ["a01_k02_fieldinit_nested_outer_mixed_instance_better", "WriteLine(new O.C().X);\nclass O { int F(int x) => 3; static int F(long x) => 9; public class C { public int X = F(1); } }\n", "9\n"];
        yield return ["a03_fieldinit_nested_outer_mixed_as_argument", "WriteLine(new O.C().X);\nclass O { int F(int x) => 3; static int F(long x) => 9; public class C { public int X = H.Add(F(1), 1); } }\nstatic class H { public static int Add(int a, int b) => a + b; }\n", "10\n"];
        yield return ["k16_field_init_nested_outer_mixed_arg_of_new", "WriteLine(new O.C().X.V);\nclass O { int F(int x) => 3; static int F(long x) => 9; public class C { public D X = new D(F(1)); } } class D(int v) { public int V = v; }\n", "9\n"];
        yield return ["a04_fieldinit_nested_primary_struct_outer_mixed", "WriteLine(new O.S(1).X);\nclass O { int F(int x) => 3; static int F(long x) => 9; public struct S(int p) { public int X = F(1) + p; } }\n", "10\n"];
        yield return ["k11_primary_ctor_struct_field_init_nested_outer_mixed", "WriteLine(new O.S(4).X);\nclass O { int F(int x) => 3; static int F(long x) => 9; public struct S(int p) { public int P = p; public int X = F(1); } }\n", "9\n"];
        yield return ["k10_field_init_nested_outer_tie_only_with_instance", "WriteLine(new O.C().X);\nclass O { int F(int x, long y) => 3; static int F(long x, int y) => 9; public class C { public int X = F(1, 1); } }\n", "9\n"];
        yield return ["k14_field_init_nested_outer_generic_instance_vs_static", "WriteLine(new O.C().X);\nclass O { int F<U>(U x) => 3; static int F(long x) => 9; public class C { public int X = F(1); } }\n", "9\n"];
        yield return ["a06_k13_fieldinit_two_level_nested_outer_mixed", "WriteLine(new O.M.C().X);\nclass O { int F(int x) => 3; static int F(long x) => 9; public class M { public class C { public int X = F(1); } } }\n", "9\n"];
    }

    [Theory]
    [MemberData(nameof(OpenGenericAccepted))]
    public Task OpenGenericBinding_AcceptsWithNativeParity(string name, string source, string expected)
    {
        _ = name;
        return Round12RuleWitness.AcceptAsync(source, expected);
    }

    public static IEnumerable<object[]> OpenGenericWarningAccepted()
    {
        yield return ["sscope", "WriteLine(H.G(0));\nstatic class H { public static int G<T>(T a) { static int F(int y) => 7; return F<T>(a); } static int F<U>(U a)=>72; }\n", "72\n", "CS8321"];
        yield return ["p19_tp_shadowing", "var c = new C<int>();\nWriteLine(c.M(5));\nstruct C<T> where T : unmanaged {\n    public int M<T>(T x) where T : unmanaged => 1;\n}\n", "1\n", "CS0693"];
        yield return ["q36_deadlocal_positive_twin_private", "WriteLine(1); static class H { public static int G<T>(T a) { static int L(int x) => F(x); return 0; } static int F(int x) => 0; }\n", "1\n", "CS8321"];
        yield return ["q37_deadlocal_positive_twin_public", "WriteLine(1); static class H { public static int G<T>(T a) { static int L(int x) => F(x); return 0; } public static int F(int x) => 0; }\n", "1\n", "CS8321"];
        yield return ["q41_dead_local_in_instantiated_generic_private", "WriteLine(H.G(2)); static class H { public static int G<T>(T a) { static int L(int x) => F(x); return 7; } static int F(int x) => 0; }\n", "7\n", "CS8321"];
        yield return ["q42_dead_local_in_nongeneric_private", "WriteLine(H.G(2)); static class H { public static int G(int a) { static int L(int x) => F(x); return 7; } static int F(int x) => 0; }\n", "7\n", "CS8321"];
    }

    [Theory]
    [MemberData(nameof(OpenGenericWarningAccepted))]
    public Task OpenGenericBinding_WarningProbes_AcceptWithNativeParity(string name, string source, string expected, string csharpWarning)
    {
        _ = name;
        return Round12RuleWitness.AcceptAsync(source, expected, csharpWarning: csharpWarning);
    }

    // Rows fixed by roslyn-generic-mir MR 1 (RC-2 / RC-3): full Stage-0 native parity next to the vib-self parity.
    public static IEnumerable<object?[]> OpenGenericStage0NativeAccepted()
    {
        yield return ["p15_chained_field_prop", "var b = new Box<int>(5);\nWriteLine(b.Go());\nstruct Box<T> where T : unmanaged {\n    public T Val;\n    public Box(T v) { Val = v; }\n    public T Prop => Val;\n    public int Go() {\n        var a = Val;\n        var b = Prop;\n        return Use(a) * 10 + Use(b);\n    }\n    static int Use<U>(U a) where U : unmanaged => 1;\n    static int Use(int a) => 2;\n}\n", "11\n", null];
        yield return ["p18_generic_method_in_generic_type", "var p = new P<int>();\nWriteLine(p.M(5, 6));\nstruct P<T> where T : unmanaged {\n    public int M<U>(T x, U y) where U : unmanaged => Pick([x], y);\n    public int Pick<A>(Span<T> s, A b) where A : unmanaged => 1;\n    public int Pick<A>(ReadOnlySpan<A> s, A b) where A : unmanaged => 2;\n}\n", "1\n", null];
        yield return ["p50_shadowed_T_picks_generic", "var c = new C<int>();\nWriteLine(c.M(5));\nstruct C<T> where T : unmanaged {\n    public int F(T a) => 1;\n    public int F<U>(U a) where U : unmanaged => 2;\n    public int M<T>(T x) where T : unmanaged => F(x);\n}\n", "2\n", "CS0693"];
        yield return ["p56_nested_generic_in_nongeneric", "var inner = new Outer.Inner<int>();\nWriteLine(inner.Go(5));\nstruct Outer {\n    public struct Inner<T> where T : unmanaged {\n        public int Go(T x) => F(x);\n        static int F<U>(U a) where U : unmanaged => 1;\n        static int F(int a) => 2;\n    }\n}\n", "1\n", null];
        yield return ["staticref", "WriteLine(H<int>.G(2)); static class H<T> { static int F<U>(U a, T v) => 72; public static int G(T v) => F<int>(3, v); }\n", "72\n", null];
        yield return ["r32_static_prop_generic_body_overload", "using Vibranium;\nusing static Vibranium.Prelude;\nclass Box<T> {\n    static Option<T> Def => None;\n    static int Pick(Option<int> o) => 1;\n    static int Pick<U>(Option<U> o) => 2;\n    public int Run() {\n        var v = Def;\n        return Pick(v);\n    }\n}\nclass P {\n    static void Main() {\n        var b = new Box<int>();\n        WriteLine(b.Run());\n    }\n}\n", "2\n", null];
        yield return ["q27_static_local_generic_calls_enclosing_private_overloads", "WriteLine(H.G(4));\nWriteLine(H.G(4L));\nstatic class H {\n    static int F(int a) => 1;\n    static int F<U>(U a) => 20;\n    public static int G<T>(T x) where T : unmanaged {\n        static int L<U>(U y) where U : unmanaged => F(y) + F(3);\n        static int M(int y) => F(y) + 5;\n        return L(x) * 100 + F(x) + M(1) * 10000;\n    }\n}\n", "62120\n62120\n", null];
        yield return ["q33_generic_local_func_calls_enclosing_private_overloads", "WriteLine(H.G(4));\nstatic class H {\n    static int F(int a) => 1;\n    static int F<U>(U a) => 20;\n    public static int G(int x) {\n        static int M(int y) => F(y) + 5;\n        static int L<U>(U y) where U : unmanaged => F(y) + F(3);\n        return M(x) * 1000 + L(x);\n    }\n}\n", "6021\n", null];
    }

    [Theory]
    [MemberData(nameof(OpenGenericStage0NativeAccepted))]
    public Task OpenGenericBinding_GenericMemberInGenericOwner_MatchesNet11AndStage0Native(string name, string source, string expected, string? csharpWarning)
    {
        _ = name;
        return AssertSelfRuntimeAndStage0Async(source, expected, csharpWarning, stage0Native: true);
    }

    // Local functions in generic scopes (roslyn-generic-mir RC-4, MR 2): Stage-0 `vib build` still fails on these rows.
    public static IEnumerable<object?[]> OpenGenericStage0CheckOnlyAccepted()
    {
        yield return ["r16_generic_local_in_generic_class", "using Vibranium;\nusing static Vibranium.Prelude;\nclass Box<T> {\n    public int Run() {\n        static int L<U>(U u) where U : unmanaged => H.Pick([u]);\n        return L(5);\n    }\n}\nstatic class H {\n    public static int Pick(Span<int> values) => 1;\n    public static int Pick<V>(ReadOnlySpan<V> values) where V : unmanaged => 2;\n}\nclass P {\n    static void Main() {\n        var b = new Box<string>();\n        WriteLine(b.Run());\n    }\n}\n", "2\n", null];
        yield return ["ctrl_generic_local_external_helper", "WriteLine(new Box<string>().Run());\nstatic class ExternalHelper\n{\n    public static int Pick(int x) => 1;\n    public static int Pick<V>(V x) => 2;\n}\nsealed class Box<T>\n{\n    public int Run()\n    {\n        static int L<U>(U u) => ExternalHelper.Pick(u);\n        return L(5);\n    }\n}\n", "2\n", null];
    }

    [Theory]
    [MemberData(nameof(OpenGenericStage0CheckOnlyAccepted))]
    public Task OpenGenericBinding_GenericMemberInGenericOwner_MatchesNet11AndStage0Check(string name, string source, string expected, string? csharpWarning)
    {
        _ = name;
        return AssertSelfRuntimeAndStage0Async(source, expected, csharpWarning, stage0Native: false);
    }

    public static IEnumerable<object[]> OpenGenericCSharpInvalid()
    {
        yield return ["invalidvec", "WriteLine(0);\nstatic class H { public static int F<T>(Vec<T> v) => 1; }\n", "CS8377"];
        yield return ["n137_invalid_box_unmanaged", "WriteLine(0);\nstruct Box<T> where T : unmanaged { public T V; }\nstatic class H { public static int F<T>(Box<T> b) => 1; }\n", "CS8377"];
        yield return ["n137_invalid_nested_managed_vec", "WriteLine(0);\nsealed class Wrap<T> { public T V; public Wrap(T v) { V = v; } }\nstatic class H { public static int F<U>(Vec<Wrap<U>> v) where U : unmanaged => 1; }\n", "CS8377"];
        yield return ["p49_shadowed_T_mismatch_reject", "var c = new C<int>();\nWriteLine(c.M(5));\nstruct C<T> where T : unmanaged {\n    public int F(T a) => 1;\n    public int M<T>(T x) where T : unmanaged => F(x);\n}\n", "CS1503"];
        yield return ["p42_unconstrained_to_unmanaged_reject", "WriteLine(H.G(5));\nstatic class H {\n    public static int G<T>(T x) => F(x);\n    static int F<U>(U x) where U : unmanaged => 1;\n}\n", "CS8377"];
        yield return ["viewsole", "WriteLine(H.G(0)); static class H { static int F<U>(U u) => 11; public static int G<T>(T a) { Span<int> s = [1]; return F(s); } }\n", "CS9244"];
        yield return ["qualinfer", "WriteLine(H.G(4)); static class H { public static int G<T>(T x) { Span<int> s = [1]; var bad = Prelude.Some(s); return 71; } }\n", "CS9244"];
        yield return ["qualok", "WriteLine(H.G(4)); static class H { public static int G<T>(T x) { Span<int> s = [1]; var bad = Prelude.Ok<Span<int>>(s); return 71; } }\n", "CS9244"];
        yield return ["ctrl_view_struct_constraint_reject", "WriteLine(H.G(0));\nstatic class H {\n    static int F<U>(U u) where U : struct => 11;\n    public static int G<T>(T a) { Span<int> s = [1]; return F(s); }\n}\n", "CS9244"];
        yield return ["ctrl_view_unmanaged_constraint_reject", "WriteLine(H.G(0));\nstatic class H {\n    static int F<U>(U u) where U : unmanaged => 11;\n    public static int G<T>(T a) { Span<int> s = [1]; return F(s); }\n}\n", "CS9244"];
        yield return ["ctrl_asref_same_tier_ambig", "WriteLine(Vibranium.H.G(4));\nnamespace Vibranium {\n    public static class H {\n        public static int G<T>(T x) {\n            Option<int> o = Some(1);\n            var r = o.AsRef();\n            return 1;\n        }\n    }\n    public static class E {\n        public static int AsRef<U>(this in Option<U> o) => 72;\n    }\n}\n", "CS0121"];
        yield return ["ctrl_option_int_asmut_reject", "WriteLine(H.G(0));\nstatic class H {\n    public static int G<T>(T x) {\n        Option<int> o = Some(5);\n        return o.AsMut().IsSome ? 1 : 0;\n    }\n}\n", "CS0452"];
        yield return ["ctrl_console_writeline_bytes_reject", "H.G(0);\nstatic class H {\n    public static void G<T>(T x) {\n        Console.WriteLine([65, 66]);\n    }\n}\n", "CS9174"];
        yield return ["p27_using_static_tiers_open_arg", "WriteLine(Home.Inner.Q.G(5));\nnamespace NearSpace { public static class N { public static int Pick(int x) => 42; } }\nnamespace FarSpace { public static class F { public static int Pick<U>(U x) where U : unmanaged => 72; } }\nnamespace Home {\n    using static FarSpace.F;\n    namespace Inner {\n        using static NearSpace.N;\n        public static class Q { public static int G<T>(T x) where T : unmanaged => Pick(x); }\n    }\n}\n", "CS1503"];
        yield return ["p61_using_static_outer_tier_nongeneric_control", "WriteLine(Home.Inner.Q.G());\nnamespace NearSpace { public static class N { public static int Pick(string x) => 42; } }\nnamespace FarSpace { public static class F { public static int Pick(int x) => 72; } }\nnamespace Home {\n    using static FarSpace.F;\n    namespace Inner {\n        using static NearSpace.N;\n        public static class Q { public static int G() => Pick(5); }\n    }\n}\n", "CS1503"];
        yield return ["p63_using_static_inner_vs_prelude_open_T", "WriteLine(Home.Q.G(5));\nnamespace NearSpace { public static class N { public static int Move(int x) => 42; } }\nnamespace Home {\n    using static NearSpace.N;\n    public static class Q { public static int G<T>(T x) where T : unmanaged { T y = Move(x); return 1; } }\n}\n", "CS1503"];
        yield return ["u02_using_static_param_count_diff", "WriteLine(Home.Inner.Q.G(5));\nnamespace Far { public static class F { public static int M<U>(U x) where U : unmanaged => 72; } }\nnamespace Near { public static class N { public static int M(int x, int y) => 42; } }\nnamespace Home {\n    using static Far.F;\n    namespace Inner {\n        using static Near.N;\n        public static class Q { public static int G<T>(T x) where T : unmanaged => M(x); }\n    }\n}\n", "CS7036"];
        yield return ["u04_using_static_consoleio_ns", "Home.Q.G();\nnamespace Home {\n    using static Vibranium.Std.ConsoleIo;\n    public static class Q { public static void G() { WriteLine([65, 66]); } }\n}\n", "CS9174"];
        yield return ["r27_using_static_arity0_vs_arity2", "using Vibranium;\nusing static Vibranium.Prelude;\nnamespace Outer {\n    using static B;\n    static class B { public static int F(int x) => 2; }\n    namespace Inner {\n        using static A;\n        static class A { public static int F<T, U>(T x, U y) => 1; }\n        class P {\n            static void Main() => WriteLine(F(1));\n        }\n    }\n}\n", "CS7036"];
        yield return ["p43_dead_generic_bad_binop", "WriteLine(1);\nstatic class Dead {\n    public static T Bad<T>(T a, T b) where T : unmanaged => a + b;\n}\n", "CS0019"];
        yield return ["p44_dead_generic_bad_call", "WriteLine(1);\nstatic class Dead {\n    public static int Bad<T>(T x) where T : unmanaged => F(x);\n    static int F(int a) => a;\n}\n", "CS1503"];
        yield return ["p45_dead_generic_ambig_call", "WriteLine(1);\nstatic class Dead {\n    public static int Bad<T>(T x) where T : unmanaged => F([x]);\n    static int F<U>(Span<U> s) where U : unmanaged => 1;\n    static int F<U>(Vec<U> s) where U : unmanaged => 2;\n}\n", "CS0121"];
        yield return ["p73_dead_generic_struct_method", "WriteLine(1);\nstruct Dead<T> where T : unmanaged {\n    public int Bad(T x) => F(x);\n    static int F(int a) => a;\n}\n", "CS1503"];
        yield return ["deadlocal", "WriteLine(1); static class H { public static int G<T>(T a) { static int L(int x) => F(x); return 0; } static int F(string x) => 0; }\n", "CS1503"];
        yield return ["q38_deadlocal_negative_twin_public", "WriteLine(1); static class H { public static int G<T>(T a) { static int L(int x) => F(x); return 0; } public static int F(string x) => 0; }\n", "CS1503"];
        yield return ["x04_closed_slice_T_only_reject", "var v = new V<int>(70);\nWriteLine(v[1..4]);\nstruct V<T> where T : unmanaged { private T _n; public V(T x) { _n = x; } public int Length => 12; public int Slice(T a, int len) => 81; }\n", "CS0021"];
        yield return ["x12_closed_T_count_only_reject", "var w = new W<int>(70);\nWriteLine(w[^1]);\nstruct W<T> where T : unmanaged { private T _n; public W(T n) { _n = n; } public T Count => _n; public int this[int i] => i; }\n", "CS1503"];
        yield return ["n05_slice_void_return_reject", "var v = new V(70);\nvar s = v[1..4];\nWriteLine(1);\nstruct V { private int _n; public V(int x) { _n = x; } public int Length => 12; public void Slice(int a, int len) { } }\n", "CS0021"];
        yield return ["n08_slice_in_param_reject", "var v = new V(70);\nWriteLine(v[1..4]);\nstruct V { private int _n; public V(int x) { _n = x; } public int Length => 12; public int Slice(in int a, int len) => 81; }\n", "CS0021"];
        yield return ["w_fd_p_w_lf_static_local_instance_field_shadows_outer_static_prop_write", "O.C.Run();\nclass O { public static int N { get { WriteLine(\"out.get\"); return 9; } set { WriteLine(900 + value); } } public class C { public int N = 3; public static void Run() { static void L() { N = 5; WriteLine(N); } L(); } } }\n", "CS0120"];
        yield return ["q01_owner_T_vs_method_U_both_generic", "WriteLine(new P<int>().Go(5));\nstruct P<T> where T : unmanaged {\n    public int F<U>(Span<T> s, U y) where U : unmanaged => 1;\n    public int F<U>(Span<U> s, U y) where U : unmanaged => 2;\n    public int Go(T x) => F([x], x);\n}\n", "CS0121"];
        yield return ["p31_prelude_writeline_open_T_reject", "H.G(5);\nstatic class H { public static void G<T>(T x) where T : unmanaged { WriteLine(x); } }\n", "CS1503"];
        yield return ["p40_infer_coll_T_and_int_reject", "WriteLine(H.G(5));\nstatic class H {\n    public static int G<T>(T x) where T : unmanaged => F([x, 1]);\n    static int F<U>(Span<U> s) where U : unmanaged => s.Length;\n}\n", "CS0411"];
        yield return ["p74_infer_T_and_int_same_tp_reject", "WriteLine(H.G(5));\nstatic class H {\n    public static int G<T>(T x) where T : unmanaged => F(x, 1);\n    static int F<U>(U a, U b) where U : unmanaged => 1;\n}\n", "CS0411"];
        yield return ["p47_cast_T_to_int_reject", "WriteLine(H.G(5));\nstatic class H {\n    public static int G<T>(T x) where T : unmanaged => (int)x;\n}\n", "CS0030"];
        yield return ["p06_vec_T_vs_span_T_ambig", "WriteLine(H.G(5));\nstatic class H {\n    public static int G<T>(T x) where T : unmanaged => F([x]);\n    static int F<U>(Vec<U> s) where U : unmanaged => 1;\n    static int F<U>(Span<U> s) where U : unmanaged => 2;\n}\n", "CS0121"];
        yield return ["p36_binop_plus_on_T_reject", "WriteLine(H.G(1, 2));\nstatic class H { public static T G<T>(T a, T b) where T : unmanaged => a + b; }\n", "CS0019"];
        yield return ["p37_binop_eq_on_unmanaged_T_reject", "WriteLine(H.G(1, 2));\nstatic class H { public static bool G<T>(T a, T b) where T : unmanaged => a == b; }\n", "CS0019"];
        yield return ["p41_constraint_elim_overload", "var b = new Box();\nWriteLine(H.G(b));\nsealed class Box { }\nstatic class H {\n    public static int G<T>(T x) where T : class => F(x);\n    static int F<U>(U x) where U : struct => 1;\n    static int F<U>(U x) where U : class => 2;\n}\n", "CS0111"];
        yield return ["p54_constructed_param_vec_constraint_elim", "WriteLine(H.G(5));\nstatic class H {\n    public static int G<T>(T x) where T : struct => F(Some(x), 1);\n    static int F<U>(Option<U> o, int y) where U : unmanaged => 1;\n    static int F<U>(Option<U> o, long y) => 2;\n}\n", "CS0411"];
        yield return ["p71_cond_coll_open_T", "WriteLine(H.G(true, 5, 6));\nstatic class H {\n    public static int G<T>(bool c, T x, T y) where T : unmanaged => F(c ? [x] : [y]);\n    static int F<U>(Span<U> s) where U : unmanaged => 1;\n    static int F<U>(ReadOnlySpan<U> s) where U : unmanaged => 2;\n}\n", "CS0411"];
        yield return ["ctrl_nested_option_vec_string_reject", "WriteLine(0);\nstatic class H {\n    public static int F<T>(Option<Vec<string>> o) => 1;\n}\n", "CS8377"];
        yield return ["ctrl_nested_box_vec_string_reject", "WriteLine(0);\nsealed class Box<T> { public T V; public Box(T v) { V = v; } }\nstatic class H {\n    public static int F<T>(Box<Vec<string>> o) => 1;\n}\n", "CS8377"];
        yield return ["F31_field_backed_count_fromend_and_range", "WriteLine(H.G(70));\nstruct Buf<T> where T : unmanaged {\n    public T Length;\n    public int Count;\n    public Buf(T len) { Length = len; Count = 10; }\n    public int this[int i] => i;\n    public int Slice(T a, int b) => 999;\n    public int Slice(int a, int b) => a * 100 + b;\n}\nstatic class H {\n    public static int G<T>(T x) where T : unmanaged {\n        var b = new Buf<T>(x);\n        return b[^2] * 1000 + b[1..^1];\n    }\n}\n", "CS1503"];
        yield return ["f30_instance_ctx_static_local_instance_vs_static_overloads_private", "WriteLine(new C().Run());\nclass C { int F(int x) => 3; static int F(long x) => 9; public int Run() { static int L() => F(1); return L(); } }\n", "CS8422"];
        yield return ["g01_f30_public_twin", "WriteLine(new C().Run());\nclass C { public int F(int x) => 3; public static int F(long x) => 9; public int Run() { static int L() => F(1); return L(); } }\n", "CS8422"];
        yield return ["g02_f30_private_instance_public_static", "WriteLine(new C().Run());\nclass C { int F(int x) => 3; public static int F(long x) => 9; public int Run() { static int L() => F(1); return L(); } }\n", "CS8422"];
        yield return ["g03_f30_public_instance_private_static", "WriteLine(new C().Run());\nclass C { public int F(int x) => 3; static int F(long x) => 9; public int Run() { static int L() => F(1); return L(); } }\n", "CS8422"];
        yield return ["g04_f30_struct_owner", "WriteLine(new S(1).Run());\nstruct S { private int _n; public S(int n) { _n = n; } int F(int x) => 3; static int F(long x) => 9; public int Run() { static int L() => F(1); return L(); } }\n", "CS8422"];
        yield return ["g06_nested_outer_mixed_overloads_instance_ctx", "WriteLine(new O.C().Run());\nclass O { int F(int x) => 3; static int F(long x) => 9; public class C { public int Run() { static int L() => F(1); return L(); } } }\n", "CS0120"];
        yield return ["g08_f30_generic_instance_overload", "WriteLine(new C().Run());\nclass C { int F<U>(U x) => 3; static int F(long x) => 9; public int Run() { static int L() => F(1); return L(); } }\n", "CS8422"];
        yield return ["g11_f30_dead_local_in_generic_method", "WriteLine(new C().Run(5L));\nclass C { int F(int x) => 3; static int F(long x) => 9; public int Run<T>(T a) where T : unmanaged { static int L() => F(1); return 0; } }\n", "CS8422"];
        yield return ["g16_f30_instance_ctor_ctx", "WriteLine(new C().V);\nclass C { public int V; int F(int x) => 3; static int F(long x) => 9; public C() { static int L() => F(1); V = L(); } }\n", "CS8422"];
        yield return ["g17_nested_outer_mixed_overloads_direct_call_instance_ctx", "WriteLine(new O.C().Run());\nclass O { int F(int x) => 3; static int F(long x) => 9; public class C { public int Run() => F(1); } }\n", "CS0120"];
        yield return ["g18_f30_local_in_instance_property_getter", "WriteLine(new C().P);\nclass C { int F(int x) => 3; static int F(long x) => 9; public int P { get { static int L() => F(1); return L(); } } }\n", "CS8422"];
        yield return ["g19_f30_exact_tie_instance_first_declared", "WriteLine(new C().Run());\nclass C { int F(int x, long y) => 3; static int F(long x, int y) => 9; public int Run() { static int L() => F(1, 2L); return L(); } }\n", "CS8422"];
        yield return ["h02_refro_instance_vs_static_int_in_static_local", "var c = new C(); WriteLine(c.Run());\nclass C { int _v = 3; ref readonly int F(int x) => ref _v; static int F(long x) => 9;\n  public int Run() { static int L() => F(1); return L(); } }\n", "CS8422"];
        yield return ["h07_nested_static_local_instance_wins", "WriteLine(new C().Run());\nclass C { int F(int x) => 3; static int F(long x) => 9; public int Run() { static int A() { static int B() => F(1); return B(); } return A(); } }\n", "CS8422"];
        yield return ["h10_static_local_in_property_setter", "var c = new C(); c.P = 4;\nclass C { int F(int x) => 3; static int F(long x) => 9; public int P { get => 0; set { static int L() => F(1); WriteLine(L() + value); } } }\n", "CS8422"];
        yield return ["h11_static_local_in_indexer_getter", "WriteLine(new C()[2]);\nclass C { int F(int x) => 3; static int F(long x) => 9; public int this[int i] { get { static int L() => F(1); return L() + i; } } }\n", "CS8422"];
        yield return ["h12_static_local_in_indexer_setter", "var c = new C(); c[2] = 5;\nclass C { int F(int x) => 3; static int F(long x) => 9; public int this[int i] { get => 0; set { static int L() => F(1); WriteLine(L() + i + value); } } }\n", "CS8422"];
        yield return ["h16_outer_generic_instance_method_vs_static", "WriteLine(new O.C().Run());\nclass O { int F<U>(U x) => 3; static int F(long x) => 9; public class C { public int Run() => F(1); } }\n", "CS0120"];
        yield return ["h18_outer_instance_from_nested_ctor", "new O.C(); WriteLine(1);\nclass O { int F(int x) => 3; public class C { public C() { F(1); } } }\n", "CS0120"];
        yield return ["h26_tie_instance_vs_static_in_static_local", "WriteLine(new C().Run());\nclass C { int F(int x, long y) => 3; static int F(long x, int y) => 9; public int Run() { static int L() => F(1, 1); return L(); } }\n", "CS8422"];
        yield return ["h30_var_infer_in_static_local_instance_wins", "WriteLine(new C().Run());\nclass C { int F(int x) => 3; static int F(long x) => 9; public int Run() { static int L() { var r = F(1); return r; } return L(); } }\n", "CS8422"];
        yield return ["h39_two_level_nested_outer_instance", "WriteLine(new O.M.C().Run());\nclass O { int F(int x) => 3; static int F(long x) => 9; public class M { public class C { public int Run() => F(1); } } }\n", "CS0120"];
        yield return ["h43_struct_nested_in_class_outer_instance", "WriteLine(new O.S().Run());\nclass O { int F(int x) => 3; static int F(long x) => 9; public struct S { public int Run() => F(1); } }\n", "CS0120"];
        yield return ["a05_k12_fieldinit_nested_outer_instance_only_reject", "WriteLine(new O.C().X);\nclass O { int F(int x) => 3; public class C { public int X = F(1); } }\n", "CS0236"];
        yield return ["k23_nested_ctor_body_outer_mixed_reject", "WriteLine(new O.C().V);\nclass O { int F(int x) => 3; static int F(long x) => 9; public class C { public int V; public C() { V = F(1); } } }\n", "CS0120"];
    }

    [Theory]
    [MemberData(nameof(OpenGenericCSharpInvalid))]
    public Task OpenGenericBinding_RejectsCSharpInvalid(string name, string source, string csharpId)
    {
        _ = name;
        return Round12SelfCSharpValidity.RejectAsync(source, csharpId);
    }

    // A failed indexer on a top-level `var` local also reports VIB001 (as on R8 and R2 for `this[T]` in an open body, x16).
    public static IEnumerable<object[]> OpenGenericCSharpInvalidWithSecondaryIds()
    {
        yield return ["x05_closed_indexer_T_fromend_reject", "var w = new W<int>(70);\nWriteLine(w[^1]);\nstruct W<T> where T : unmanaged { private T _n; public W(T n) { _n = n; } public int Count => 11; public int this[T i] => 5; }\n", "CS1503", "VIB000,VIB001"];
        yield return ["x13_indexer_long_fromend_reject", "var w = new W(70);\nWriteLine(w[^1]);\nstruct W { private int _n; public W(int n) { _n = n; } public int Count => 11; public int this[long i] => (int)i + 500; }\n", "CS1503", "VIB000,VIB001"];
        yield return ["x14_indexer_in_int_fromend_reject", "var w = new W(70);\nWriteLine(w[^1]);\nstruct W { private int _n; public W(int n) { _n = n; } public int Count => 11; public int this[in int i] => i + 500; }\n", "CS1503", "VIB000,VIB001"];
        yield return ["x16_open_T_indexer_fromend_reject", "WriteLine(H.At(new W<int>(70)));\nstruct W<T> where T : unmanaged { private T _n; public W(T n) { _n = n; } public int Count => 11; public int this[T i] => 5; }\nstatic class H { public static int At<T>(W<T> w) where T : unmanaged => w[^1]; }\n", "CS1503", "VIB000,VIB001"];
        yield return ["w_fd_p_c_lf_static_local_instance_field_shadows_outer_static_prop_compound", "O.C.Run();\nclass O { public static int N { get { WriteLine(\"out.get\"); return 9; } set { WriteLine(900 + value); } } public class C { public int N = 3; public static void Run() { static void L() { N += 5; WriteLine(N); } L(); } } }\n", "CS0120", "VIB000,VIB001"];
        yield return ["h01_refro_instance_vs_static_refro_in_static_local", "var c = new C(); WriteLine(c.Run());\nclass C { int _v = 3; ref readonly int F(int x, in int a) => ref _v; static ref readonly int F(long x, in int a) => ref a;\n  public int Run() { int k = 9; static int L(in int k0) { ref readonly int r = ref F(1, in k0); return r; } return L(in k); } }\n", "CS8422", "VIB000,VIB007"];
        yield return ["h06_refro_nested_outer_instance_vs_static", "var o = new O.C(); WriteLine(o.Run());\nclass O { int _v = 3; ref readonly int F(int x, in int a) => ref _v; static ref readonly int F(long x, in int a) => ref a;\n  public class C { public int Run() { int k = 9; ref readonly int r = ref F(1, in k); return r; } } }\n", "CS0120", "VIB000,VIB007"];
        yield return ["n40_field_init_instance_call_implicit_ctor_class", "WriteLine(new C().X.V); class C {  public int F()=>3; public D X=new D(H.Add(F(),1)); } class D(int v){ public int V=v; } static class H{public static int Add(int a,int b)=>a+b;}\n", "CS0236", "VIB008"];
        yield return ["n40_field_init_instance_call_primary_ctor_struct", "WriteLine(new C(1).X.V); struct C(int p) {  public int F()=>3; public D X=new D(H.Add(F(),1)); } class D(int v){ public int V=v; } static class H{public static int Add(int a,int b)=>a+b;}\n", "CS0236", "VIB008"];
        yield return ["n13_refro_nested_ctor_outer_ref_used_instance_wins", "WriteLine(new O.C().V);\nclass O { int _v = 3; ref readonly int F(int x, in int a) => ref _v; static ref readonly int F(long x, in int a) => ref a;\n  public class C { public int V; public C() { int k = 9; ref readonly int r = ref F(1, in k); V = r; } } }\n", "CS0120", "VIB000,VIB007"];
    }

    [Theory]
    [MemberData(nameof(OpenGenericCSharpInvalidWithSecondaryIds))]
    public async Task OpenGenericBinding_RejectsCSharpInvalid_WithSecondaryIds(string name, string source, string csharpId, string selfIds)
    {
        _ = name;
        string directory = Path.Combine(Path.GetTempPath(), $"vibranium-r12-open-generic-invalid-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            string path = Path.Combine(directory, "Program.cs");
            File.WriteAllText(path, source);
            var compilation = VibraniumCompilerDriver.CreateCompilationFromPath(path, "Round12OpenGenericInvalid", includeStd: true);
            var analyzer = compilation.WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new VibraniumDiagnosticAnalyzer()));
            var errors = (await analyzer.GetAllDiagnosticsAsync()).Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
            Assert.True(errors.Any(d => d.Id == csharpId), $"Expected {csharpId} from the analyzer host:\n{string.Join("\n", errors.Select(d => d.ToString()))}");
            Assert.False(VibraniumCompilerDriver.CheckAndEmitIr(compilation).Success);
            var (exit, output, error) = Round12RuleWitness.Run(Round11AuditAssertions.DotnetExe, null,
                Round11AuditAssertions.SelfCompiler, "check", path, "--sysroot", Path.Combine(Round11AuditAssertions.RepoRoot, "src"));
            Assert.True(exit == 1, $"Expected vib-self to reject with exit 1, got {exit}:\n{output}{error}");
            Assert.Equal(selfIds.Split(','), Regex.Matches(output + error, @"error (VIB\d{3}):")
                .Select(m => m.Groups[1].Value).Distinct().OrderBy(id => id, StringComparer.Ordinal));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    public static IEnumerable<object[]> OpenGenericVibraniumRejected()
    {
        yield return ["patterncut", "WriteLine(H.G(1)); static class H { public static int G<T>(T a) => a is int n ? n : 0; }\n", "VIB000", true];
        yield return ["ctrl_c16_cond_coll_in_generic", "WriteLine(H.G(true, 5, 6));\nstatic class H {\n    public static int G<T>(bool c, T x, T y) where T : unmanaged {\n        Span<T> s = c ? [x] : [y];\n        return s.Length;\n    }\n}\n", "VIB000", true];
        yield return ["ctrl_vib006_linear_generic_in_body", "WriteLine(H.G(1));\nsealed class Res : IDisposable { public void Dispose() { } }\nstatic class H {\n    static int Id<U>(U u) => 1;\n    public static int G<T>(T unused) {\n        var r = new Res();\n        return Id(r);\n    }\n}\n", "VIB006", true];
        yield return ["ctrl_vib006_linear_generic_call", "var r = new Res();\nWriteLine(H.G(r));\nsealed class Res : IDisposable { public void Dispose() { } }\nstatic class H {\n    static int Id<U>(U u) => 1;\n    public static int G<T>(T x) => Id(x);\n}\n", "VIB006", true];
        yield return ["p13_chained_cond_default", "WriteLine(H.G(true, 5));\nstatic class H {\n    public static int G<T>(bool c, T x) where T : unmanaged {\n        var z = c ? x : default;\n        return Use(z);\n    }\n    static int Use<U>(U a) where U : unmanaged => 1;\n    static int Use(int a) => 2;\n}\n", "VIB008", true];
        yield return ["p38_binop_eq_on_class_T", "var b1 = new Box();\nvar b2 = new Box();\nWriteLine(H.G(b1, b2));\nsealed class Box { }\nstatic class H { public static bool G<T>(T a, T b) where T : class => a == b; }\n", "VIB000", true];
        yield return ["p55_nested_nongeneric_in_generic", "var inner = new Outer<int>.Inner();\nWriteLine(inner.Go(5));\nstruct Outer<T> where T : unmanaged {\n    public struct Inner {\n        public int Go(T x) => F(x);\n        static int F<U>(U a) where U : unmanaged => 1;\n        static int F(int a) => 2;\n    }\n}\n", "VIB000", true];
        yield return ["p39a_default_T_unconstrained", "WriteLine(H.G<int>());\nstatic class H { public static T G<T>() => default(T); }\n", "VIB008", true];
        yield return ["p39b_default_T_unmanaged", "WriteLine(H.G<int>());\nstatic class H { public static T G<T>() where T : unmanaged => default(T); }\n", "VIB008", true];
        yield return ["p39c_default_literal_to_unmanaged_T", "WriteLine(H.G<int>());\nstatic class H { public static T G<T>() where T : unmanaged => default; }\n", "VIB008", true];
        yield return ["p39d_new_T_unmanaged", "WriteLine(H.G<int>());\nstatic class H { public static T G<T>() where T : unmanaged => new T(); }\n", "VIB008", false];
        yield return ["a11_ctor_ref_return_mixed_instance_wins", "WriteLine(new C().V);\nclass C { int _v = 3; public int V; ref readonly int F(int x, in int a) => ref _v; static ref readonly int F(long x, in int a) => ref a; public C() { int k = 9; ref readonly int r = ref F(1, in k); V = r; } }\n", "VIB008", false];
        yield return ["n05_refro_ref_used_in_ctor_instance_wins", "WriteLine(new C().V);\nclass C { public int V; int _v = 3; ref readonly int F(int x, in int a) => ref _v; static ref readonly int F(long x, in int a) => ref a;\n  public C() { int k = 9; ref readonly int r = ref F(1, in k); V = r; } }\n", "VIB008", false];
        yield return ["r5_p01_autoprop_banned_nested_outer_mixed", "WriteLine(new O.C().P);\nclass O { int F(int x) => 3; static int F(long x) => 9; public class C { public int P { get; } = F(1); } }\n", "VIB000", true];
    }

    [Theory]
    [MemberData(nameof(OpenGenericVibraniumRejected))]
    public async Task OpenGenericBinding_RejectsVibraniumCut(string name, string source, string expectedId, bool exact)
    {
        if (name == "p39d_new_T_unmanaged")
        {
            // Failed open binding suppresses closed replay and its secondary diagnostic.
            var result = await Round12RuleWitness.CheckAllAsync(source);
            Assert.Equal(new[] { "VIB000", "VIB008" }, result.Stage0);
            Assert.Equal(result.Stage0, result.Analyzer);
            Assert.Equal(new[] { "VIB008" }, result.Self);
            return;
        }
        if (name is "a11_ctor_ref_return_mixed_instance_wins" or "n05_refro_ref_used_in_ctor_instance_wins")
        {
            // A constructor reaches its own instance overload (Vibranium's VIB008 cut); the failed ref-returning call adds vib-self's VIB000.
            var result = await Round12RuleWitness.CheckAllAsync(source);
            Assert.Equal(new[] { "VIB007", "VIB008" }, result.Stage0);
            Assert.Equal(result.Stage0, result.Analyzer);
            Assert.Equal(new[] { "VIB000", "VIB007", "VIB008" }, result.Self);
            return;
        }
        await Round12RuleWitness.RejectAsync(source, expectedId, exact: exact);
    }

    public static IEnumerable<object[]> OpenGenericExactDiagnosticParity()
    {
        yield return ["g04-generic-int-instantiation-ref-writer", "WriteLine(F(Some(5), 8));\nstatic T F<T>(Option<T> o, T alt) => o.UnwrapOr(G(ref o, alt));\nstatic T G<T>(ref Option<T> o, T alt) { o = Some(alt); return alt; }\n", new[] { "VIB001", "VIB003" }];
        yield return ["g07-generic-struct-constraint-ref-writer", "WriteLine(F(Some(5), 8));\nstatic T F<T>(Option<T> o, T alt) where T : struct => o.UnwrapOr(G(ref o, alt));\nstatic T G<T>(ref Option<T> o, T alt) where T : struct { o = None; return alt; }\n", new[] { "VIB001", "VIB003" }];
        yield return ["p47-generic-noncopy-recv-writer", "WriteLine(Pick(Some(1), 5));\nstatic T Pick<T>(Option<T> o, T d) => o.UnwrapOr(Clr(ref o, d));\nstatic T Clr<T>(ref Option<T> x, T d) { x = None; return d; }\n", new[] { "VIB001", "VIB003" }];
    }

    [Theory]
    [MemberData(nameof(OpenGenericExactDiagnosticParity))]
    public async Task OpenGenericBinding_PreservesExactBorrowDiagnostics(string name, string source, string[] expectedIds)
    {
        _ = name;
        var result = await Round12RuleWitness.CheckAllAsync(source);
        Assert.Equal(expectedIds, result.Stage0);
        Assert.Equal(expectedIds, result.Analyzer);
        Assert.Equal(expectedIds, result.Self);
    }

    public static IEnumerable<object[]> OpenGenericDepth32Scaling()
    {
        yield return ["scale-gen-coll-32", "WriteLine(H.G(1));\nstatic class H {\n    public static U F<U>(ReadOnlySpan<U> s) where U : unmanaged => s[0];\n    public static U F<U>(Span<U> s) where U : unmanaged => s[0];\n    public static int F(Span<int> s) => 99;\n    public static T G<T>(T x) where T : unmanaged => F([F([F([F([F([F([F([F([F([F([F([F([F([F([F([F([F([F([F([F([F([F([F([F([F([F([F([F([F([F([F([F([x])])])])])])])])])])])])])])])])])])])])])])])])])])])])])])])]);\n}\n", "1\n"];
        yield return ["scale-gen-ext-tiers-32", "WriteLine(Home.Inner.Q.G(new B(), 1));\npublic struct B { public int F(Span<int> s) => 99; }\nnamespace NearSpace { public static class Near { public static int F(this B b, Span<int> s) => 98; } }\nnamespace FarSpace { public static class Far { public static U F<U>(this B b, ReadOnlySpan<U> s) where U : unmanaged => s[0]; } }\nnamespace Home {\n    using FarSpace;\n    namespace Inner {\n        using NearSpace;\n        public static class Q {\n            public static T G<T>(B b, T x) where T : unmanaged => b.F([b.F([b.F([b.F([b.F([b.F([b.F([b.F([b.F([b.F([b.F([b.F([b.F([b.F([b.F([b.F([b.F([b.F([b.F([b.F([b.F([b.F([b.F([b.F([b.F([b.F([b.F([b.F([b.F([b.F([b.F([b.F([x])])])])])])])])])])])])])])])])])])])])])])])])])])])])])])])]);\n        }\n    }\n}\n", "1\n"];
        yield return ["scale-gen-cond-coll-32", "WriteLine(H.G(true, 1));\nstatic class H {\n    static U F<U>(ReadOnlySpan<U> s) where U : unmanaged => s[0];\n    static int F(Span<int> s) => 99;\n    public static T G<T>(bool c, T x) where T : unmanaged => F([c ? F([c ? F([c ? F([c ? F([c ? F([c ? F([c ? F([c ? F([c ? F([c ? F([c ? F([c ? F([c ? F([c ? F([c ? F([c ? F([c ? F([c ? F([c ? F([c ? F([c ? F([c ? F([c ? F([c ? F([c ? F([c ? F([c ? F([c ? F([c ? F([c ? F([c ? F([c ? x : x]) : x]) : x]) : x]) : x]) : x]) : x]) : x]) : x]) : x]) : x]) : x]) : x]) : x]) : x]) : x]) : x]) : x]) : x]) : x]) : x]) : x]) : x]) : x]) : x]) : x]) : x]) : x]) : x]) : x]) : x]) : x]);\n}\n", "1\n"];
        yield return ["scale-gen-switch-32", "WriteLine(H.G(0, 1));\nstatic class H {\n    static U F<U>(ReadOnlySpan<U> s) where U : unmanaged => s[0];\n    static int F(Span<int> s) => 99;\n    public static T G<T>(int k, T x) where T : unmanaged => F([k switch { 0 => F([k switch { 0 => F([k switch { 0 => F([k switch { 0 => F([k switch { 0 => F([k switch { 0 => F([k switch { 0 => F([k switch { 0 => F([k switch { 0 => F([k switch { 0 => F([k switch { 0 => F([k switch { 0 => F([k switch { 0 => F([k switch { 0 => F([k switch { 0 => F([k switch { 0 => F([k switch { 0 => F([k switch { 0 => F([k switch { 0 => F([k switch { 0 => F([k switch { 0 => F([k switch { 0 => F([k switch { 0 => F([k switch { 0 => F([k switch { 0 => F([k switch { 0 => F([k switch { 0 => F([k switch { 0 => F([k switch { 0 => F([k switch { 0 => F([k switch { 0 => F([k switch { 0 => x, _ => x }]), _ => x }]), _ => x }]), _ => x }]), _ => x }]), _ => x }]), _ => x }]), _ => x }]), _ => x }]), _ => x }]), _ => x }]), _ => x }]), _ => x }]), _ => x }]), _ => x }]), _ => x }]), _ => x }]), _ => x }]), _ => x }]), _ => x }]), _ => x }]), _ => x }]), _ => x }]), _ => x }]), _ => x }]), _ => x }]), _ => x }]), _ => x }]), _ => x }]), _ => x }]), _ => x }]), _ => x }]);\n}\n", "1\n"];
    }

    [Theory]
    [MemberData(nameof(OpenGenericDepth32Scaling))]
    public Task OpenGenericBinding_Depth32Scaling_ChecksWithinTimeBound(string name, string source, string expected)
    {
        _ = expected;
        return Round12SelfNaturalBranchTypeTests.CheckWithinTimeBoundAsync(source, name);
    }

    [Theory]
    [MemberData(nameof(OpenGenericDepth32Scaling))]
    public Task OpenGenericBinding_Depth32Scaling_AcceptsWithNativeParity(string name, string source, string expected)
    {
        _ = name;
        return Round12RuleWitness.AcceptAsync(source, expected);
    }
}
