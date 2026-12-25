using System;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Vibranium.Analyzer;
using Vibranium.Backend.Llvm;
using Vibranium.Cli;
using Vibranium.Frontend.Roslyn;
using Xunit;

namespace Vibranium.Tests;

internal static class Stage0Parity
{
    // No C# diagnostics; Stage-0 and the Analyzer accept; the managed run gives the expected exit, stdout and stderr;
    // `opt-18 -passes=verify` exits 0; clang-18 -O0 and -O3 with -fsanitize=address,leak, run with
    // ASAN_OPTIONS=detect_leaks=1:halt_on_error=1, equal the managed run. vib-self is not run.
    internal static async Task AssertCleanAsync(
        string shape,
        string source,
        string expectedOut,
        int expectedExit = 0,
        string expectedErr = "")
    {
        string temp = Path.Combine(Path.GetTempPath(), $"vibranium-r12-stage0-parity-{Guid.NewGuid():N}");
        Directory.CreateDirectory(temp);
        try
        {
            string src = Path.Combine(Round11AuditAssertions.RepoRoot, "src");
            string path = Path.Combine(temp, "Program.cs");
            File.WriteAllText(path, source, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

            var compilation = VibraniumCompilerDriver.CreateCompilationFromPath(path, "Round12Stage0Parity", includeStd: true, sysroot: src);
            var csharp = compilation.GetDiagnostics().Where(d => d.Severity >= DiagnosticSeverity.Warning).ToArray();
            Assert.True(csharp.Length == 0, $"{shape}: unexpected C# diagnostics:\n" + string.Join("\n", csharp.Select(d => d.ToString())));

            var stage0Diags = VibraniumFrontend.CompileAndCheck(compilation).Diagnostics;
            Assert.True(stage0Diags.Count == 0, $"{shape}: Stage-0 rejected:\n" + string.Join("\n", stage0Diags.Select(d => d.ToString())));

            var analyzerDiags = await compilation
                .WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new VibraniumDiagnosticAnalyzer()))
                .GetAnalyzerDiagnosticsAsync();
            Assert.True(analyzerDiags.Length == 0, $"{shape}: Analyzer rejected:\n" + string.Join("\n", analyzerDiags.Select(d => d.ToString())));

            string managedDll = Path.Combine(temp, "Round12Stage0ParityManaged.dll");
            ManagedTestApp.EmitWithStd(compilation, src, managedDll, shape);

            var managed = Round12RuleWitness.Run(Round11AuditAssertions.DotnetExe, null, managedDll);
            Assert.True(managed == (expectedExit, expectedOut, expectedErr),
                $"{shape}: managed output mismatch\nexpected: exit={expectedExit} out=[{expectedOut}] err=[{expectedErr}]\nactual:   exit={managed.Exit} out=[{managed.Out}] err=[{managed.Err}]");

            var stage0Ir = VibraniumCompilerDriver.CheckAndEmitIr(compilation, new LlvmEmitOptions(AddressSanitizer: true));
            Assert.True(stage0Ir.Success && stage0Ir.LlvmIr is not null, $"{shape}: Stage-0 emit-ll failed:\n" + string.Join("\n", stage0Ir.Errors));

            string irPath = Path.Combine(temp, "stage0.ll");
            File.WriteAllText(irPath, stage0Ir.LlvmIr, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

            var verify = Round12RuleWitness.Run("opt-18", null, "-passes=verify", "-disable-output", irPath);
            Assert.True(verify.Exit == 0, $"{shape}: opt-18 verify failed:\n{verify.Err}");

            foreach (string optimization in new[] { "-O0", "-O3" })
            {
                string native = Path.Combine(temp, $"native{optimization}");
                var build = Round12RuleWitness.Run("clang-18", null, optimization, irPath, "-o", native, "-fsanitize=address,leak");
                Assert.True(build.Exit == 0, $"{shape}: clang-18 {optimization} failed:\n{build.Err}");

                var actual = Round12RuleWitness.RunSanitizedNative(native);
                Assert.True(actual == managed,
                    $"{shape}: native {optimization} ASan/LSan differs from managed:\nmanaged: exit={managed.Exit} out=[{managed.Out}] err=[{managed.Err}]\nnative:  exit={actual.Exit} out=[{actual.Out}] err=[{actual.Err}]");
            }
        }
        finally
        {
            Directory.Delete(temp, recursive: true);
        }
    }
}
