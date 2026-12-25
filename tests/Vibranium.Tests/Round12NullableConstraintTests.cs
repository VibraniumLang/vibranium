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

// `where T : class?` is a nullable annotation (VIB008). `notnull` stays an unsupported constraint (VIB000).
public sealed class Round12NullableConstraintTests
{
    private const string At = "/*at*/";
    private const string Nullable = "Nullable constraint 'class?' is banned in Vibranium; use 'class'.";

    [Theory]
    [InlineData("var b = Id(new Box());\nWriteLine(b.V);\nstatic T Id<T>(T x) where T : /*at*/class? => x;\nsealed class Box { public int V = 1; }\n", "VIB008", Nullable)]
    [InlineData("WriteLine(new Cell<Box>().A);\nsealed class Box { public int V = 1; }\nsealed class Cell<T> where T : /*at*/class? { public int A = 1; }\n", "VIB008", Nullable)]
    [InlineData("WriteLine(Id(5));\nstatic T Id<T>(T x) where T : /*at*/notnull => x;\n", "VIB000", "The 'notnull' constraint is not supported in Vibranium v0.2; Vibranium types are never null, so omit it.")]
    public async Task ARejectedConstraintIsReportedOnce(string marked, string id, string message)
    {
        int position = marked.IndexOf(At, StringComparison.Ordinal);
        Assert.True(position >= 0);
        string temp = Path.Combine(Path.GetTempPath(), $"vibranium-r12-constraint-{Guid.NewGuid():N}");
        Directory.CreateDirectory(temp);
        try
        {
            string path = Path.Combine(temp, "Program.cs");
            File.WriteAllText(path, marked.Remove(position, At.Length));
            var compilation = VibraniumCompilerDriver.CreateCompilationFromPath(path, "Round12NullableConstraint", includeStd: true);
            Assert.DoesNotContain(compilation.GetDiagnostics(), d => d.Severity >= DiagnosticSeverity.Warning);
            var stage0 = VibraniumFrontend.CompileAndCheck(compilation).Diagnostics
                .Select(d => (d.Id, d.Message, d.Span.Start)).ToArray();
            var analyzer = (await compilation.WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new VibraniumDiagnosticAnalyzer())).GetAnalyzerDiagnosticsAsync())
                .Select(d => (d.Id, d.GetMessage(), d.Location.SourceSpan.Start)).ToArray();
            Assert.Equal(new[] { (id, message, position) }, stage0);
            Assert.Equal(new[] { (id, message, position) }, analyzer);
        }
        finally
        {
            Directory.Delete(temp, recursive: true);
        }
    }
}
