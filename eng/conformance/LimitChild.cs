using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

namespace Vibranium.Conformance;

/// <summary>
/// Child modes of the Round12Limit xUnit tests: one source per process, so a stack overflow in csc or in the Analyzer
/// kills only that child. Diagnostics go to stderr; `phase:` lines on stdout mark how far the child got.
/// </summary>
internal static class LimitChild
{
    // limits-analyzer FILE.cs: the C# errors and warnings of an SDK build, then the Analyzer's diagnostics.
    // limits-emit FILE.cs OUT.dll: the C# errors and warnings, then the program ready for `dotnet OUT.dll`.
    // Exit 0 when there is nothing to report, 1 otherwise, 2 for a usage error.
    public static int Run(Toolchain tc, string mode, IReadOnlyList<string> positional)
    {
        bool analyze = mode == "limits-analyzer";
        if (positional.Count != (analyze ? 2 : 3))
        {
            Console.Error.WriteLine("usage: limits-analyzer FILE.cs | limits-emit FILE.cs OUT.dll");
            return 2;
        }
        string path = Path.GetFullPath(positional[1]);
        var clock = Stopwatch.StartNew();
        var result = new SdkOracle(tc).Check(File.ReadAllText(path), path, analyze,
            () => Console.WriteLine($"phase: C# diagnostics done at {clock.ElapsedMilliseconds} ms"));
        if (analyze)
        {
            Console.WriteLine($"phase: Analyzer done at {clock.ElapsedMilliseconds} ms");
        }
        foreach (var d in result.Errors)
        {
            Console.Error.WriteLine("C# error " + d);
        }
        foreach (var d in result.Warnings)
        {
            Console.Error.WriteLine("C# warning " + d);
        }
        foreach (var d in result.Analyzer)
        {
            Console.Error.WriteLine("Analyzer " + d);
        }
        if (result.AnalyzerCrash is not null)
        {
            Console.Error.WriteLine("Analyzer crash: " + result.AnalyzerCrash);
        }
        if (result.Errors.Count + result.Warnings.Count + result.Analyzer.Count > 0 || result.AnalyzerCrash is not null)
        {
            return 1;
        }
        if (analyze)
        {
            return 0;
        }

        string dll = Path.GetFullPath(positional[2]);
        if (SdkOracle.Emit(result.Compilation, dll) is string error)
        {
            Console.Error.WriteLine("C# emit failed: " + error);
            return 1;
        }
        string directory = Path.GetDirectoryName(dll)!;
        File.Copy(tc.CoreDll, Path.Combine(directory, "Vibranium.Core.dll"), overwrite: true);
        File.Copy(tc.StdDll, Path.Combine(directory, "Vibranium.Std.dll"), overwrite: true);
        File.WriteAllText(Path.ChangeExtension(dll, ".runtimeconfig.json"),
            """{"runtimeOptions":{"tfm":"net11.0","framework":{"name":"Microsoft.NETCore.App","version":"11.0.0"},"configProperties":{"System.Globalization.Invariant":true}}}""");
        return 0;
    }
}
