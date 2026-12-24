using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using Vibranium.Cli;
using Xunit;

namespace Vibranium.Tests;

// A build that fails in checking or linking leaves no new output and does not touch existing ones: Stage-0, managed
// vib-self and, when VIBRANIUM_TEST_STAGE2 is set, vib-stage2.
[SupportedOSPlatform("linux")]
public sealed class Round12LimitStagedOutputTests
{
    private const string Source = "WriteLine(\"ok\");\nreturn 7;\n";

    // A `--cc` script reads the `-o` path it was given into $out and the IR path into $ir.
    private const string ReadArguments = """
        #!/bin/sh
        out= ir= prev=
        for arg; do
            [ "$prev" = -o ] && out=$arg
            case $arg in *.ll) ir=$arg ;; esac
            prev=$arg
        done

        """;

    private sealed record Driver(string Name, string[] Command, bool SelfHosted);

    [Fact]
    public void AFailedCheckOrLinkPublishesNothing()
    {
        foreach (Driver driver in Drivers())
        {
            using var box = new Sandbox(Source);
            File.WriteAllText(box.In("Bad.cs"), "WriteLine(missing);\n");
            File.WriteAllText(box.In("app.tmp.ll"), "unrelated");
            // Writes part of a binary and fails, but only if it saw the IR and no file at `-o`.
            string failing = box.Script("failing-cc",
                "[ -s \"$ir\" ] && [ ! -e \"$out\" ] || exit 9\n" + box.Record + "printf partial > \"$out\"\nexit 42\n");

            int linkFailure = driver.SelfHosted ? 42 : 1;
            string[] build = ["build", "Program.cs", "-o", "app", "--emit-ll", "out.ll"];
            (int Exit, string Error, string[] Args)[] cases =
            [
                (1, "Bad.cs", ["build", "Bad.cs", "-o", "app", "--emit-ll", "out.ll"]),
                (linkFailure, "", [.. build, "--cc", failing]),
                (linkFailure, "", ["build", "Program.cs", "--cc", failing]),
                (linkFailure, "", ["run", "Program.cs", "--cc", failing]),
                // Nothing reaches a non-regular IR target either: stdout stays empty.
                (linkFailure, "", ["build", "Program.cs", "-o", "app", "--emit-ll", "/dev/stdout", "--cc", failing]),
                (1, "wrote no binary", [.. build, "--cc", "/bin/true"]),
                (1, driver.SelfHosted ? "failed to invoke" : "no-such-cc", [.. build, "--cc", box.In("no-such-cc")]),
                // Publishing fails after a good link: the IR is written first, so the binary is not renamed.
                (1, driver.SelfHosted ? "failed to write LLVM IR output" : "missing-dir",
                    ["build", "Program.cs", "-O0", "-o", "app", "--emit-ll", "missing-dir/out.ll", "--cc", "clang-18"]),
            ];

            foreach (bool existing in new[] { true, false })
            {
                // `Program` is the default name of vib-self's binary.
                foreach (string output in new[] { "app", "out.ll", "Program" })
                {
                    if (existing) File.WriteAllText(box.In(output), "old " + output);
                    else File.Delete(box.In(output));
                }
                string[] before = box.Snapshot();
                foreach (var (exit, error, args) in cases)
                {
                    File.Delete(box.Log);
                    var result = box.Run(driver, args);
                    Assert.True(result.Exit == exit && result.Out.Length == 0 && result.Err.Contains(error, StringComparison.Ordinal),
                        $"{driver.Name} {string.Join(' ', args)}: exit {result.Exit}\n{result.Out}{result.Err}");
                    Assert.Equal(before, box.Snapshot());
                    box.AssertNoTemporaryFile();
                    if (args.Contains(failing)) box.AssertLinkedPrivately(driver);
                }
            }
        }
    }

