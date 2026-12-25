using System.IO;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace Vibranium.Tests;

internal static class ManagedTestApp
{
    // Emits a compilation as a runnable .NET app. The bootstrap joins a derived compilation only,
    // so the caller can still check and lower the original. `shape` names the test row in an emit failure.
    internal static void EmitWithStd(CSharpCompilation original, string src, string dllPath, string? shape = null)
    {
        string bootstrap = Path.Combine(src, "Vibranium.Core", "Bootstrap", "VibraniumAppBootstrap.cs");
        var managedCompilation = original.AddSyntaxTrees(CSharpSyntaxTree.ParseText(
            File.ReadAllText(bootstrap), new CSharpParseOptions(LanguageVersion.CSharp15), path: bootstrap));
        var emit = managedCompilation.Emit(dllPath);
        Assert.True(emit.Success, (shape is null ? "" : $"{shape}: managed emit failed:\n") + string.Join("\n", emit.Diagnostics));
        string directory = Path.GetDirectoryName(dllPath)!;
        File.Copy(typeof(Vibranium.Option<>).Assembly.Location, Path.Combine(directory, "Vibranium.Core.dll"));
        File.Copy(typeof(Vibranium.Std.StringBuf).Assembly.Location, Path.Combine(directory, "Vibranium.Std.dll"));
        File.WriteAllText(Path.ChangeExtension(dllPath, ".runtimeconfig.json"), """
            {"runtimeOptions":{"tfm":"net11.0","framework":{"name":"Microsoft.NETCore.App","version":"11.0.0"},"configProperties":{"System.Globalization.Invariant":true}}}
            """);
    }
}
