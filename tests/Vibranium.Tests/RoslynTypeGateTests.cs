using System;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Vibranium.Analyzer;
using Vibranium.Cli;
using Vibranium.Frontend.Roslyn;
using Xunit;

namespace Vibranium.Tests;

public sealed class RoslynTypeGateTests
{
    [Theory]
    [InlineData("System.DayOfWeek d = System.DayOfWeek.Friday; _ = d; WriteLine(5);", "System.DayOfWeek")]
    [InlineData("using static global::System.DayOfWeek; _ = Friday; WriteLine(5);", "System.DayOfWeek")]
    [InlineData("using D = global::System.DayOfWeek; WriteLine(5);", "System.DayOfWeek")]
    [InlineData("using System.Runtime.CompilerServices; const MethodImplOptions K = MethodImplOptions.NoInlining; _ = K; WriteLine(5);", "System.Runtime.CompilerServices.MethodImplOptions")]
    [InlineData("_ = System.Math.PI; WriteLine(5);", "System.Math")]
    [InlineData("WriteLine(5); struct S { public System.Guid Value; }", "System.Guid")]
    [InlineData("WriteLine(5); static class K { public static System.DateTime F(System.DateTime x) => x; }", "System.DateTime")]
    [InlineData("WriteLine(5); static class K { public static System.TimeSpan P => System.TimeSpan.Zero; }", "System.TimeSpan")]
    [InlineData("WriteLine(5); static void F(System.Text.StringBuilder x) {}", "System.Text.StringBuilder")]
    [InlineData("WriteLine(5); struct S { public Box<Box<System.Collections.Generic.List<int>>> V; } struct Box<T> { public T Value; }", "System.Collections.Generic.List<T>")]
    [InlineData("_ = ((global::System.DayOfWeek)0); WriteLine(5);", "System.DayOfWeek")]
    [InlineData("_ = default(global::System.DayOfWeek); WriteLine(5);", "System.DayOfWeek")]
    [InlineData("_ = sizeof(global::System.DayOfWeek); WriteLine(5);", "System.DayOfWeek")]
    [InlineData("using static global::System.Diagnostics.CodeAnalysis.UnscopedRefAttribute; WriteLine(5);", "System.Diagnostics.CodeAnalysis.UnscopedRefAttribute")]
    [InlineData("WriteLine(5); static class K { public static void F(System.Diagnostics.CodeAnalysis.UnscopedRefAttribute x) {} }", "System.Diagnostics.CodeAnalysis.UnscopedRefAttribute")]
    [InlineData("WriteLine(5); static class K { public static void F(Option<System.Diagnostics.CodeAnalysis.UnscopedRefAttribute> x) {} }", "System.Diagnostics.CodeAnalysis.UnscopedRefAttribute")]
    [InlineData("_ = typeof(System.Guid); WriteLine(5);", "System.Guid")]
    [InlineData("_ = nameof(System.Guid); WriteLine(5);", "System.Guid")]
    [InlineData("WriteLine(5); [System.Obsolete(nameof(System.Guid))] sealed class K {}", "System.Guid")]
    [InlineData("WriteLine(5); static bool F(object x) => x is (System.Guid g);", "System.Guid")]
    [InlineData("WriteLine(5); static bool F(object x) { return x is System.Guid; }", "System.Guid")]
    [InlineData("WriteLine(5); static bool F(object x) => x switch { System.Guid => true, _ => false };", "System.Guid")]
    [InlineData("WriteLine(5); sealed class K : System.Collections.Generic.List<int> {}", "System.Collections.Generic.List<T>")]
    [InlineData("ReadOnlySpan<int> v = [7, 8]; WriteLine(v[System.Index.End]);", "System.Index")]
    [InlineData("using R = global::System.Range; WriteLine(5);", "System.Range")]
    [InlineData("WriteLine(5); static void F(System.IDisposable x) {}", "System.IDisposable")]
    [InlineData("using static global::System.IDisposable; WriteLine(5);", "System.IDisposable")]
    [InlineData("WriteLine(5); static class K { [return: LifetimeOf(nameof(System.Guid))] public static ref int F(ref int Guid) => ref Guid; }", "System.Guid")]
    [InlineData("WriteLine(5); static class K { [return: LifetimeOf(nameof(System.Math))] public static ref int F(ref int Math) => ref Math; }", "System.Math")]
    public async Task ExternalTypeIsRejectedByItsBoundIdentity(string source, string qualifiedType)
    {
        var (stage0, analyzer) = await CompileAsync(source);
        string message = $"Type '{qualifiedType}' is not supported in this position in Vibranium.";
        Assert.Contains(stage0, d => d.Id == "VIB000" && d.Message == message);
        Assert.Contains(analyzer, d => d.Id == "VIB000" && d.GetMessage() == message);
    }

    [Theory]
    [InlineData("WriteLine(0); static class C { public static void F(Option<System.Guid> value) {} }")]
    [InlineData("WriteLine(0); static class C { public static void F(System.Guid value) {} }")]
    [InlineData("WriteLine(5); static class K { public static void F(System.DateTime x) { } }")]
    [InlineData("WriteLine(5); static class K { public static void F(System.Guid x) { } }")]
    [InlineData("WriteLine(5); static class K { public static void F(System.TimeSpan x) { } }")]
    [InlineData("WriteLine(0); static class C { public static void F(System.TimeSpan value) {} }")]
    public async Task UnemittableExternalSignatureIsRejectedDuringCheck(string source)
    {
        var (stage0, analyzer) = await CompileAsync(source);
        Assert.Equal("VIB000", Assert.Single(stage0).Id);
        Assert.Equal("VIB000", Assert.Single(analyzer).Id);
    }

    [Theory]
    [InlineData("using System; WriteLine((int)E.Five); enum E : Int32 { Five = 5 }")]
    [InlineData("WriteLine((int)E.Five); enum E : global::System.Int32 { Five = 5 }")]
    [InlineData("using I = global::System.Int32; WriteLine((int)E.Five); enum E : I { Five = 5 }")]
    [InlineData("global::System.Int32 x = 2; global::System.Byte b = 3; global::System.String s = \"text\"; WriteLine(x + b); WriteLine(s);")]
    [InlineData("char x = 'x'; _ = x; WriteLine(5); struct S { public Box<char> Value; } struct Box<T> { public T Value; }")]
    [InlineData("ReadOnlySpan<int> v = [7, 8]; WriteLine(v[^1]); WriteLine(v[0..2].Length);")]
    [InlineData("using var r = new R(); sealed class R : global::System.IDisposable { public void Dispose() => WriteLine(7); }")]
    [InlineData("using D = global::System.IDisposable; WriteLine(5);")]
    [InlineData("using M = Vibranium.MutAttribute; var c = new C(1); c.Add(3); WriteLine(c.Value); sealed class C(int n) { public int Value = n; [M] public void Add(int d) { Value += d; } }")]
    [InlineData("using M = global::Vibranium.MutAttribute; var c = new C(1); c.Add(3); WriteLine(c.Value); sealed class C(int n) { public int Value = n; [M] public void Add(int d) { Value += d; } }")]
    [InlineData("My.Guid x = default; WriteLine(x.Value); namespace My { public struct Guid { public int Value; } }")]
    [InlineData("System.Console.WriteLine(5);")]
    [InlineData("ReadOnlySpan<byte> a = \"abc\"u8; ReadOnlySpan<byte> b = \"b\"u8; WriteLine(a.IndexOf(b));")]
    [InlineData("ReadOnlySpan<byte> a = \"abc\"u8; ReadOnlySpan<byte> b = \"b\"u8; WriteLine(System.MemoryExtensions.IndexOf<byte>(a, b));")]
    [InlineData("using M = global::System.MemoryExtensions; ReadOnlySpan<byte> a = \"abc\"u8; ReadOnlySpan<byte> b = \"b\"u8; WriteLine(M.IndexOf<byte>(a, b));")]
    [InlineData("using static global::System.MemoryExtensions; WriteLine(5);")]
    public async Task NamedTypeGatePreservesAllowedUses(string source)
    {
        var (stage0, analyzer) = await CompileAsync(source);
        Assert.Empty(stage0);
        Assert.Empty(analyzer);
    }

