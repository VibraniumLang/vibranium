using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Microsoft.CodeAnalysis;
using Vibranium.Backend.Llvm;
using Vibranium.Cli;
using Vibranium.Frontend.Roslyn;

if (args.Length > 0 && args[0] is "--help" or "-h" or "help")
{
    PrintUsage();
    return 0;
}
if (args.Length > 0 && args[0] is "--version" or "version")
{
    Console.WriteLine("vib 0.2.0");
    return 0;
}
if (args.Length > 0 && args[0] is not ("check" or "emit-ll" or "emit-llvm" or "build" or "run"))
{
    Console.Error.WriteLine($"vib: unknown command '{args[0]}'");
    PrintUsage();
    return 2;
}
if (args.Length < 2)
{
    PrintUsage();
    return 2;
}

string command = args[0];
var inputPaths = new List<string>();
string? outputPath = null;
string? emitLlPath = null;
string? clangPath = null;
string? sysrootPath = null;
int optLevel = 3;
bool asan = false;
bool sharedNoAlias = false;
bool includeStd = true;
var appArgs = new List<string>();

for (int i = 1; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--":
            for (int j = i + 1; j < args.Length; j++)
            {
                appArgs.Add(args[j]);
            }
            i = args.Length;
            break;
        case "-o" when i + 1 < args.Length:
            outputPath = args[++i];
            break;
        case "--emit-ll" when i + 1 < args.Length:
            emitLlPath = args[++i];
            break;
        case "--cc" when i + 1 < args.Length:
            clangPath = args[++i];
            break;
        case "--sysroot" when i + 1 < args.Length:
            sysrootPath = args[++i];
            break;
        case "-o" or "--emit-ll" or "--cc" or "--sysroot":
            Console.Error.WriteLine($"vib: missing argument after '{args[i]}'");
            return 2;
        case "-O0":
            optLevel = 0;
            break;
        case "-O1":
            optLevel = 1;
            break;
        case "-O2":
            optLevel = 2;
            break;
        case "-O3":
            optLevel = 3;
            break;
        case "--asan":
            asan = true;
            break;
        case "--shared-noalias":
            sharedNoAlias = true;
            break;
        case "--no-std":
            includeStd = false;
            break;
        default:
            if (args[i].StartsWith("-", StringComparison.Ordinal))
            {
                Console.Error.WriteLine($"Unknown option: {args[i]}");
                return 2;
            }
            inputPaths.Add(args[i]);
            break;
    }
}

if (inputPaths.Count == 0)
{
    PrintUsage();
    return 2;
}
if (emitLlPath is not null && command != "build")
{
    Console.Error.WriteLine("vib: --emit-ll only applies to 'build' (for the IR alone, use 'emit-ll -o out.ll')");
    return 2;
}

