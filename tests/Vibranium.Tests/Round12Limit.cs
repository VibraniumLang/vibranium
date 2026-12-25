using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Xunit;
using Xunit.Abstractions;

namespace Vibranium.Tests;

[CollectionDefinition(Round12Limit.TimedChecks, DisableParallelization = true)]
public sealed class Round12LimitTimedCheckCollection
{
}

// Runs the Round12LimitProfiles programs. Every compiler runs in its own child process, so a stack overflow or a hang
// is a failure of one row that names the profile, the compiler and what happened, and never takes the test host down.
// With VIBRANIUM_TEST_STAGE2 set, as in the native CI step, every row runs only the bootstrapped native compiler: the
// shards run the managed ones.
internal static class Round12Limit
{
    // The collection of the timed check classes. They run one row at a time, with no other test beside them.
    internal const string TimedChecks = "Round12LimitTimedChecks";

    private const string AnalyzerDone = "phase: Analyzer done at ";

    // Check deadlines: part of what is measured.
    private static readonly TimeSpan Stage0Deadline = TimeSpan.FromSeconds(120);
    private static readonly TimeSpan SelfDeadline = TimeSpan.FromSeconds(60);

    // Hang guards for the execution rows, which are not timed against a limit.
    private static readonly TimeSpan BuildDeadline = TimeSpan.FromSeconds(240);
    private static readonly TimeSpan RunDeadline = TimeSpan.FromSeconds(30);

#if DEBUG
    private const string Configuration = "Debug";
#else
    private const string Configuration = "Release";
#endif

    private static readonly object SummaryLock = new();

    private static string Root => Round11AuditAssertions.RepoRoot;
    private static string Src => Path.Combine(Root, "src");
    private static string Dotnet => Round11AuditAssertions.DotnetExe;
    private static string Vib => Path.Combine(Src, "vib", "bin", Configuration, "net11.0", "vib.dll");
    private static string Tool => Path.Combine(Root, "eng", "conformance", "bin", Configuration, "net11.0", "vib-conformance.dll");

    private static string? Stage2 =>
        Environment.GetEnvironmentVariable("VIBRANIUM_TEST_STAGE2") is { Length: > 0 } stage2 ? stage2 : null;

    private sealed record Step(string Command, int Exit, string Out, string Err, long Milliseconds, TimeSpan Deadline, bool TimedOut)
    {
        public bool Succeeded => !TimedOut && Exit == 0;

        public string Outcome => TimedOut
            ? $"TIMEOUT (killed at the {Deadline.TotalSeconds} s deadline)"
            : Exit switch
            {
                134 => "exit 134 (SIGABRT; an unhandled .NET exception or stack overflow ends this way)",
                137 => "exit 137 (SIGKILL; possibly out of memory)",
                139 => "exit 139 (SIGSEGV; a native stack overflow ends this way)",
                > 128 => $"exit {Exit} (signal {Exit - 128})",
                _ => $"exit {Exit}",
            };

        public string Streams => $"--- stdout\n{Clip(Out)}\n--- stderr\n{Clip(Err)}";

        // A .NET stack trace can run to thousands of lines; its head names the failure and its tail the entry point.
        private static string Clip(string text) =>
            text.Length <= 6000 ? text : $"{text[..4000]}\n[... {text.Length - 6000} characters cut ...]\n{text[^2000..]}";
    }

    internal static TheoryData<string, string> CheckRows(params string[] profiles)
    {
        var rows = new TheoryData<string, string>();
        string[] compilers = Stage2 is null ? ["vib", "analyzer", "vib-self"] : ["vib-stage2"];
        foreach (string profile in profiles)
        {
            foreach (string compiler in compilers) rows.Add(profile, compiler);
        }
        return rows;
    }

    // Accept row: exit 0, no diagnostics, within the deadline.
    internal static void Check(ITestOutputHelper output, string profile, string compiler) =>
        InTemp(profile, (temp, path, counts, _) =>
        {
            var step = CheckStep(compiler, path);
            string line = Report(output, profile, $"{compiler} check", step, counts);
            // The Analyzer child prints its phase marks on stdout; the compilers print nothing on success.
            bool quiet = step.Err.Length == 0 && (compiler == "analyzer"
                ? step.Out.Contains(AnalyzerDone, StringComparison.Ordinal)
                : step.Out.Length == 0);
            Assert.True(step.Succeeded && quiet, $"{line}\nExpected exit 0 and no diagnostics.\n{step.Command}\n{step.Streams}");
        });

    // Reject row: that diagnostic within the deadline, not a crash and not a hang. vib-self may add
    // that a member of the refused type does not resolve; any other line, an internal error included, fails the row.
    internal static void Reject(ITestOutputHelper output, string profile, string compiler, string message) =>
        InTemp(profile, (temp, path, counts, _) =>
        {
            var step = CheckStep(compiler, path);
            string line = Report(output, profile, $"{compiler} check (must reject)", step, counts);
            var reported = $"{step.Out}\n{step.Err}".Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(text => !text.StartsWith("phase:", StringComparison.Ordinal))
                .ToArray();
            bool only = reported.Any(text => text.Contains(message, StringComparison.Ordinal))
                && reported.All(text => text.Contains("VIB000", StringComparison.Ordinal)
                    && (text.Contains(message, StringComparison.Ordinal) || text.Contains("inaccessible member access", StringComparison.Ordinal)));
            bool finished = compiler != "analyzer" || step.Out.Contains(AnalyzerDone, StringComparison.Ordinal);
            Assert.True(!step.TimedOut && step.Exit == 1 && only && finished,
                $"{line}\nExpected exit 1 and VIB000 with '{message}', with no other line than a member access that does not resolve.\n{step.Command}\n{step.Streams}");
        });