    [Fact]
    public Task LinearClassBaseAliasMatchesClrOnNativeBackends() => Round11AuditAssertions.AssertDifferential(
        "using D = System.IDisposable; using var r = new R(); sealed class R : D { public void Dispose() => WriteLine(5); }", "5\n");

    [Theory]
    [InlineData("D value; WriteLine(5);")]
    [InlineData("WriteLine(5); static class K { public static void F(D value) {} }")]
    [InlineData("WriteLine(5); struct S { public D Value; }")]
    [InlineData("WriteLine(5); static class K { public static D Value { get; set; } }")]
    [InlineData("WriteLine(5); static class K { public static D F() => default!; }")]
    [InlineData("WriteLine(5); struct S { public Box<D> Value; } struct Box<T> { public T Value; }")]
    [InlineData("WriteLine(5); static class K { public static int F<T>() where T : D => 1; }")]
    [InlineData("WriteLine(5); sealed class C<T> where T : D {}")]
    [InlineData("WriteLine(5); interface I : D {}")]
    [InlineData("WriteLine(5); class C {} static class K { public static void F(C x) { _ = (D)x; } }")]
    [InlineData("WriteLine(5); class C {} static class K { public static void F(C x) { _ = x as D; } }")]
    [InlineData("WriteLine(5); class C {} static class K { public static bool F(C x) => x is D; }")]
    [InlineData("WriteLine(5); class C {} static class K { public static bool F(C x) => x is D d; }")]
    [InlineData("_ = typeof(D); WriteLine(5);")]
    [InlineData("_ = nameof(D); WriteLine(5);")]
    [InlineData("_ = default(D); WriteLine(5);")]
    [InlineData("WriteLine(5); [System.Obsolete(nameof(D))] sealed class C {}")]
    public async Task RestrictedAliasUseIsRejectedAtTheBoundUse(string body)
    {
        const string directive = "using D = global::System.IDisposable; ";
        // The generic-argument gate already emits the canonical by-symbol VIB000 for interfaces.
        string message = body.Contains("Box<D>", StringComparison.Ordinal)
            ? "Type argument 'System.IDisposable' is banned in Vibranium."
            : "Type 'System.IDisposable' is not supported in this position in Vibranium.";
        var (stage0, analyzer) = await CompileAsync(directive + body);
        var stage0Type = Assert.Single(stage0, d => d.Id == "VIB000" && d.Message == message);
        var analyzerType = Assert.Single(analyzer, d => d.Id == "VIB000" && d.GetMessage() == message);
        int expected = directive.Length + body.IndexOf('D');
        Assert.Equal(expected, stage0Type.Span.Start);
        Assert.Equal(expected, analyzerType.Location.SourceSpan.Start);
    }

    [Fact]
    public async Task RestrictedAliasDoesNotPermitAnIDisposableStructBase()
    {
        const string source = "using D = System.IDisposable; WriteLine(5); struct S : D { public void Dispose() {} }";
        var (stage0, analyzer) = await CompileAsync(source);
        Assert.Equal("VIB000", Assert.Single(stage0).Id);
        Assert.Equal("VIB000", Assert.Single(analyzer).Id);
    }

    [Theory]
    [InlineData("null", false)]
    [InlineData("null!", false)]
    [InlineData("default", false)]
    [InlineData("default!", false)]
    [InlineData("((null))", false)]
    [InlineData("\"x\", null", false)]
    [InlineData("null", true)]
    [InlineData("default!", true)]
    [InlineData("\"x\", (null!)", true)]
    public async Task NullLifetimeIsVib008RatherThanAnException(string arguments, bool local)
    {
        string source = "int a = 1; int b = 2; ref int r = ref " + (local ? "" : "K.") + "Pick(ref a, ref b); r = 9; WriteLine(a);";
        string attribute = $"[return: LifetimeOf({arguments})] ";
        const string signature = "static ref int Pick(ref int x, ref int y)";
        source += local ? $"{attribute}{signature} {{ return ref x; }}" : $"static class K {{ {attribute}public {signature} => ref x; }}";

        var (stage0, analyzer) = await CompileAsync(source);
        Assert.Equal(new[] { "VIB008" }, stage0.Select(d => d.Id).Distinct());
        Assert.Equal(new[] { "VIB008" }, analyzer.Select(d => d.Id).Distinct());
    }