    [Fact]
    public void ASuccessfulBuildOrRunWritesTheRequestedOutputsAndLeavesNothingElse()
    {
        foreach (Driver driver in Drivers())
        {
            using var box = new Sandbox(Source);
            string clang = box.Script("recording-cc", box.Record + "exec clang-18 \"$@\"\n");
            File.WriteAllText(box.In("app"), "old binary");
            File.WriteAllText(box.In("out.ll"), "old ir");
            var program = (7, "ok\n", "");

            var build = box.Run(driver, "build", "Program.cs", "-O0", "-o", "app", "--emit-ll", "out.ll", "--cc", clang);
            Assert.True(build.Exit == 0, $"{driver.Name}: {build.Out}{build.Err}");
            box.AssertLinkedPrivately(driver);
            Assert.Contains("define ", File.ReadAllText(box.In("out.ll")), StringComparison.Ordinal);
            Assert.Equal(program, Round11AuditAssertions.Run(box.In("app")));

            Assert.Equal(program, box.Run(driver, "run", "Program.cs", "-O0", "--cc", clang));
            box.AssertLinkedPrivately(driver);
            box.AssertNoTemporaryFile();
            Assert.Equal(["Program.cs", "app", "out.ll"], box.Names());

            var unnamed = box.Run(driver, "build", "Program.cs", "-O0", "--cc", clang);
            Assert.True(unnamed.Exit == 0, $"{driver.Name}: {unnamed.Out}{unnamed.Err}");
            box.AssertLinkedPrivately(driver);
            // Stage-0 prints the temporary path it chose; vib-self names the binary after the input.
            string binary = driver.SelfHosted ? box.In("Program") : unnamed.Out.TrimEnd('\n');
            Assert.Equal(program, Round11AuditAssertions.Run(binary));

            // Names that start with a dash: clang must not read a staged path as an option.
            Directory.CreateDirectory(box.In("-dir"));
            foreach (string dashed in new[] { "-app", "-dir/app" })
            {
                var result = box.Run(driver, "build", "Program.cs", "-O0", "-o", dashed, "--emit-ll", "out.ll", "--cc", clang);
                Assert.True(result.Exit == 0, $"{driver.Name} -o {dashed}: {result.Out}{result.Err}");
                box.AssertLinkedPrivately(driver);
                Assert.Equal(program, Round11AuditAssertions.Run(box.In(dashed)));
            }
        }
    }

    [Fact]
    public void OnlyTheBinaryPathMustBeARegularFileOrALinkToOne()
    {
        foreach (Driver driver in Drivers())
        {
            using var box = new Sandbox(Source);
            File.CreateSymbolicLink(box.In("null"), "/dev/null");
            Directory.CreateDirectory(box.In("dir"));
            File.WriteAllText(box.In("app"), "old binary");
            File.WriteAllText(box.In("out.ll"), "old ir");
            string[] before = box.Snapshot();
            foreach (string binary in new[] { "null", "dir" })
            {
                var result = box.Run(driver, "build", "Program.cs", "-o", binary, "--emit-ll", "out.ll");
                Assert.True(result.Exit == 1, $"{driver.Name}: exit {result.Exit}\n{result.Out}{result.Err}");
                Assert.Contains("exists and is not a regular file", result.Err, StringComparison.Ordinal);
                Assert.Equal(before, box.Snapshot());
            }

            // The IR is written, not renamed, so its path may be a pipe or a device, which stays as it is.
            var piped = box.Run(driver, "build", "Program.cs", "-O0", "-o", "app", "--emit-ll", "/dev/stdout", "--cc", "clang-18");
            Assert.True(piped.Exit == 0, $"{driver.Name}: {piped.Out}{piped.Err}");
            Assert.Contains("define ", piped.Out, StringComparison.Ordinal);
            var discarded = box.Run(driver, "build", "Program.cs", "-O0", "-o", "app", "--emit-ll", "null", "--cc", "clang-18");
            Assert.True(discarded.Exit == 0, $"{driver.Name}: {discarded.Out}{discarded.Err}");
            Assert.Equal("/dev/null", new FileInfo(box.In("null")).LinkTarget);

            // A link to a regular file is replaced by the binary; the file it named is not written.
            File.WriteAllText(box.In("target"), "keep");
            File.CreateSymbolicLink(box.In("link"), "target");
            var linked = box.Run(driver, "build", "Program.cs", "-O0", "-o", "link", "--cc", "clang-18");
            Assert.True(linked.Exit == 0, $"{driver.Name}: {linked.Out}{linked.Err}");
            Assert.Null(new FileInfo(box.In("link")).LinkTarget);
            Assert.Equal("keep", File.ReadAllText(box.In("target")));
        }
    }

