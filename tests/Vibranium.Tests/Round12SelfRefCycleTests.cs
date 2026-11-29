using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Xunit;

namespace Vibranium.Tests;

// Self-hosted twin of N105 (self-fix-refcycle): managed vib-self (and vib-stage2 when VIBRANIUM_TEST_STAGE2 is set, as the
// release parity gate does) reports exactly Stage-0's ID set on every row of Round12RefCycleTests.
internal static class SelfRefCycleParity
{
    private static string Src => Path.Combine(Round11AuditAssertions.RepoRoot, "src");

    internal static void AssertSelfIds(string shape, string source, string ids)
    {
        string dir = Path.Combine(Path.GetTempPath(), $"vibranium-self-refcycle-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            string path = Path.Combine(dir, "Program.cs");
            File.WriteAllText(path, source, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            string[] expected = ids.Length == 0 ? [] : ids.Split(',');
            AssertIds(shape, "vib-self", Round12RuleWitness.Run(Round11AuditAssertions.DotnetExe, null,
                Round11AuditAssertions.SelfCompiler, "check", path, "--sysroot", Src), expected);
            if (Environment.GetEnvironmentVariable("VIBRANIUM_TEST_STAGE2") is string stage2 && stage2.Length > 0)
                AssertIds(shape, "vib-stage2", Round12RuleWitness.Run(stage2, null, "check", path, "--sysroot", Src), expected);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private static void AssertIds(string shape, string who, (int Exit, string Out, string Err) run, string[] expected)
    {
        string output = run.Out + run.Err;
        string[] actual = Regex.Matches(output, @"VIB\d{3}").Select(m => m.Value).Distinct().Order(StringComparer.Ordinal).ToArray();
        Assert.True((run.Exit != 0) == (actual.Length > 0), $"{shape}: {who} exit {run.Exit} disagrees with its diagnostics:\n{output}");
        Assert.True(actual.SequenceEqual(expected), $"{shape}: {who} reported [{string.Join(",", actual)}], expected [{string.Join(",", expected)}]\n{output}");
    }
}

public sealed class Round12SelfRefCycleUafTests
{
    [Theory]
    [MemberData(nameof(Round12RefCycleTests.UseAfterFreeRows), MemberType = typeof(Round12RefCycleTests))]
    public void SelfRejectsUseAfterFreeRow_ExactlyVib003(string shape, string source) =>
        SelfRefCycleParity.AssertSelfIds(shape, source, "VIB003");
}

public sealed class Round12SelfRefCycleConservativeTests
{
    [Theory]
    [MemberData(nameof(Round12RefCycleTests.ConservativeRows), MemberType = typeof(Round12RefCycleTests))]
    public void SelfRejectsConservativeRow_ExactlyVib003(string shape, string source) =>
        SelfRefCycleParity.AssertSelfIds(shape, source, "VIB003");
}

public sealed class Round12SelfRefCycleControlTests
{
    [Theory]
    [MemberData(nameof(Round12RefCycleTests.ControlRows), MemberType = typeof(Round12RefCycleTests))]
    public void SelfControlRow_HasStage0Ids(string shape, string source, string ids) =>
        SelfRefCycleParity.AssertSelfIds(shape, source, ids);

    // e47 (RP §3): not in Round12RefCycleTests; a cursor by `ref` is VIB000 at the parameter, and the call is VIB003.
    private const string E47 = """
        Option<Node> a = Some(new Node(1, Some(new Node(2, None))));
        ref Option<Node> rx = ref a;
        var m = rx.AsMut();
        if (m is Some<Node>(var k)) rx = ref k.Next;
        CutRef(ref m);
        rx = Some(new Node(7, None));
        WriteLine(a.IsSome);
        static void CutRef(ref OptionMut<Node> c) { c.Set(None); }
        public sealed class Node(int v, Option<Node> next) { public int V = v; public Option<Node> Next = next; }
        """;

    [Fact]
    public async Task E47CursorRefArg_AllFrontendsReportVib000AndVib003()
    {
        await Round12SwitchGuardBorrowTests.AssertRoslynIdsAsync("e47-cursor-ref-arg", E47, "VIB000,VIB003");
        SelfRefCycleParity.AssertSelfIds("e47-cursor-ref-arg", E47, "VIB000,VIB003");
    }
}