    [Theory]
    [InlineData("null")]
    [InlineData("null!")]
    [InlineData("default")]
    [InlineData("default!")]
    [InlineData("(string[])null!")]
    [InlineData("(string)null!")]
    public async Task NullLifetimeRecoveryPreservesRealLocalOwnerEscape(string form)
    {
        var (stage0, analyzer) = await CompileAsync($$"""
            WriteLine(5);
            sealed class Owner { public int Value = 5; }
            static class K
            {
                [return: LifetimeOf({{form}})]
                public static ref int Escape(ref int x, ref int y)
                {
                    var local = new Owner();
                    return ref local.Value;
                }
            }
            """);
        // The owned local also has a definite-assignment diagnostic. Keep
        // the exact set pinned so null and default cannot diverge.
        string[] expected = ["VIB001", "VIB007", "VIB008"];
        Assert.Equal(expected, stage0.Select(d => d.Id).Distinct().Order(StringComparer.Ordinal));
        Assert.Equal(expected, analyzer.Select(d => d.Id).Distinct().Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("[LifetimeOf(7)] public static ref int F(ref int x) => ref x;")]
    [InlineData("[return: LifetimeOf(7)] public static ref int F(ref int x) => ref x;")]
    [InlineData("[Mut(1)] public void F() {}")]
    [InlineData("[return: Mut] public int F() => 5;")]
    [InlineData("[System.Diagnostics.CodeAnalysis.UnscopedRef(1)] public ref int F() => ref x;")]
    [InlineData("public int F([System.Diagnostics.CodeAnalysis.UnscopedRef] int x) => x;")]
    public async Task InvalidCSharpAttributeApplicationDoesNotCrashAnalyzer(string declaration)
    {
        var (_, analyzer) = await CompileAsync("WriteLine(5); struct K { int x; " + declaration + " }", validCSharp: false);
        Assert.DoesNotContain(analyzer, d => d.Id == "AD0001");
    }

    public static TheoryData<string, string, string?> LifetimeArgumentCases()
    {
        var data = new TheoryData<string, string, string?>();
        foreach (string target in new[] { "method", "local", "getter", "parameter" })
        {
            data.Add(target, "literal", null);
            data.Add(target, "paren-literal", null);
            data.Add(target, "const", null);
            foreach (string form in new[] { "null", "null!", "default", "default!", "(string[])null!", "((string)null)" })
                data.Add(target, form, "VIB008");
            foreach (string form in new[] { "nameof", "concat", "array", "interpolation" })
                data.Add(target, form, "VIB000");
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(LifetimeArgumentCases))]
    public async Task LifetimeArgumentPolicyAppliesOnEveryTarget(string target, string form, string? expected)
    {
        string name = target == "getter" ? "this" : "x";
        string expr = form switch
        {
            "literal" => $"\"{name}\"",
            "paren-literal" => $"((\"{name}\"))",
            "const" => "Key",
            "nameof" => target == "getter" ? "nameof(Key)" : "nameof(x)",
            "concat" => $"\"\" + \"{name}\"",
            "array" => $"new string[] {{ \"{name}\" }}",
            "interpolation" => $"$\"{{\"{name}\"}}\"",
            _ => form,
        };
        string returnAttribute = $"[return: LifetimeOf({expr})]";
        string source = target switch
        {
            "method" => $"WriteLine(5); static class K {{ const string Key = \"x\"; {returnAttribute} public static ref int F(ref int x) => ref x; }}",
            "local" => $"const string Key = \"x\"; WriteLine(5); {returnAttribute} static ref int F(ref int x) {{ return ref x; }}",
            "getter" => $"WriteLine(5); sealed class K {{ const string Key = \"this\"; int x = 5; public ref readonly int P {{ {returnAttribute} get => ref x; }} }}",
            _ => $"WriteLine(5); static class K {{ const string Key = \"x\"; public static ref int F([LifetimeOf({expr})] ref int x) => ref x; }}",
        };
        var (stage0, analyzer) = await CompileAsync(source);
        static bool IsArgumentDiagnostic(string message) => message is
            "A lifetime name cannot be null in Vibranium." or
            "LifetimeOf arguments must be string literals or constant string names in Vibranium.";
        string[] expectedArgumentIds = expected is null ? [] : [expected];
        Assert.Equal(expectedArgumentIds, stage0.Where(d => IsArgumentDiagnostic(d.Message)).Select(d => d.Id));
        Assert.Equal(expectedArgumentIds, analyzer.Where(d => IsArgumentDiagnostic(d.GetMessage())).Select(d => d.Id));
        if (expected != "VIB008")
        {
            Assert.DoesNotContain(stage0, d => d.Id == "VIB008");
            Assert.DoesNotContain(analyzer, d => d.Id == "VIB008");
        }
        if (target == "parameter")
        {
            Assert.Contains(stage0, d => d.Id == "VIB000" && d.Message.Contains("only supported as", StringComparison.Ordinal));
            Assert.Contains(analyzer, d => d.Id == "VIB000" && d.GetMessage().Contains("only supported as", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void SdkInjectedBootstrapDoesNotCountAsUserDeclaredType()
    {
        var (exit, output) = BuildSdkProject("using static Vibranium.Internal.VibraniumAppBootstrap; WriteLine(1);");
        Assert.NotEqual(0, exit);
        Assert.DoesNotContain("error CS", output, StringComparison.Ordinal);
        Assert.DoesNotContain("AD0001", output, StringComparison.Ordinal);
        Assert.Contains("error VIB000: Type 'Vibranium.Internal.VibraniumAppBootstrap' is not supported in this position", output, StringComparison.Ordinal);
    }

    // Builds Program.cs as a real SDK Exe project with the app profile, Vibranium.Core and the live analyzer.
    private static (int Exit, string Output) BuildSdkProject(string source)
    {
        string temp = Path.Combine(Path.GetTempPath(), $"vibranium-type-gate-sdk-{Guid.NewGuid():N}");
        Directory.CreateDirectory(temp);
        try
        {
            string props = System.Security.SecurityElement.Escape(Path.Combine(Round11AuditAssertions.RepoRoot, "Vibranium.App.props"))!;
            string core = System.Security.SecurityElement.Escape(typeof(Vibranium.Option<>).Assembly.Location)!;
            string analyzers = string.Concat(new[]
            {
                typeof(VibraniumDiagnosticAnalyzer).Assembly.Location,
                typeof(VibraniumFrontend).Assembly.Location,
                typeof(Vibranium.Analysis.BorrowAndMoveAnalyzer).Assembly.Location,
                typeof(Vibranium.Compiler.Core.MirModule).Assembly.Location,
            }.Select(path => $"<Analyzer Include=\"{System.Security.SecurityElement.Escape(path)}\" />"));
            string project = Path.Combine(temp, "Profile.csproj");
            File.WriteAllText(project, $"""
                <Project Sdk="Microsoft.NET.Sdk">
                <PropertyGroup><OutputType>Exe</OutputType></PropertyGroup>
                <Import Project="{props}" />
                <ItemGroup><Reference Include="Vibranium.Core"><HintPath>{core}</HintPath></Reference>{analyzers}</ItemGroup>
                </Project>
                """);
            File.WriteAllText(Path.Combine(temp, "Program.cs"), source);
            var build = Round11AuditAssertions.Run(Round11AuditAssertions.DotnetExe,
                "build", "--disable-build-servers", project, "--nologo");
            return (build.Exit, build.Out + build.Err);
        }
        finally
        {
            Directory.Delete(temp, recursive: true);
        }
    }

    private const string MetadataNullName = "Microsoft.VisualBasic.Constants.vbNullString";
    private const string UserNullName = "Names.Missing";
    private const string UserNullDeclaration = "static class Names { public const string? Missing = null; }";
    private const string CutMessage = "Constant conditions, guards and switch selectors are not supported in Vibranium v0.2; only while (true), do ... while (true) and for (;;) may use a constant condition.";
    private const string NullNameMessage = "A lifetime name cannot be null in Vibranium.";

    public static TheoryData<string, string, string> RejectedLifetimeArgumentNestedSyntaxCases()
    {
        var data = new TheoryData<string, string, string>();
        foreach (string target in new[] { "method", "local", "getter" })
        {
            data.Add(target, "\"x\"!", "\"x\"!");
            data.Add(target, "Key!", "Key!");
            data.Add(target, "(\"x\")!", "(\"x\")!");
            data.Add(target, "\"x\" + null", "null");
            data.Add(target, "nameof(x) + null", "null");
            data.Add(target, "\"x\" + default(string)", "default(string)");
            data.Add(target, "[\"x\", null!]", "null!|null");
            data.Add(target, "new string[] { \"x\", null! }", "null!|null");
            data.Add(target, "[\"x\"]", "");
            data.Add(target, "new[] { \"x\" }", "");
            data.Add(target, "new string[0]", "");
            data.Add(target, "true ? \"x\" : \"y\"", "");
            data.Add(target, "(string)\"x\"", "");
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(RejectedLifetimeArgumentNestedSyntaxCases))]
    public async Task RejectedLifetimeArgumentsPreserveIndependentNullDiagnostics(string target, string expression, string nested)
    {
        string attribute = $"[return: LifetimeOf({expression})]";
        // Use value returns where the rejected name is also incompatible with
        // the return provenance (no receiver name or an empty params array).
        bool noProvenance = expression == "new string[0]";
        string source = target switch
        {
            "method" when noProvenance => $"WriteLine(5); static class K {{ {attribute} public static int F(int x) => x; }}",
            "local" when noProvenance => $"WriteLine(5); {attribute} static int F(int x) {{ return x; }}",
            "method" => $"WriteLine(5); static class K {{ const string Key = \"x\"; {attribute} public static ref int F(ref int x) => ref x; }}",
            "local" => $"const string Key = \"x\"; WriteLine(5); {attribute} static ref int F(ref int x) {{ return ref x; }}",
            _ => $"WriteLine(5); sealed class K {{ const string Key = \"this\"; int x = 5; public int P {{ {attribute} get => x; }} }}",
        };
        var (stage0, analyzer) = await CompileAsync(source);
        string[] expected = nested.Length == 0 ? ["VIB000"] : ["VIB000", "VIB008"];
        Assert.Equal(expected, stage0.Select(d => d.Id).Distinct().Order(StringComparer.Ordinal));
        Assert.Equal(expected, analyzer.Select(d => d.Id).Distinct().Order(StringComparer.Ordinal));
        int argumentStart = source.IndexOf(attribute, StringComparison.Ordinal) + "[return: LifetimeOf(".Length;
        foreach (string text in nested.Split('|', StringSplitOptions.RemoveEmptyEntries))
        {
            int start = argumentStart + expression.IndexOf(text, StringComparison.Ordinal);
            Assert.Contains(stage0, d => d.Id == "VIB008" && d.Span.Start == start && d.Span.Length == text.Length);
            Assert.Contains(analyzer, d => d.Id == "VIB008" &&
                d.Location.SourceSpan.Start == start && d.Location.SourceSpan.Length == text.Length);
        }
    }

    public static TheoryData<string, string, string, bool> NestedLifetimeNullCutCases()
    {
        var data = new TheoryData<string, string, string, bool>();
        foreach (string target in new[] { "method", "local", "getter" })
        foreach (bool cut in new[] { false, true })
        {
            data.Add(target, "\"x\" + null", "null", cut);
            data.Add(target, "\"x\"!", "\"x\"!", cut);
            data.Add(target, "Key!", "Key!", cut);
            data.Add(target, "[\"x\", null!]", "null!|null", cut);
            data.Add(target, "new string[] { \"x\", null! }", "null!|null", cut);
            data.Add(target, "\"x\" + default(string)", "default(string)", cut);
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(NestedLifetimeNullCutCases))]
    public async Task NestedLifetimeNullDiagnosticsAreIndependentOfBodyCuts(string target, string expression, string nested, bool cut)
    {
        string attribute = $"[return: LifetimeOf({expression})]";
        // Deliberately place a separate body null inside the cut, to prove that
        // rescuing attribute VIB008s does not revive any ordinary body analysis.
        const string cutPrefix = "string? ordinary = null; _ = ordinary; if (true) ";
        string refBody = "{ " + (cut ? cutPrefix + "return ref x; " : "") + "return ref x; }";
        string valueBody = "{ " + (cut ? cutPrefix + "return x; " : "") + "return x; }";
        string source = target switch
        {
            "method" => $"WriteLine(5); static class K {{ const string Key = \"x\"; {attribute} public static ref int F(ref int x) {refBody} }}",
            "local" => $"const string Key = \"x\"; WriteLine(5); {attribute} static ref int F(ref int x) {refBody}",
            _ => $"WriteLine(5); sealed class K {{ const string Key = \"this\"; int x = 5; public int P {{ {attribute} get {valueBody} }} }}",
        };
        var (stage0, analyzer) = await CompileAsync(source);
        Assert.Equal(new[] { "VIB000", "VIB008" }, stage0.Select(d => d.Id).Distinct().Order(StringComparer.Ordinal));
        Assert.Equal(new[] { "VIB000", "VIB008" }, analyzer.Select(d => d.Id).Distinct().Order(StringComparer.Ordinal));

        string[] operands = nested.Split('|');
        int argumentStart = source.IndexOf(attribute, StringComparison.Ordinal) + "[return: LifetimeOf(".Length;
        var expectedSpans = operands.Select(text => (argumentStart + expression.IndexOf(text, StringComparison.Ordinal), text.Length)).OrderBy(span => span.Item2).ToArray();
        Assert.Equal(expectedSpans, stage0.Where(d => d.Id == "VIB008").Select(d => (d.Span.Start, d.Span.Length)).OrderBy(span => span.Length));
        Assert.Equal(expectedSpans, analyzer.Where(d => d.Id == "VIB008")
            .Select(d => (d.Location.SourceSpan.Start, d.Location.SourceSpan.Length)).OrderBy(span => span.Length));

        if (cut)
        {
            AssertConstantConditionCutAtFirstTrue(source, stage0, analyzer);
            Assert.Equal(operands.Length + 1, stage0.Length);
            Assert.Equal(operands.Length + 1, analyzer.Length);
        }
    }

    [Theory]
    [InlineData("true ? \"x\" : null", false, false, false)]
    [InlineData("false ? null : \"x\"", false, false, false)]
    [InlineData("false ? \"x\" : null", false, false, true)]
    [InlineData("(false ? \"x\" : null)", false, false, true)]
    [InlineData("true ? \"x\" : null", true, false, false)]
    [InlineData("(true ? \"x\" : null) + null", true, true, false)]
    public async Task LifetimeNullInsideItsOwnCutIsNotRescued(string expression, bool bodyCut, bool outerNull, bool nullName)
    {
        string body = bodyCut ? "{ if (true) return ref x; return ref x; }" : "=> ref x;";
        string source = $"WriteLine(5); static class K {{ [return: LifetimeOf({expression})] public static ref int F(ref int x) {body} }}";
        var (stage0, analyzer) = await CompileAsync(source);
        int argument = source.IndexOf("LifetimeOf(", StringComparison.Ordinal) + "LifetimeOf(".Length;
        int condition = argument + (expression.StartsWith('(') ? 1 : 0);
        Assert.Equal(condition, Assert.Single(stage0, d => d.Id == "VIB000" && d.Message == CutMessage).Span.Start);
        Assert.Equal(condition, Assert.Single(analyzer, d => d.Id == "VIB000" && d.GetMessage() == CutMessage).Location.SourceSpan.Start);
        Assert.Equal(outerNull || nullName ? 2 : 1, stage0.Length);
        Assert.Equal(outerNull || nullName ? 2 : 1, analyzer.Length);
        if (nullName)
        {
            var stage0Null = Assert.Single(stage0, d => d.Id == "VIB008");
            var analyzerNull = Assert.Single(analyzer, d => d.Id == "VIB008");
            Assert.Equal("A lifetime name cannot be null in Vibranium.", stage0Null.Message);
            Assert.Equal(stage0Null.Message, analyzerNull.GetMessage());
            Assert.Equal((argument, expression.Length), (stage0Null.Span.Start, stage0Null.Span.Length));
            Assert.Equal((argument, expression.Length), (analyzerNull.Location.SourceSpan.Start, analyzerNull.Location.SourceSpan.Length));
        }
        else if (outerNull)
        {
            int outer = argument + expression.LastIndexOf("null", StringComparison.Ordinal);
            var stage0Null = Assert.Single(stage0, d => d.Id == "VIB008");
            var analyzerNull = Assert.Single(analyzer, d => d.Id == "VIB008");
            Assert.Equal((outer, 4), (stage0Null.Span.Start, stage0Null.Span.Length));
            Assert.Equal((outer, 4), (analyzerNull.Location.SourceSpan.Start, analyzerNull.Location.SourceSpan.Length));
        }
    }

    [Theory]
    [InlineData(MetadataNullName, true)]
    [InlineData(MetadataNullName + "!", true)]
    [InlineData("((" + MetadataNullName + "))", true)]
    [InlineData("((" + MetadataNullName + "!))", true)]
    [InlineData(UserNullName, false)]
    [InlineData(UserNullName + "!", false)]
    [InlineData("((" + UserNullName + "))", false)]
    [InlineData("((" + UserNullName + "!))", false)]
    public async Task BoundNullLifetimeConstantsIgnoreNullableSuppressionAndParentheses(string expression, bool metadata)
    {
        string source = $"WriteLine(5); static class K {{ [return: LifetimeOf({expression})] public static ref int F(ref int x) => ref x; }}";
        if (!metadata) source += UserNullDeclaration;
        var (stage0, analyzer) = await CompileAsync(source);
        AssertNullNameAtArgument(source, stage0, analyzer);
        if (metadata)
        {
            const string ownerMessage = "Type 'Microsoft.VisualBasic.Constants' is not supported in this position in Vibranium.";
            Assert.Contains(stage0, d => d.Id == "VIB000" && d.Message == ownerMessage);
            Assert.Contains(analyzer, d => d.Id == "VIB000" && d.GetMessage() == ownerMessage);
            Assert.Equal(new[] { "VIB000", "VIB008" }, stage0.Select(d => d.Id).Distinct().Order(StringComparer.Ordinal));
        }
    }

    [Theory]
    [InlineData("null")]
    [InlineData("null!")]
    [InlineData("default")]
    [InlineData("default!")]
    [InlineData("(string)null!")]
    [InlineData("default(string)")]
    [InlineData(MetadataNullName)]
    [InlineData("((" + MetadataNullName + "!))")]
    [InlineData(UserNullName)]
    [InlineData("((" + UserNullName + "!))")]
    public async Task NullLifetimeArgumentIsCheckedEvenWhenTheBodyIsCut(string expression)
    {
        string source = $"WriteLine(5); static class K {{ [return: LifetimeOf({expression})] public static ref int F(ref int x) {{ if (true) return ref x; return ref x; }} }}";
        if (expression.Contains(UserNullName, StringComparison.Ordinal)) source += UserNullDeclaration;
        var (stage0, analyzer) = await CompileAsync(source);
        AssertNullNameAtArgument(source, stage0, analyzer);
        AssertConstantConditionCutAtFirstTrue(source, stage0, analyzer);
        Assert.Equal(new[] { "VIB000", "VIB008" }, stage0.Select(d => d.Id).Distinct().Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("WriteLine(5); [return: LifetimeOf(null!)] static ref int F(ref int x) { if (true) return ref x; return ref x; }")]
    [InlineData("WriteLine(5); sealed class K { int x = 5; public ref readonly int P { [return: LifetimeOf(default!)] get { if (true) return ref x; return ref x; } } }")]
    public async Task NullLifetimeOnALocalFunctionOrGetterSurvivesItsBodyCut(string source)
    {
        var (stage0, analyzer) = await CompileAsync(source);
        AssertNullNameAtArgument(source, stage0, analyzer);
        AssertConstantConditionCutAtFirstTrue(source, stage0, analyzer);
    }

    [Fact]
    public async Task CutStillSuppressesOrdinaryNullSafetyDiagnosticsAtOtherSpans()
    {
        const string body = "{ string? ordinary = null; _ = ordinary; if (true) return ref x; if (true) return ref x; return ref x; }";
        const string prefix = "WriteLine(5); static class K { [return: LifetimeOf(null)] public static ref int F(ref int x) ";
        string source = prefix + body + " }";
        var (stage0, analyzer) = await CompileAsync(source);
        AssertNullNameAtArgument(source, stage0, analyzer);
        AssertConstantConditionCutAtFirstTrue(source, stage0, analyzer);
        Assert.Equal(2, stage0.Length);
        Assert.Equal(2, analyzer.Length);

        string noCut = prefix + "{ string? ordinary = null; _ = ordinary; return ref x; } }";
        int ordinaryNull = noCut.IndexOf("null;", StringComparison.Ordinal);
        var (ordinaryStage0, ordinaryAnalyzer) = await CompileAsync(noCut);
        Assert.Contains(ordinaryStage0, d => d.Id == "VIB008" && d.Span.Start == ordinaryNull);
        Assert.Contains(ordinaryAnalyzer, d => d.Id == "VIB008" && d.Location.SourceSpan.Start == ordinaryNull);
    }

    private static void AssertNullNameAtArgument(
        string source, Vibranium.Compiler.Core.VibraniumDiagnostic[] stage0, ImmutableArray<Diagnostic> analyzer)
    {
        int start = source.IndexOf("LifetimeOf(", StringComparison.Ordinal) + "LifetimeOf(".Length;
        Assert.Equal(start, Assert.Single(stage0, d => d.Id == "VIB008" && d.Message == NullNameMessage).Span.Start);
        Assert.Equal(start, Assert.Single(analyzer, d => d.Id == "VIB008" && d.GetMessage() == NullNameMessage).Location.SourceSpan.Start);
    }

    private static void AssertConstantConditionCutAtFirstTrue(
        string source, Vibranium.Compiler.Core.VibraniumDiagnostic[] stage0, ImmutableArray<Diagnostic> analyzer)
    {
        int start = source.IndexOf("true", StringComparison.Ordinal);
        Assert.Equal(start, Assert.Single(stage0, d => d.Id == "VIB000" && d.Message == CutMessage).Span.Start);
        Assert.Equal(start, Assert.Single(analyzer, d => d.Id == "VIB000" && d.GetMessage() == CutMessage).Location.SourceSpan.Start);
    }

    [Theory]
    [InlineData("using UR=System.Diagnostics.CodeAnalysis.UnscopedRefAttribute;var s=new S();s.Get()=7;WriteLine(s.Value);struct S{public int Value;[UR] public ref int Get()=>ref Value;}", "System.Diagnostics.CodeAnalysis.UnscopedRefAttribute", "")]
    [InlineData("using A = global::System.Diagnostics.CodeAnalysis.UnscopedRefAttribute; WriteLine(5); struct S { public Box<A> Value; } struct Box<T> { public T Value; }", "System.Diagnostics.CodeAnalysis.UnscopedRefAttribute", "A>")]
    [InlineData("using A = global::System.Diagnostics.CodeAnalysis.UnscopedRefAttribute; A value; WriteLine(5);", "System.Diagnostics.CodeAnalysis.UnscopedRefAttribute", "A value")]
    [InlineData("using A = global::System.Diagnostics.CodeAnalysis.UnscopedRefAttribute; WriteLine(5); namespace N { using static A; }", "System.Diagnostics.CodeAnalysis.UnscopedRefAttribute", "A; }")]
    [InlineData("using A = global::System.ObsoleteAttribute; WriteLine(5);", "System.ObsoleteAttribute", "global::System.ObsoleteAttribute")]
    [InlineData("using A = Vibranium.NativeAttribute; WriteLine(5);", "Vibranium.NativeAttribute", "Vibranium.NativeAttribute")]
    [InlineData("using A = global::Vibranium.NativeAttribute; WriteLine(5);", "Vibranium.NativeAttribute", "global::Vibranium.NativeAttribute")]
    [InlineData("using Vibranium; WriteLine(5); namespace N { using A = NativeAttribute; }", "Vibranium.NativeAttribute", "NativeAttribute")]
    [InlineData("using A = global::Vibranium.MutAttribute; using B = global::Vibranium.LifetimeOfAttribute; using C = global::System.Diagnostics.CodeAnalysis.UnscopedRefAttribute; WriteLine(5);", "", "")]
    [InlineData("using A = global::System.DayOfWeek; WriteLine(5);", "System.DayOfWeek", "global::System.DayOfWeek")]
    [InlineData("using A = global::System.Math; WriteLine(5);", "System.Math", "global::System.Math")]
    [InlineData("using A = global::System.MemoryExtensions; ReadOnlySpan<byte> a = \"abc\"u8; ReadOnlySpan<byte> b = \"b\"u8; WriteLine(A.IndexOf<byte>(a, b));", "System.MemoryExtensions", "")]
    [InlineData("using L = global::Vibranium.LifetimeOfAttribute; int a = 5; ref int r = ref K.F(ref a); WriteLine(r); static class K { [return: L(\"x\")] public static ref int F(ref int x) => ref x; }", "Vibranium.LifetimeOfAttribute", "")]
    public async Task AliasesAreJudgedAtTheirBoundDeclarationOrUse(string source, string type, string rejectedText)
    {
        var (stage0, analyzer) = await CompileAsync(source);
        if (rejectedText.Length == 0)
        {
            Assert.Empty(stage0);
            Assert.Empty(analyzer);
            return;
        }

        Assert.All(stage0, d => Assert.Equal("VIB000", d.Id));
        Assert.All(analyzer, d => Assert.Equal("VIB000", d.Id));
        string message = $"Type '{type}' is not supported in this position in Vibranium.";
        int start = source.IndexOf(rejectedText, StringComparison.Ordinal);
        Assert.Equal(start, Assert.Single(stage0, d => d.Message == message).Span.Start);
        Assert.Equal(start, Assert.Single(analyzer, d => d.GetMessage() == message).Location.SourceSpan.Start);
    }

    // N81: an alias of NativeAttribute is rejected at its directive, and an application
    // through the alias is still rejected by symbol (the alias spelling grants nothing).
    [Theory]
    [InlineData("using A = Vibranium.NativeAttribute; WriteLine(5); static class K { [A(\"__vib_sys_close\")] public static int F() => 0; }", "Vibranium.NativeAttribute")]
    [InlineData("using A = global::Vibranium.NativeAttribute; WriteLine(5); static class K { [A(\"__vib_sys_close\")] public static int F() => 0; }", "global::Vibranium.NativeAttribute")]
    [InlineData("using Vibranium; WriteLine(5); namespace N { using A = NativeAttribute; static class K { [A(\"__vib_sys_close\")] public static int F() => 0; } }", "NativeAttribute")]
    [InlineData("using A = Vibranium.NativeAttribute; WriteLine(5); [A(\"__vib_sys_close\")] static int G() => 0;", "Vibranium.NativeAttribute")]
    public async Task NativeAttributeAliasIsRejectedAtTheDirectiveAndAtItsApplication(string source, string target)
    {
        var (stage0, analyzer) = await CompileAsync(source);
        const string aliasMessage = "Type 'Vibranium.NativeAttribute' is not supported in this position in Vibranium.";
        const string applicationMessage = "'[Native]' is only valid on Vibranium.Std.Sys catalog methods.";
        Assert.All(stage0, d => Assert.Equal("VIB000", d.Id));
        Assert.All(analyzer, d => Assert.Equal("VIB000", d.Id));
        int directive = source.IndexOf(target, StringComparison.Ordinal);
        int application = source.IndexOf("A(\"__vib_sys_close\")", StringComparison.Ordinal);
        Assert.Equal(directive, Assert.Single(stage0, d => d.Message == aliasMessage).Span.Start);
        Assert.Equal(directive, Assert.Single(analyzer, d => d.GetMessage() == aliasMessage).Location.SourceSpan.Start);
        Assert.Contains(stage0, d => d.Message == applicationMessage && d.Span.Start == application);
        Assert.Contains(analyzer, d => d.GetMessage() == applicationMessage && d.Location.SourceSpan.Start == application);
    }

    // A real SDK build (live Vibranium.Analyzer through MSBuild) must agree with the in-process pair.
    [Fact]
    public void RealSdkBuildAcceptsApprovedAliases()
    {
        var (exit, output) = BuildSdkProject("""
            using D = System.IDisposable;
            using M = Vibranium.MutAttribute;
            using var r = new R();
            var c = new C(1);
            c.Add(3);
            WriteLine(c.Value);
            sealed class R : D { public void Dispose() => WriteLine(5); }
            sealed class C(int n) { public int Value = n; [M] public void Add(int d) { Value += d; } }
            """);
        Assert.True(exit == 0, output);
        Assert.DoesNotContain("error ", output, StringComparison.Ordinal);
        Assert.DoesNotContain("AD0001", output, StringComparison.Ordinal);
    }

    [Fact]
    public void RealSdkBuildRejectsNativeAndFrameworkAliasesAtTheirUse()
    {
        var (exit, output) = BuildSdkProject("""
            using A = Vibranium.NativeAttribute;
            using G = global::Vibranium.NativeAttribute;
            using S = System.Text.StringBuilder;
            using D = System.IDisposable;
            WriteLine(1);
            static class K { public static void Take(D value) { } }
            """);
        Assert.NotEqual(0, exit);
        Assert.DoesNotContain("error CS", output, StringComparison.Ordinal);
        Assert.DoesNotContain("AD0001", output, StringComparison.Ordinal);
        const string tail = "is not supported in this position in Vibranium.";
        Assert.Contains($"Program.cs(1,11): error VIB000: Type 'Vibranium.NativeAttribute' {tail}", output, StringComparison.Ordinal);
        Assert.Contains($"Program.cs(2,11): error VIB000: Type 'Vibranium.NativeAttribute' {tail}", output, StringComparison.Ordinal);
        Assert.Contains($"Program.cs(3,11): error VIB000: Type 'System.Text.StringBuilder' {tail}", output, StringComparison.Ordinal);
        Assert.Contains($"Program.cs(6,42): error VIB000: Type 'System.IDisposable' {tail}", output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Env.cs", "using static global::Vibranium.Std.Sys; WriteLine(5);")]
    [InlineData("Program.cs", "WriteLine(5); namespace Vibranium.Std { using static global::Vibranium.Std.Sys; }")]
    public async Task UserSourceCannotBorrowStdNamedTypePermissions(string fileName, string source)
    {
        var (stage0, analyzer) = await CompileAsync(source, fileName: fileName);
        const string message = "Type 'Vibranium.Std.Sys' is not supported in this position in Vibranium.";
        Assert.Equal(message, Assert.Single(stage0, d => d.Id == "VIB000").Message);
        Assert.Equal(message, Assert.Single(analyzer, d => d.Id == "VIB000").GetMessage());
    }

    // Check this type-admission rule in isolation from unrelated ownership diagnostics.
    [Theory]
    [InlineData("global::Vibranium.Err<int> value; WriteLine(5);", "Vibranium.Err<E>", true)]
    [InlineData("Option<global::Vibranium.Err<int>> value; WriteLine(5);", "Vibranium.Err<E>", true)]
    [InlineData("using R = global::Vibranium.Io; WriteLine(5);", "Vibranium.Io", true)]
    [InlineData("using static global::Vibranium.Io; return 0;", "Vibranium.Io", true)]
    [InlineData("global::Vibranium.LifetimeOfAttribute value; WriteLine(5);", "Vibranium.LifetimeOfAttribute", false)]
    [InlineData("Option<global::Vibranium.LifetimeOfAttribute> value; WriteLine(5);", "Vibranium.LifetimeOfAttribute", false)]
    [InlineData("using A = global::Vibranium.LifetimeOfAttribute; WriteLine(5);", "Vibranium.LifetimeOfAttribute", true)]
    [InlineData("using static global::Vibranium.LifetimeOfAttribute; WriteLine(5);", "Vibranium.LifetimeOfAttribute", false)]
    [InlineData("global::Vibranium.MutAttribute value; WriteLine(5);", "Vibranium.MutAttribute", false)]
    [InlineData("Option<global::Vibranium.MutAttribute> value; WriteLine(5);", "Vibranium.MutAttribute", false)]
    [InlineData("using A = global::Vibranium.MutAttribute; WriteLine(5);", "Vibranium.MutAttribute", true)]
    [InlineData("using static global::Vibranium.MutAttribute; WriteLine(5);", "Vibranium.MutAttribute", false)]
    [InlineData("global::Vibranium.NativeAttribute value; WriteLine(5);", "Vibranium.NativeAttribute", false)]
    [InlineData("Option<global::Vibranium.NativeAttribute> value; WriteLine(5);", "Vibranium.NativeAttribute", false)]
    [InlineData("using A = global::Vibranium.NativeAttribute; WriteLine(5);", "Vibranium.NativeAttribute", false)]
    [InlineData("using A = Vibranium.NativeAttribute; WriteLine(5);", "Vibranium.NativeAttribute", false)]
    [InlineData("using static global::Vibranium.NativeAttribute; WriteLine(5);", "Vibranium.NativeAttribute", false)]
    [InlineData("global::Vibranium.NoneType value; WriteLine(5);", "Vibranium.NoneType", true)]
    [InlineData("Option<global::Vibranium.NoneType> value; WriteLine(5);", "Vibranium.NoneType", true)]
    [InlineData("global::Vibranium.Ok<int> value; WriteLine(5);", "Vibranium.Ok<T>", true)]
    [InlineData("Option<global::Vibranium.Ok<int>> value; WriteLine(5);", "Vibranium.Ok<T>", true)]
    [InlineData("using R = global::Vibranium.OptionExtensions; WriteLine(5);", "Vibranium.OptionExtensions", true)]
    [InlineData("using static global::Vibranium.OptionExtensions; WriteLine(5);", "Vibranium.OptionExtensions", true)]
    [InlineData("global::Vibranium.OptionMut<string> value; WriteLine(5);", "Vibranium.OptionMut<T>", true)]
    [InlineData("using R = global::Vibranium.OptionMut<string>; WriteLine(5);", "Vibranium.OptionMut<T>", true)]
    [InlineData("global::Vibranium.OptionRef<int> value; WriteLine(5);", "Vibranium.OptionRef<T>", true)]
    [InlineData("using R = global::Vibranium.OptionRef<int>; WriteLine(5);", "Vibranium.OptionRef<T>", true)]
    [InlineData("global::Vibranium.Option<int> value; WriteLine(5);", "Vibranium.Option<T>", true)]
    [InlineData("Option<global::Vibranium.Option<int>> value; WriteLine(5);", "Vibranium.Option<T>", true)]
    [InlineData("using R = global::Vibranium.Prelude; WriteLine(5);", "Vibranium.Prelude", true)]
    [InlineData("using static global::Vibranium.Prelude; WriteLine(5);", "Vibranium.Prelude", true)]
    [InlineData("global::Vibranium.Result<int, int> value; WriteLine(5);", "Vibranium.Result<T, E>", true)]
    [InlineData("Option<global::Vibranium.Result<int, int>> value; WriteLine(5);", "Vibranium.Result<T, E>", true)]
    [InlineData("global::Vibranium.Some<int> value; WriteLine(5);", "Vibranium.Some<T>", true)]
    [InlineData("Option<global::Vibranium.Some<int>> value; WriteLine(5);", "Vibranium.Some<T>", true)]
    [InlineData("using R = global::Vibranium.Stdio; WriteLine(5);", "Vibranium.Stdio", true)]
    [InlineData("using static global::Vibranium.Stdio; WriteLine(5);", "Vibranium.Stdio", true)]
    [InlineData("using R = global::Vibranium.StringUtf8Extensions; WriteLine(5);", "Vibranium.StringUtf8Extensions", true)]
    [InlineData("using static global::Vibranium.StringUtf8Extensions; WriteLine(5);", "Vibranium.StringUtf8Extensions", true)]
    [InlineData("global::Vibranium.Unit value; WriteLine(5);", "Vibranium.Unit", true)]
    [InlineData("Option<global::Vibranium.Unit> value; WriteLine(5);", "Vibranium.Unit", true)]
    [InlineData("global::Vibranium.Utf8ArgEnumerator value; WriteLine(5);", "Vibranium.Utf8ArgEnumerator", true)]
    [InlineData("using R = global::Vibranium.Utf8ArgEnumerator; WriteLine(5);", "Vibranium.Utf8ArgEnumerator", true)]
    [InlineData("global::Vibranium.Utf8Lines value; WriteLine(5);", "Vibranium.Utf8Lines", true)]
    [InlineData("using R = global::Vibranium.Utf8Lines; WriteLine(5);", "Vibranium.Utf8Lines", true)]
    [InlineData("using R = global::Vibranium.Utf8SpanExtensions; WriteLine(5);", "Vibranium.Utf8SpanExtensions", true)]
    [InlineData("using static global::Vibranium.Utf8SpanExtensions; WriteLine(5);", "Vibranium.Utf8SpanExtensions", true)]
    [InlineData("using R = global::Vibranium.VecBuilder; WriteLine(5);", "Vibranium.VecBuilder", false)]
    [InlineData("using static global::Vibranium.VecBuilder; WriteLine(5);", "Vibranium.VecBuilder", false)]
    [InlineData("global::Vibranium.Vec<int> value; WriteLine(5);", "Vibranium.Vec<T>", true)]
    [InlineData("Option<global::Vibranium.Vec<int>> value; WriteLine(5);", "Vibranium.Vec<T>", true)]
    [InlineData("global::Vibranium.VibraniumPanicException value; WriteLine(5);", "Vibranium.VibraniumPanicException", false)]
    [InlineData("Option<global::Vibranium.VibraniumPanicException> value; WriteLine(5);", "Vibranium.VibraniumPanicException", false)]
    [InlineData("using R = global::Vibranium.VibraniumRuntime; WriteLine(5);", "Vibranium.VibraniumRuntime", true)]
    [InlineData("using static global::Vibranium.VibraniumRuntime; WriteLine(5);", "Vibranium.VibraniumRuntime", true)]
    [InlineData("global::Vibranium.Std.ArgList value; WriteLine(5);", "Vibranium.Std.ArgList", true)]
    [InlineData("Option<global::Vibranium.Std.ArgList> value; WriteLine(5);", "Vibranium.Std.ArgList", true)]
    [InlineData("using R = global::Vibranium.Std.ByteSpanExtensions; WriteLine(5);", "Vibranium.Std.ByteSpanExtensions", true)]
    [InlineData("using static global::Vibranium.Std.ByteSpanExtensions; WriteLine(5);", "Vibranium.Std.ByteSpanExtensions", true)]
    [InlineData("using R = global::Vibranium.Std.Bytes; WriteLine(5);", "Vibranium.Std.Bytes", true)]
    [InlineData("using static global::Vibranium.Std.Bytes; WriteLine(5);", "Vibranium.Std.Bytes", true)]
    [InlineData("global::Vibranium.Std.Command value; WriteLine(5);", "Vibranium.Std.Command", true)]
    [InlineData("Option<global::Vibranium.Std.Command> value; WriteLine(5);", "Vibranium.Std.Command", true)]
    [InlineData("using R = global::Vibranium.Std.ConsoleIo; WriteLine(5);", "Vibranium.Std.ConsoleIo", true)]
    [InlineData("using static global::Vibranium.Std.ConsoleIo; WriteLine(5);", "Vibranium.Std.ConsoleIo", true)]
    [InlineData("using R = global::Vibranium.Std.Env; WriteLine(5);", "Vibranium.Std.Env", true)]
    [InlineData("using static global::Vibranium.Std.Env; WriteLine(5);", "Vibranium.Std.Env", true)]
    [InlineData("global::Vibranium.Std.File value; WriteLine(5);", "Vibranium.Std.File", true)]
    [InlineData("using R = global::Vibranium.Std.File; WriteLine(5);", "Vibranium.Std.File", true)]
    [InlineData("using R = global::Vibranium.Std.Fs; WriteLine(5);", "Vibranium.Std.Fs", true)]
    [InlineData("using static global::Vibranium.Std.Fs; WriteLine(5);", "Vibranium.Std.Fs", true)]
    [InlineData("global::Vibranium.Std.IntMap<int> value; WriteLine(5);", "Vibranium.Std.IntMap<V>", true)]
    [InlineData("Option<global::Vibranium.Std.IntMap<int>> value; WriteLine(5);", "Vibranium.Std.IntMap<V>", true)]
    [InlineData("global::Vibranium.Std.Interner value; WriteLine(5);", "Vibranium.Std.Interner", true)]
    [InlineData("Option<global::Vibranium.Std.Interner> value; WriteLine(5);", "Vibranium.Std.Interner", true)]
    [InlineData("global::Vibranium.Std.IoError value; WriteLine(5);", "Vibranium.Std.IoError", true)]
    [InlineData("Option<global::Vibranium.Std.IoError> value; WriteLine(5);", "Vibranium.Std.IoError", true)]
    [InlineData("global::Vibranium.Std.IoErrorKind value; WriteLine(5);", "Vibranium.Std.IoErrorKind", true)]
    [InlineData("Option<global::Vibranium.Std.IoErrorKind> value; WriteLine(5);", "Vibranium.Std.IoErrorKind", true)]
    [InlineData("global::Vibranium.Std.IoOp value; WriteLine(5);", "Vibranium.Std.IoOp", true)]
    [InlineData("Option<global::Vibranium.Std.IoOp> value; WriteLine(5);", "Vibranium.Std.IoOp", true)]
    [InlineData("global::Vibranium.Std.Ipv4Address value; WriteLine(5);", "Vibranium.Std.Ipv4Address", true)]
    [InlineData("Option<global::Vibranium.Std.Ipv4Address> value; WriteLine(5);", "Vibranium.Std.Ipv4Address", true)]
    [InlineData("global::Vibranium.Std.Ipv4EndPoint value; WriteLine(5);", "Vibranium.Std.Ipv4EndPoint", true)]
    [InlineData("Option<global::Vibranium.Std.Ipv4EndPoint> value; WriteLine(5);", "Vibranium.Std.Ipv4EndPoint", true)]
    [InlineData("using R = global::Vibranium.Std.PathText; WriteLine(5);", "Vibranium.Std.PathText", true)]
    [InlineData("using static global::Vibranium.Std.PathText; WriteLine(5);", "Vibranium.Std.PathText", true)]
    [InlineData("using R = global::Vibranium.Std.Process; WriteLine(5);", "Vibranium.Std.Process", true)]
    [InlineData("using static global::Vibranium.Std.Process; WriteLine(5);", "Vibranium.Std.Process", true)]
    [InlineData("global::Vibranium.Std.StrMap<int> value; WriteLine(5);", "Vibranium.Std.StrMap<V>", true)]
    [InlineData("Option<global::Vibranium.Std.StrMap<int>> value; WriteLine(5);", "Vibranium.Std.StrMap<V>", true)]
    [InlineData("global::Vibranium.Std.StringBuf value; WriteLine(5);", "Vibranium.Std.StringBuf", true)]
    [InlineData("Option<global::Vibranium.Std.StringBuf> value; WriteLine(5);", "Vibranium.Std.StringBuf", true)]
    [InlineData("using R = global::Vibranium.Std.Sys; WriteLine(5);", "Vibranium.Std.Sys", false)]
    [InlineData("using static global::Vibranium.Std.Sys; WriteLine(5);", "Vibranium.Std.Sys", false)]
    [InlineData("global::Vibranium.Std.TcpListener value; WriteLine(5);", "Vibranium.Std.TcpListener", true)]
    [InlineData("using R = global::Vibranium.Std.TcpListener; WriteLine(5);", "Vibranium.Std.TcpListener", true)]
    [InlineData("global::Vibranium.Std.TcpStream value; WriteLine(5);", "Vibranium.Std.TcpStream", true)]
    [InlineData("using R = global::Vibranium.Std.TcpStream; WriteLine(5);", "Vibranium.Std.TcpStream", true)]
    [InlineData("using R = global::Vibranium.Std.Utf8; WriteLine(5);", "Vibranium.Std.Utf8", true)]
    [InlineData("using static global::Vibranium.Std.Utf8; WriteLine(5);", "Vibranium.Std.Utf8", true)]
    public async Task RuntimeTypeSurfaceUsesTheApprovedSymbolList(string source, string type, bool allowed)
    {
        var (stage0, analyzer) = await CompileAsync(source);
        string message = $"Type '{type}' is not supported in this position in Vibranium.";
        Assert.Equal(!allowed, stage0.Any(diagnostic => diagnostic.Id == "VIB000" && diagnostic.Message == message));
        Assert.Equal(!allowed, analyzer.Any(diagnostic => diagnostic.Id == "VIB000" && diagnostic.GetMessage() == message));
    }

    private static async Task<(Vibranium.Compiler.Core.VibraniumDiagnostic[] Stage0, ImmutableArray<Diagnostic> Analyzer)> CompileAsync(
        string source, bool validCSharp = true, string fileName = "Program.cs")
    {
        string temp = Path.Combine(Path.GetTempPath(), $"vibranium-type-gate-{Guid.NewGuid():N}");
        Directory.CreateDirectory(temp);
        try
        {
            string path = Path.Combine(temp, fileName);
            File.WriteAllText(path, source);
            var compilation = VibraniumCompilerDriver.CreateCompilationFromPath(path, "TypeGate", includeStd: true);
            var errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
            var analyzer = await compilation.WithAnalyzers(
                ImmutableArray.Create<DiagnosticAnalyzer>(new VibraniumDiagnosticAnalyzer())).GetAnalyzerDiagnosticsAsync();
            Assert.DoesNotContain(analyzer, d => d.Id == "AD0001");
            if (!validCSharp)
            {
                Assert.NotEmpty(errors);
                Assert.False(VibraniumCompilerDriver.CheckAndEmitIr(compilation).Success);
                return ([], analyzer);
            }

            Assert.Empty(errors);
            var stage0 = VibraniumFrontend.CompileAndCheck(compilation).Diagnostics.ToArray();
            Assert.Equal(stage0.Select(d => d.Id).Distinct().Order(StringComparer.Ordinal),
                analyzer.Select(d => d.Id).Distinct().Order(StringComparer.Ordinal));
            return (stage0, analyzer);
        }
        finally
        {
            Directory.Delete(temp, recursive: true);
        }
    }
}