    private static List<Driver> Drivers()
    {
        string dotnet = Round11AuditAssertions.DotnetExe;
        List<Driver> drivers =
        [
            new("vib", [dotnet, typeof(VibraniumCompilerDriver).Assembly.Location], SelfHosted: false),
            new("vib-self", [dotnet, Round11AuditAssertions.SelfCompiler], SelfHosted: true),
        ];
        if (Environment.GetEnvironmentVariable("VIBRANIUM_TEST_STAGE2") is { Length: > 0 } stage2)
        {
            drivers.Add(new("vib-stage2", [stage2], SelfHosted: true));
        }
        return drivers;
    }

    // The outputs live in `work`; scripts and logs live outside it, and TMPDIR is private.
    private sealed class Sandbox : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), $"vib-r12-limit-{Guid.NewGuid():N}");
        private readonly string _work;
        private readonly string _temp;

        public Sandbox(string source)
        {
            _work = Directory.CreateDirectory(Path.Combine(_root, "the user's files")).FullName;
            _temp = Directory.CreateDirectory(Path.Combine(_root, "tmp")).FullName;
            File.WriteAllText(In("Program.cs"), source);
        }

        public string Log => Path.Combine(_root, "cc.log");

        // A script line that logs the `-o` path and the mode of its directory.
        public string Record => $"printf '%s\\n' \"$out\" \"$(stat -c %a \"$(dirname \"$out\")\")\" > '{Log}'\n";

        public string In(string name) => Path.Combine(_work, name);

        public string Script(string name, string body)
        {
            string path = Path.Combine(_root, name);
            // A child writes it, so no concurrently forked test process can still hold it open for writing.
            var written = Round11AuditAssertions.Run("/bin/sh", "-c", "printf %s \"$1\" > \"$2\" && chmod 700 \"$2\"",
                "sh", ReadArguments + body, path);
            Assert.Equal(0, written.Exit);
            return path;
        }

        public (int Exit, string Out, string Err) Run(Driver driver, params string[] args) =>
            Round11AuditAssertions.Run("/usr/bin/env",
                ["-C", _work, "TMPDIR=" + _temp, "DOTNET_EnableDiagnostics=0", .. driver.Command, .. args,
                    "--sysroot", Path.Combine(Round11AuditAssertions.RepoRoot, "src")]);

        public string[] Names() =>
            Directory.GetFileSystemEntries(_work).Select(path => Path.GetFileName(path)).Order(StringComparer.Ordinal).ToArray();

        public string[] Snapshot() =>
            Directory.GetFileSystemEntries(_work, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal).Select(Describe).ToArray();

        // The linker was given a private path, which is gone afterwards.
        public void AssertLinkedPrivately(Driver driver)
        {
            string[] log = File.ReadAllLines(Log);
            string staged = Path.GetFullPath(log[0], _work);
            Assert.False(File.Exists(staged), staged);
            if (driver.SelfHosted)
            {
                string reserved = Path.GetDirectoryName(staged)!;
                Assert.Matches(@"/\.vib-[0-9A-F]{32}$", reserved);
                Assert.Equal("700", log[1]);
                Assert.False(Directory.Exists(reserved), reserved);
            }
            else
            {
                Assert.StartsWith(".vib-", Path.GetFileName(staged), StringComparison.Ordinal);
            }
        }

        // No private binary or scratch IR is left in the temporary directory.
        public void AssertNoTemporaryFile() => Assert.DoesNotContain(Directory.GetFileSystemEntries(_temp),
            path => Path.GetFileName(path).Contains("vib", StringComparison.Ordinal));

        public void Dispose() => Directory.Delete(_root, recursive: true);

        private string Describe(string path)
        {
            string name = Path.GetRelativePath(_work, path);
            if (new FileInfo(path).LinkTarget is string target) return $"{name} -> {target}";
            if (Directory.Exists(path)) return $"{name}/";
            return $"{name} {File.GetUnixFileMode(path)} {Convert.ToHexString(File.ReadAllBytes(path))}";
        }
    }
}
