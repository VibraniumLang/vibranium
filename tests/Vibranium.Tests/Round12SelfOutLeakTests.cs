using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Xunit;

namespace Vibranium.Tests;

// N131/N138/N139: reuse the Stage-0 tables for vib-self. Accepted rows run natively with ASan/LSan at -O0 and -O3;
// rejected rows compare exact distinct diagnostic ID sets. Overrides list only main-ruled, pre-existing vib-self
// divergences (measured on the unfixed base): N130 cursor rebinding, subset cuts, diagnostic-set differences on
// programs both frontends reject, and the N146 false reject.
internal static class SelfOutLeakParity
{
    internal static readonly (string Shape, string Ids)[] Overrides =
    [
        ("a23-cur-assign-new", "VIB004"),      // N130: rebind the cursor to a new value.
        ("a25-cur-assign-call", "VIB004"),     // N130: rebind the cursor from a call.
        ("a53-rvcur-assign-new", "VIB004"),    // N130: rebind the rvalue cursor to a new value.
        ("q1k-assign-re-out-other", "VIB004"), // N130: rebind the cursor from a call with a disjoint out.
        ("lin01-linear-out-param", "VIB000"),  // Pre-existing vib-self subset cut; Stage-0 also reports VIB006.
        ("p68-later-interp-string", "VIB000"), // Pre-existing vib-self subset cut; Stage-0 also reports VIB004.
        ("c08b-n90-in-copy-out-self", "VIB000"),          // Subset cut: `in` argument from a temporary; Stage-0 VIB002.
        ("h04-n90-in-arg-last-move", "VIB000"),           // Subset cut: `in` argument from a temporary; Stage-0 VIB003.
        ("h05-n90-in-arg-out-other-box", "VIB000"),       // Subset cut: `in` argument from a temporary; Stage-0 accepts.
        ("k05-cur-switch-when-ref-later", "VIB000,VIB003,VIB004"), // Both reject; vib-self adds a subset cut.
        ("c08-n90-wrap-copy-out-self", "VIB002,VIB003"),  // Both reject; vib-self also reports the held write.
        ("e09b-overlap-out-vec-as-rospan-3arg", "VIB002,VIB003"), // Both reject; vib-self also reports VIB003.
        ("neg11-outvar-out-tail-cond", "VIB002"),         // Both reject; vib-self omits Stage-0's VIB003.
        ("p43-ref-return-out-with-later-arg", "VIB003"),  // N146: vib-self falsely rejects; Stage-0 accepts.
    ];

    private static string? Override(string shape)
    {
        foreach (var row in Overrides)
            if (row.Shape == shape) return row.Ids;
        return null;
    }

    private static string IdSet(string expected) =>
        string.Join(",", Regex.Matches(expected, @"VIB\d{3}").Select(m => m.Value).Distinct().Order(StringComparer.Ordinal));

    internal static IEnumerable<object[]> Accepted(IEnumerable<object[]> rows)
    {
        foreach (object[] row in rows)
            if (Override((string)row[0]) is null)
                yield return row.Length == 3 ? [row[0], row[1], row[2], 0, ""] : row;
    }

    internal static IEnumerable<object[]> Ids(IEnumerable<object[]> rejects, IEnumerable<object[]> accepted)
    {
        foreach (object[] row in rejects)
            yield return [row[0], row[1], Override((string)row[0]) ?? IdSet((string)row[2])];
        foreach (object[] row in accepted)
            if (Override((string)row[0]) is string ids)
                yield return [row[0], row[1], ids];
    }

    internal static Task Accept(string shape, string source, string stdout, int exit, string stderr)
    {
        _ = shape;
        return Round12SelfSwitchGuardBorrowTests.AssertSelfRuntimeAsync(source, stdout, exit, stderr);
    }
}

public sealed class Round12SelfOutLeakFixedTests
{
    public static IEnumerable<object[]> Rows() => SelfOutLeakParity.Accepted(Round12OutLeakTests.NonCopyOutLeakFixedRows());

    [Theory]
    [MemberData(nameof(Rows))]
    public Task SelfAccepts(string shape, string source, string stdout, int exit, string stderr) =>
        SelfOutLeakParity.Accept(shape, source, stdout, exit, stderr);
}

public sealed class Round12SelfOutLeakControlTests
{
    public static IEnumerable<object[]> Rows()
    {
        foreach (object[] row in SelfOutLeakParity.Accepted(Round12OutLeakTests.BoundaryAndControlPositiveRows()))
            yield return row;
        yield return ["moved-out-then-move-disjoint", """
            var y = new Box(1);
            Consume(y);
            var other = new Box(2);
            WriteLine(FMove(out y, other));
            WriteLine(y.V);
            static void Consume(Box b) { }
            static int FMove(out Box dst, Box old) { dst = new Box(7); return old.V; }
            sealed class Box(int v) { public int V = v; }
            """, "2\n7\n", 0, ""];
    }