    // Execution row: the .NET run and the Stage-0 and vib-self native binaries all print the expected output. All three
    // run even when an earlier one fails, so that one failure does not hide the others. In the native step it is the
    // vib-stage2 binary alone.
    internal static void Execute(ITestOutputHelper output, string profile) =>
        InTemp(profile, (temp, path, counts, expected) =>
        {
            var lines = new StringBuilder();
            var failures = new List<string>();

            Step Measure(string name, TimeSpan deadline, string command, params string[] args)
            {
                var step = Run(deadline, temp, command, args);
                lines.AppendLine(Report(output, profile, name, step, counts));
                return step;
            }

            string? Produce(string name, Step run)
            {
                if (run.Succeeded && run.Out == expected && run.Err.Length == 0) return run.Out;
                failures.Add($"{name}: {run.Outcome}; expected exit 0, stdout '{expected}' and no stderr.\n{run.Command}\n{run.Streams}");
                return run.Succeeded ? run.Out : null;
            }

            bool Built(string name, Step build)
            {
                if (build.Succeeded) return true;
                failures.Add($"{name}: {build.Outcome}\n{build.Command}\n{build.Streams}");
                return false;
            }

            string? managed = null;
            string dll = Path.Combine(temp, "Program.dll");
            if (Stage2 is null && Built(".NET compile", Measure(".NET compile", BuildDeadline, Dotnet,
                Tool, "limits-emit", path, dll, "--repo", Root, "--config", Configuration)))
            {
                managed = Produce(".NET run", Measure(".NET run", RunDeadline, Dotnet, dll));
            }

            string[] compilers = Stage2 is null ? ["vib", "vib-self"] : ["vib-stage2"];
            foreach (string compiler in compilers)
            {
                string binary = Path.Combine(temp, compiler + ".bin");
                var (command, prefix) = Compiler(compiler);
                if (!Built($"{compiler} build", Measure($"{compiler} build", BuildDeadline, command,
                    [.. prefix, "build", path, "--sysroot", Src, "-o", binary])))
                {
                    continue;
                }
                string? native = Produce($"{compiler} native run", Measure($"{compiler} native run", RunDeadline, binary));
                if (native is not null && managed is not null && native != managed)
                {
                    failures.Add($"{compiler}: native stdout '{native}' differs from the .NET stdout '{managed}'.");
                }
            }

            Assert.True(failures.Count == 0, $"limit profile '{profile}' failed to build and run:\n{lines}\n{string.Join("\n\n", failures)}");
        });

    private static void InTemp(string profile, Action<string, string, string, string> body)
    {
        var (source, counts, expected) = Round12LimitProfiles.Create(profile);
        // Also the children's TMPDIR, so it is kept short: .NET puts Unix sockets there, and their paths are limited.
        string temp = Directory.CreateTempSubdirectory("vib-r12-").FullName;
        try
        {
            string path = Path.Combine(temp, "Program.cs");
            File.WriteAllText(path, source, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            body(temp, path, counts, expected);
        }
        finally
        {
            // Best effort: a failed deletion must not replace the row's own failure.
            try
            {
                Directory.Delete(temp, recursive: true);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    private static (string Command, string[] Prefix) Compiler(string name) => name switch
    {
        "vib" => (Dotnet, [Vib]),
        "vib-self" => (Dotnet, [Round11AuditAssertions.SelfCompiler]),
        "vib-stage2" => (Stage2!, []),
        _ => throw new ArgumentOutOfRangeException(nameof(name), name, null),
    };

    private static Step CheckStep(string compiler, string path)
    {
        string temp = Path.GetDirectoryName(path)!;
        if (compiler == "analyzer")
        {
            return Run(Stage0Deadline, temp, Dotnet, Tool, "limits-analyzer", path, "--repo", Root, "--config", Configuration);
        }
        var (command, prefix) = Compiler(compiler);
        return Run(compiler == "vib" ? Stage0Deadline : SelfDeadline, temp, command, [.. prefix, "check", path, "--sysroot", Src]);
    }

    // Synchronous on purpose: an await could resume late behind other tests and inflate the measured time.
    private static Step Run(TimeSpan deadline, string temp, string command, params string[] args)
    {
        var start = new ProcessStartInfo(command)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (string arg in args) start.ArgumentList.Add(arg);
        start.Environment["TMPDIR"] = temp;
        var clock = Stopwatch.StartNew();
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        bool timedOut = !process.WaitForExit((int)deadline.TotalMilliseconds);
        if (timedOut) process.Kill(entireProcessTree: true);
        process.WaitForExit();
        long milliseconds = clock.ElapsedMilliseconds;
        return new Step($"{command} {string.Join(' ', args)}", process.ExitCode, stdout.GetAwaiter().GetResult(),
            stderr.GetAwaiter().GetResult(), milliseconds, deadline, timedOut);
    }

    // One line per step in the test output. The console logger shows that only for failing rows, so under GitHub
    // Actions the line also goes to the run's step summary, where the times of passing rows can be read.
    private static string Report(ITestOutputHelper output, string profile, string name, Step step, string counts)
    {
        string line = $"limit profile '{profile}', {name}: {step.Outcome} in {step.Milliseconds} ms; counts {counts}";
        // The child modes of the conformance tool mark how far they got, which separates csc from the Analyzer.
        if (step.Out.StartsWith("phase:", StringComparison.Ordinal)) line += "; " + step.Out.TrimEnd().ReplaceLineEndings("; ");
        output.WriteLine(line);
        if (Environment.GetEnvironmentVariable("GITHUB_STEP_SUMMARY") is { Length: > 0 } summary)
        {
            lock (SummaryLock) File.AppendAllText(summary, $"- {line}\n");
        }
        return line;
    }
}