try
{
    if (emitLlPath is not null && outputPath is not null && NameTheSameFile(outputPath, emitLlPath))
    {
        Console.Error.WriteLine($"vib: --emit-ll names the same file as the output binary: '{emitLlPath}'");
        return 2;
    }

    var inputFiles = new List<string>(inputPaths);
    var compilation = VibraniumCompilerDriver.CreateCompilationFromPaths(
        inputPaths,
        includeStd: includeStd,
        sysroot: sysrootPath,
        inputFiles: inputFiles);

    // An output that is one of the inputs would destroy it, so it is refused before any work.
    if (command != "check")
    {
        foreach (var tree in compilation.SyntaxTrees)
        {
            inputFiles.Add(tree.FilePath);
        }
        foreach (string directory in inputPaths)
        {
            if (Directory.Exists(directory))
            {
                inputFiles.AddRange(Directory.EnumerateFiles(directory, "*.csproj", new EnumerationOptions
                {
                    RecurseSubdirectories = true,
                    AttributesToSkip = FileAttributes.ReparsePoint,
                }));
            }
        }
        foreach (string? output in new[] { outputPath, emitLlPath })
        {
            if (output is null)
            {
                continue;
            }
            int compared = CompareWithInputs(output, inputFiles);
            if (compared == 3)
            {
                Console.Error.WriteLine($"vib: output path '{output}' is one of the program's inputs");
                return 2;
            }
            if (compared != 0)
            {
                Console.Error.WriteLine($"vib error: could not compare output path '{output}' with the program's inputs");
                return 1;
            }
        }
    }

    if (command == "check")
    {
        var lines = new List<string>();
        if (!VibraniumCompilerDriver.TryRunCompilerPhase(() =>
        {
            if (VibraniumFrontend.HasDeclarationCuts(compilation))
            {
                foreach (var diagnostic in VibraniumFrontend.CompileAndCheck(compilation).Diagnostics)
                {
                    lines.Add(diagnostic.ToString());
                }
                return 1;
            }
            var errors = compilation.GetDiagnostics();
            bool hasCSharpErrors = false;
            foreach (var d in errors)
            {
                if (VibraniumFrontend.IsPromotedSemanticWarning(d.Id)) continue;
                if (d.Severity == DiagnosticSeverity.Error || d.IsWarningAsError)
                {
                    lines.Add(d.ToString());
                    hasCSharpErrors = true;
                }
            }
            if (hasCSharpErrors)
            {
                return 1;
            }

            var res = VibraniumFrontend.CompileAndCheck(compilation);
            if (res.Diagnostics.Count > 0)
            {
                foreach (var d in res.Diagnostics)
                {
                    lines.Add(d.ToString());
                }
                return 1;
            }
            return 0;
        }, Console.Error, out int checkExit))
        {
            return 1;
        }
        foreach (string line in lines)
        {
            Console.Error.WriteLine(line);
        }
        return checkExit;
    }

    var emitOpts = new LlvmEmitOptions(
        SharedNoAlias: sharedNoAlias,
        AddressSanitizer: asan,
        IncludeStdNative: includeStd ? null : false);
    if (!VibraniumCompilerDriver.TryRunCompilerPhase(
            () => VibraniumCompilerDriver.CheckAndEmitIr(compilation, emitOpts), Console.Error, out var outcome))
    {
        return 1;
    }
    if (!outcome.Success || outcome.LlvmIr is null)
    {
        foreach (string err in outcome.Errors)
        {
            Console.Error.WriteLine(err);
        }
        return 1;
    }

    if (command is "emit-ll" or "emit-llvm")
    {
        if (outputPath is not null)
        {
            File.WriteAllText(outputPath, outcome.LlvmIr);
        }
        else
        {
            Console.Out.Write(outcome.LlvmIr);
        }
        return 0;
    }

    if (command is "build" or "run")
    {
        string binPath = outputPath ?? Path.Combine(Path.GetTempPath(), $"vib-bin-{Guid.NewGuid():N}");
        if (!IsReplaceable(binPath))
        {
            Console.Error.WriteLine($"vib error: output path '{binPath}' exists and is not a regular file.");
            return 1;
        }

        // Nothing public appears until the link has succeeded: link to a fresh path beside the final binary.
        string staged = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(binPath))!, $".vib-{Guid.NewGuid():N}");
        try
        {
            var (clangExit, clangOut) = Llvm18Backend.CompileToExecutable(
                outcome.LlvmIr,
                staged,
                optLevel,
                asan,
                clangPath);
            if (clangExit != 0)
            {
                Console.Error.WriteLine(clangOut);
                return 1;
            }
            var linked = new FileInfo(staged);
            if (!linked.Exists || linked.Length == 0)
            {
                Console.Error.WriteLine("vib error: clang exited with code 0 but wrote no binary.");
                return 1;
            }
            if (emitLlPath is not null)
            {
                File.WriteAllText(emitLlPath, outcome.LlvmIr);
            }
            File.Move(staged, binPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(staged))
            {
                File.Delete(staged);
            }
        }

        if (command == "build")
        {
            if (outputPath is null)
            {
                Console.WriteLine(binPath);
            }
            return 0;
        }

        try
        {
            var psi = new ProcessStartInfo(binPath)
            {
                UseShellExecute = false,
            };
            foreach (string a in appArgs)
            {
                psi.ArgumentList.Add(a);
            }
            using var proc = Process.Start(psi)!;
            proc.WaitForExit();
            return proc.ExitCode;
        }
        finally
        {
            if (outputPath is null && File.Exists(binPath))
            {
                File.Delete(binPath);
            }
        }
    }

    PrintUsage();
    return 2;
}
catch (Exception ex)
{
    Console.Error.WriteLine($"vib error: {ex.Message}");
    return 1;
}

// Publishing renames over the binary, so a binary path that exists must be a regular file or a link to one,
// never a node such as /dev/null. The IR is written in place, so its path is not restricted.
static bool IsReplaceable(string path) =>
    (!File.Exists(path) && !Directory.Exists(path)) ||
    Process.Run("/usr/bin/test", new[] { "-f", Path.GetFullPath(path) }).ExitCode == 0;

// The same file where both exist, else the same name in the same directory.
static bool NameTheSameFile(string first, string second) =>
    Process.Run("/bin/sh", new[]
    {
        "-c",
        "[ \"$1\" = \"$2\" ] && exit 3; [ \"$1\" -ef \"$2\" ] && exit 3; case $1 in */*) a=${1%/*}/ ;; *) a=./ ;; esac; case $2 in */*) b=${2%/*}/ ;; *) b=./ ;; esac; [ \"${1##*/}\" = \"${2##*/}\" ] && [ \"$a\" -ef \"$b\" ] && exit 3; exit 0",
        "sh",
        Path.GetFullPath(first),
        Path.GetFullPath(second),
    }).ExitCode == 3;

// `-ef` compares the files themselves, links followed, so any spelling of an input is caught. A directory input
// also stands for the project file and manifest in it. Exit 3 is a match, 0 none, anything else a failure.
static int CompareWithInputs(string output, List<string> inputFiles)
{
    var arguments = new List<string>
    {
        "-c",
        "out=$1; shift; for f; do [ \"$out\" -ef \"$f\" ] && exit 3; if [ -d \"$f\" ]; then for p in \"$f\"/*.csproj \"$f\"/vib.manifest; do [ \"$out\" -ef \"$p\" ] && exit 3; done; fi; done; exit 0",
        "sh",
        Path.GetFullPath(output),
    };
    foreach (string file in inputFiles)
    {
        arguments.Add(Path.GetFullPath(file));
    }
    return Process.Run("/bin/sh", arguments.ToArray()).ExitCode;
}

static void PrintUsage()
{
    Console.Error.WriteLine("Usage: vib <check|emit-ll|build|run> <path...> [-o output] [--emit-ll out.ll] [-O0..-O3] [--cc clang] [--sysroot dir] [--asan] [--shared-noalias] [--no-std] [-- args...]");
}
