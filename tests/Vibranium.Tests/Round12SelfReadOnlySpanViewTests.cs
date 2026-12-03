using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace Vibranium.Tests;

// Self-hosted twin of N118 + N128 (self-fix-rbwrap MR 1): managed vib-self (and vib-stage2 when VIBRANIUM_TEST_STAGE2 is set)
// reports Stage-0's ID set on every row of Round12ReadOnlySpanViewTests, except the subset-cut rows listed in Overrides.
// A mutable Span reached through a read-only path (an `in` parameter, a `ref readonly` local) is a read-only view, so taking it
// as a mutable Span value (a by-value argument, an extension `this`, a constructor argument, a `foreach (ref ...)` source) is
// VIB004 on vib-self as on Stage-0. N128 (a mutating call on an element of a ReadOnlySpan, by a plain or from-end index) was
// already VIB004 on vib-self; its rows are pinned here.
//
// All 93 rows are covered once, with no copied sources: the 39 RejectRows and 29 ControlRows run here through
// SelfRefCycleParity.AssertSelfIds, and the 25 AcceptedRows already run vib-self (and both native pipelines) in
// Round12ReadOnlySpanViewTests.SoundRows_AcceptWithNativeParity, because Round12RuleWitness.AcceptAsync asserts that vib-self
// accepts the witness.
public sealed class Round12SelfReadOnlySpanViewTests
{
    // Control rows whose vib-self ID set differs from Stage-0's (Round12ReadOnlySpanViewTests.ControlRows), as a subset cut:
    // - b02: `foreach (ref ...)` over a `ref readonly Span<int>` local. vib-self cuts the ref local of a view type with VIB000
    //   ("Ref local cannot alias borrowed view"), and the foreach source is then a copy of the Span behind the ref local, which
    //   is VIB005 (move out of a borrow) rather than Stage-0's VIB004.
    // - z02: a user `ref struct` is outside the vib-self subset (VIB000 at parse time), so the checker never runs.
    // a10 (the same ref local cut with a by-value argument) and e10 (a `ref readonly` parameter, VIB000 at parse time) need no
    // override: a10 is VIB000 plus the N118 VIB004, and e10 is VIB000 alone, both as on Stage-0.
    private static readonly (string Shape, string Ids)[] Overrides =
    [
        ("b118-b02-foreach-ref-refro-local", "VIB000,VIB005"),
        ("b118-z02-ref-struct-span-field-readonly-member", "VIB000"),
    ];

    private static string SelfIds(string shape, string stage0Ids)
    {
        foreach ((string overrideShape, string overrideIds) in Overrides)
        {
            if (overrideShape == shape) return overrideIds;
        }
        return stage0Ids;
    }

    [Theory]
    [MemberData(nameof(Round12ReadOnlySpanViewTests.RejectRows), MemberType = typeof(Round12ReadOnlySpanViewTests))]
    public void SelfRejectsReadOnlySpanViewRow_ExactlyVib004(string shape, string source) =>
        SelfRefCycleParity.AssertSelfIds(shape, source, "VIB004");

    public static IEnumerable<object[]> SelfControlRows()
    {
        foreach (object[] row in Round12ReadOnlySpanViewTests.ControlRows())
        {
            string shape = (string)row[0];
            yield return [shape, row[1], SelfIds(shape, (string)row[2])];
        }
    }

    [Theory]
    [MemberData(nameof(SelfControlRows))]
    public void SelfControlRow_HasExpectedIds(string shape, string source, string ids) =>
        SelfRefCycleParity.AssertSelfIds(shape, source, ids);

    // A stale override (a renamed row, or one that now equals Stage-0's set) fails here instead of silently going unused.
    [Fact]
    public void SelfOverridesAreExact()
    {
        var stage0 = new Dictionary<string, string>();
        foreach (object[] row in Round12ReadOnlySpanViewTests.ControlRows())
        {
            stage0[(string)row[0]] = (string)row[2];
        }
        foreach ((string shape, string ids) in Overrides)
        {
            Assert.True(stage0.TryGetValue(shape, out string? stage0Ids), $"{shape}: override names no ControlRows row");
            Assert.NotEqual(stage0Ids, ids);
        }
    }

    // The 93 rows of Round12ReadOnlySpanViewTests: 39 reject + 29 control are pinned above, and 25 accepted rows run vib-self there.
    [Fact]
    public void AllNinetyThreeRowsAreCovered()
    {
        var rejects = Round12ReadOnlySpanViewTests.RejectRows().ToArray();
        var controls = Round12ReadOnlySpanViewTests.ControlRows().ToArray();
        var accepts = Round12ReadOnlySpanViewTests.AcceptedRows().ToArray();
        Assert.Equal(39, rejects.Length);
        Assert.Equal(29, controls.Length);
        Assert.Equal(25, accepts.Length);
        Assert.Equal(93, rejects.Concat(controls).Concat(accepts)
            .Select(row => (string)row[0]).Distinct(StringComparer.Ordinal).Count());
    }
}