    [Theory]
    [MemberData(nameof(Rows))]
    public Task SelfAccepts(string shape, string source, string stdout, int exit, string stderr) =>
        SelfOutLeakParity.Accept(shape, source, stdout, exit, stderr);
}

public sealed class Round12SelfOutLeakRejectTests
{
    public static IEnumerable<object[]> Rows()
    {
        foreach (object[] row in SelfOutLeakParity.Ids(Round12OutLeakTests.RejectRows(), Round12OutLeakTests.NonCopyOutLeakFixedRows()))
            yield return row;
        // Stage-0 reports both the use of the moved value and the out reservation conflict.
        yield return ["moved-out-then-move-same-local", """
            var y = new Box(1);
            Consume(y);
            WriteLine(FMove(out y, y));
            static void Consume(Box b) { }
            static int FMove(out Box dst, Box old) { dst = new Box(7); return old.V; }
            sealed class Box(int v) { public int V = v; }
            """, "VIB001,VIB003"];
    }

    [Theory]
    [MemberData(nameof(Rows))]
    public void SelfIdsMatch(string shape, string source, string ids) => SelfRefCycleParity.AssertSelfIds(shape, source, ids);
}

public sealed class Round12SelfN138FixedTests
{
    public static IEnumerable<object[]> Rows() => SelfOutLeakParity.Accepted(Round12N139N138Tests.SelfAssignFromOutFixedRows());

    [Theory]
    [MemberData(nameof(Rows))]
    public Task SelfAccepts(string shape, string source, string stdout, int exit, string stderr) =>
        SelfOutLeakParity.Accept(shape, source, stdout, exit, stderr);
}

public sealed class Round12SelfN138ControlTests
{
    public static IEnumerable<object[]> Rows() => SelfOutLeakParity.Accepted(Round12N139N138Tests.SelfAssignControlRows());

    [Theory]
    [MemberData(nameof(Rows))]
    public Task SelfAccepts(string shape, string source, string stdout, int exit, string stderr) =>
        SelfOutLeakParity.Accept(shape, source, stdout, exit, stderr);
}

public sealed class Round12SelfN139ControlTests
{
    public static IEnumerable<object[]> Rows() => SelfOutLeakParity.Accepted(Round12N139N138Tests.CursorBindingControlRows());

    [Theory]
    [MemberData(nameof(Rows))]
    public Task SelfAccepts(string shape, string source, string stdout, int exit, string stderr) =>
        SelfOutLeakParity.Accept(shape, source, stdout, exit, stderr);
}

public sealed class Round12SelfN139N138RejectTests
{
    public static IEnumerable<object[]> Rows() => SelfOutLeakParity.Ids(
        Round12N139N138Tests.RefOnCursorBindingWithLaterArgsRows()
            .Concat(Round12N139N138Tests.UnchangedRejectRows())
            .Concat(Round12N139N138Tests.LargerDiagnosticSetRows()),
        Round12N139N138Tests.CursorBindingControlRows());

    [Theory]
    [MemberData(nameof(Rows))]
    public void SelfIdsMatch(string shape, string source, string ids) => SelfRefCycleParity.AssertSelfIds(shape, source, ids);

    [Fact]
    public void SelfOverridesAreExact()
    {
        (string Shape, string Ids)[] expected =
        [
            ("a23-cur-assign-new", "VIB004"),
            ("a25-cur-assign-call", "VIB004"),
            ("a53-rvcur-assign-new", "VIB004"),
            ("c08-n90-wrap-copy-out-self", "VIB002,VIB003"),
            ("c08b-n90-in-copy-out-self", "VIB000"),
            ("e09b-overlap-out-vec-as-rospan-3arg", "VIB002,VIB003"),
            ("h04-n90-in-arg-last-move", "VIB000"),
            ("h05-n90-in-arg-out-other-box", "VIB000"),
            ("k05-cur-switch-when-ref-later", "VIB000,VIB003,VIB004"),
            ("lin01-linear-out-param", "VIB000"),
            ("neg11-outvar-out-tail-cond", "VIB002"),
            ("p43-ref-return-out-with-later-arg", "VIB003"),
            ("p68-later-interp-string", "VIB000"),
            ("q1k-assign-re-out-other", "VIB004"),
        ];
        Assert.Equal(expected, SelfOutLeakParity.Overrides.OrderBy(row => row.Shape, StringComparer.Ordinal).ToArray());
        var stage0Accepted = Round12N139N138Tests.CursorBindingControlRows()
            .Concat(Round12OutLeakTests.NonCopyOutLeakFixedRows())
            .Select(row => (string)row[0]).ToHashSet(StringComparer.Ordinal);
        string[] acceptedOnStage0 = ["a23-cur-assign-new", "a25-cur-assign-call", "a53-rvcur-assign-new", "h05-n90-in-arg-out-other-box",
            "p43-ref-return-out-with-later-arg", "q1k-assign-re-out-other"];
        foreach ((string shape, _) in SelfOutLeakParity.Overrides)
            Assert.Equal(acceptedOnStage0.Contains(shape), stage0Accepted.Contains(shape));
    }
}
