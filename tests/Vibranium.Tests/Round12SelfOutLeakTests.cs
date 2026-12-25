using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Xunit;

namespace Vibranium.Tests;

// N131/N138/N139: reuse the Stage-0 tables for vib-self. Accepted rows run natively with ASan/LSan at -O0 and -O3;
// rejected rows compare exact distinct diagnostic ID sets. Overrides pin known divergences: subset cuts and
// diagnostic-set differences on programs both frontends reject.
internal static class SelfOutLeakParity
{
    internal static readonly (string Shape, string Ids)[] Overrides =
    [
        ("lin01-linear-out-param", "VIB000"),  // Pre-existing vib-self subset cut; Stage-0 also reports VIB006.
        ("p68-later-interp-string", "VIB000"), // Pre-existing vib-self subset cut; Stage-0 also reports VIB004.
        ("c08b-n90-in-copy-out-self", "VIB000"),          // Subset cut: `in` argument from a temporary; Stage-0 VIB002.
        ("h04-n90-in-arg-last-move", "VIB000"),           // Subset cut: `in` argument from a temporary; Stage-0 VIB003.
        ("h05-n90-in-arg-out-other-box", "VIB000"),       // Subset cut: `in` argument from a temporary; Stage-0 accepts.
        ("k05-cur-switch-when-ref-later", "VIB000,VIB003,VIB004"), // Both reject; vib-self adds a subset cut.
        ("c08-n90-wrap-copy-out-self", "VIB002,VIB003"),  // Both reject; vib-self also reports the held write.
        ("e09-overlap-out-vec-as-rospan", "VIB002,VIB003"), // Both reject; vib-self also checks the view read at activation.
        ("e09b-overlap-out-vec-as-rospan-3arg", "VIB002,VIB003"), // Both reject; vib-self also reports VIB003.
        ("neg11-outvar-out-tail-cond", "VIB002"),         // Both reject; vib-self omits Stage-0's VIB003.
    ];

    private static string? Override(string shape)
    {
        foreach (var row in Overrides)
            if (row.Shape == shape) return row.Ids;
        return null;
    }

    internal static string IdSet(string expected) =>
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
    public static IEnumerable<object[]> Rows() => SelfOutLeakParity.Accepted(Round12OutLeakTests.BoundaryAndControlPositiveRows());

    [Theory]
    [MemberData(nameof(Rows))]
    public Task SelfAccepts(string shape, string source, string stdout, int exit, string stderr) =>
        SelfOutLeakParity.Accept(shape, source, stdout, exit, stderr);
}

public sealed class Round12SelfOutLeakRejectTests
{
    public static IEnumerable<object[]> Rows() => SelfOutLeakParity.Ids(Round12OutLeakTests.RejectRows(), Round12OutLeakTests.NonCopyOutLeakFixedRows());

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
            .Concat(Round12N139N138Tests.LargerDiagnosticSetRows())
            .Concat(Round12N139N138Tests.CursorReassignmentRows()),
        Round12N139N138Tests.CursorBindingControlRows());

    [Theory]
    [MemberData(nameof(Rows))]
    public void SelfIdsMatch(string shape, string source, string ids) => SelfRefCycleParity.AssertSelfIds(shape, source, ids);

    [Fact]
    public void SelfOverridesAreExact()
    {
        (string Shape, string Ids)[] expected =
        [
            ("c08-n90-wrap-copy-out-self", "VIB002,VIB003"),
            ("c08b-n90-in-copy-out-self", "VIB000"),
            ("e09-overlap-out-vec-as-rospan", "VIB002,VIB003"),
            ("e09b-overlap-out-vec-as-rospan-3arg", "VIB002,VIB003"),
            ("h04-n90-in-arg-last-move", "VIB000"),
            ("h05-n90-in-arg-out-other-box", "VIB000"),
            ("k05-cur-switch-when-ref-later", "VIB000,VIB003,VIB004"),
            ("lin01-linear-out-param", "VIB000"),
            ("neg11-outvar-out-tail-cond", "VIB002"),
            ("p68-later-interp-string", "VIB000"),
        ];
        Assert.Equal(expected, SelfOutLeakParity.Overrides.OrderBy(row => row.Shape, StringComparer.Ordinal).ToArray());
        var reEmittedAccepts = Round12N139N138Tests.CursorBindingControlRows()
            .Concat(Round12OutLeakTests.NonCopyOutLeakFixedRows());
        var otherAccepts = Round12OutLeakTests.BoundaryAndControlPositiveRows()
            .Concat(Round12N139N138Tests.SelfAssignFromOutFixedRows())
            .Concat(Round12N139N138Tests.SelfAssignControlRows());
        var rejects = Round12OutLeakTests.RejectRows()
            .Concat(Round12N139N138Tests.RefOnCursorBindingWithLaterArgsRows())
            .Concat(Round12N139N138Tests.UnchangedRejectRows())
            .Concat(Round12N139N138Tests.LargerDiagnosticSetRows())
            .Concat(Round12N139N138Tests.CursorReassignmentRows());
        string[] acceptedOnStage0 = ["h05-n90-in-arg-out-other-box"];
        foreach ((string shape, string ids) in SelfOutLeakParity.Overrides)
        {
            Assert.DoesNotContain(otherAccepts, row => (string)row[0] == shape);
            string stage0Ids = Assert.Single(reEmittedAccepts.Select(row => (Shape: (string)row[0], Ids: ""))
                .Concat(rejects.Select(row => (Shape: (string)row[0], Ids: SelfOutLeakParity.IdSet((string)row[2])))),
                row => row.Shape == shape).Ids;
            Assert.Equal(acceptedOnStage0.Contains(shape), stage0Ids.Length == 0);
            Assert.NotEqual(stage0Ids, ids);
        }
    }
}
