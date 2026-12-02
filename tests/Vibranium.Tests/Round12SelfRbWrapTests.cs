using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace Vibranium.Tests;

// Self-hosted diagnostics for guard borrows (N91) and out reservations (N116).
public sealed class Round12SelfRbWrapTests
{
    private static bool IsMr2Row(string shape) =>
        shape.StartsWith("a91-", StringComparison.Ordinal) || shape.StartsWith("a116-", StringComparison.Ordinal);

    // Rows whose vib-self ID set differs from Stage-0's (Round12RbWrapTests.RejectRows are exactly VIB003; ControlRows carry
    // their own set). a116-l01 has no override: both frontends report {VIB002}.
    // - a91-t04: Stage-0 reports {VIB003}. Self reports VIB003 and also VIB005: the arm `var z` binds the whole OptionRef scrutinee,
    //   and vib-self rebuilds an owning Option from the borrowed payload binding (EmitWholeUnionArmTest), which moves a non-Copy
    //   payload out of a borrowed place. Fixing that changes the whole-union arm lowering, not one line, so it stays known.
    // - a91-k34 (control): Stage-0 accepts all three by-value rebinding statements. Self has a false reject, VIB003, that
    //   predates this change (no switch guard is involved, so N91 does not touch it).
    // - a116-q3-01 (control): Stage-0 reports {VIB002,VIB003}; self defers sibling preparation overlaps to the pairwise
    //   call check and rejects with {VIB002}. Changing that deferral for all `out` pairs would also change straight-line calls.
    // - a116-x03 (control): Stage-0 reports {VIB000,VIB003,VIB006}. Self reports only VIB000, a subset cut on the row.
    private static readonly (string Shape, string Ids)[] Overrides =
    [
        ("a91-t04-optref-var-arm", "VIB003,VIB005"),
        ("a91-k34-L7-operand-then-rebind", "VIB003"),
        ("a116-q3-01-outvar-out-tail-cond", "VIB002"),
        ("a116-x03-linear-cond-assign", "VIB000"),
    ];

    private static string SelfIds(string shape, string stage0Ids)
    {
        foreach ((string overrideShape, string overrideIds) in Overrides)
        {
            if (overrideShape == shape) return overrideIds;
        }
        return stage0Ids;
    }

    public static IEnumerable<object[]> SelfRejectRows()
    {
        foreach (object[] row in Round12RbWrapTests.RejectRows())
        {
            string shape = (string)row[0];
            if (IsMr2Row(shape)) yield return [shape, row[1], SelfIds(shape, "VIB003")];
        }
    }

    [Theory]
    [MemberData(nameof(SelfRejectRows))]
    public void SelfRejectRow_HasExpectedIds(string shape, string source, string ids) =>
        SelfRefCycleParity.AssertSelfIds(shape, source, ids);

    public static IEnumerable<object[]> SelfControlRows()
    {
        foreach (object[] row in Round12RbWrapTests.ControlRows())
        {
            string shape = (string)row[0];
            if (IsMr2Row(shape)) yield return [shape, row[1], SelfIds(shape, (string)row[2])];
        }
    }

    [Theory]
    [MemberData(nameof(SelfControlRows))]
    public void SelfControlRow_HasExpectedIds(string shape, string source, string ids) =>
        SelfRefCycleParity.AssertSelfIds(shape, source, ids);

    // Self-only rows (the Stage-0 pins are deferred to a Stage-0 test PR): valid programs that must stay accepted.
    // N116 stops recording an out reservation as a two-phase one, so none of these may become a false reject:
    // - an out target reached through a ref local, used afterwards through that ref local;
    // - an out target and a later by-value argument that are disjoint fields of one struct;
    // - an earlier by-value read of the out target, which is evaluated before the out borrow begins (the order is what matters).
    // N91 only covers the guard: after it ends, the arm body may rebind the scrutinee parameter again.
    public static IEnumerable<object[]> SelfAcceptedRows()
    {
        yield return ["self-n116-out-field-through-ref-local", """
            S s = new S();
            ref S rs = ref s;
            WriteLine(F(out rs.X, 1));
            WriteLine(rs.X);
            static int F(out int a, int b) { a = 5; return a + b; }
            public struct S { public int X; }
            """];
        yield return ["self-n116-out-field-disjoint-later-field", """
            S s = new S();
            WriteLine(F(out s.X, s.Y));
            WriteLine(s.X);
            static int F(out int a, int b) { a = 5; return a + b; }
            public struct S { public int X; public int Y; }
            """];
        yield return ["self-n116-read-then-out-same-local", """
            int y = 3;
            WriteLine(F(y, out y));
            WriteLine(y);
            static int F(int a, out int b) { b = a + 4; return a; }
            """];
        foreach ((string shape, string guarded, string fallback, string guardResult) in new[]
        {
            ("self-n91-rebind-in-arm-body-after-guard", "1", "Take(m = n)", "false"),
            ("self-n91-rebind-in-selected-arm-after-guard", "Take(m = n)", "1", "true"),
        })
        {
            yield return [shape, $$"""
                Option<Box> x = Some(new Box(1));
                Option<Box> y = None;
                WriteLine(G(x.AsRef(), y.AsRef()));
                static int G(OptionRef<Box> m, OptionRef<Box> n) => m switch { Some<Box> when Re() => {{guarded}}, _ => {{fallback}} };
                static bool Re() => {{guardResult}};
                static int Take(OptionRef<Box> z) => z.IsSome ? 5 : 3;
                public sealed class Box(int v) { public int V = v; }
                """];
        }
    }

    [Theory]
    [MemberData(nameof(SelfAcceptedRows))]
    public void SelfAcceptsValidRow(string shape, string source) =>
        SelfRefCycleParity.AssertSelfIds(shape, source, "");

    [Theory]
    [InlineData("self-assignment-snapshot-unassigned-target", "", "VIB001,VIB003")]
    [InlineData("self-assignment-snapshot-initialized-target", " = 0", "VIB003")]
    public void SelfAssignmentSnapshot_HasExpectedIds(string shape, string initializer, string ids) =>
        SelfRefCycleParity.AssertSelfIds(shape, $$"""
            WriteLine(Run(true));
            WriteLine(Run(false));
            static int Run(bool chooseX)
            {
                int x{{initializer}};
                int other = 0;
                ref int dest = ref other;
                if (chooseX) { x = 3; dest = ref x; }
                dest = Touch(ref x) + 1;
                return 0;
            }
            static int Touch(ref int p) { p = 5; return 7; }
            """, ids);

    [Theory]
    [InlineData("self-n116-out-deep-sibling", "Y", "")]
    [InlineData("self-n116-out-deep-same-leaf", "X", "VIB003")]
    public void SelfDeepOutRead_HasExpectedIds(string shape, string readField, string ids) =>
        SelfRefCycleParity.AssertSelfIds(shape, $$"""
            Root r = new Root();
            r.M.L.Y = 7;
            WriteLine(F(out r.M.L.X, r.M.L.{{readField}}));
            static int F(out int a, int b) { a = 5; return b; }
            public struct Root { public Mid M; }
            public struct Mid { public Leaf L; }
            public struct Leaf { public int X; public int Y; }
            """, ids);

    // A stale override (a renamed row, or one that now equals Stage-0's set) fails here instead of silently going unused.
    [Fact]
    public void SelfOverridesAreExact()
    {
        var stage0 = new Dictionary<string, string>();
        foreach (object[] row in Round12RbWrapTests.RejectRows())
        {
            stage0[(string)row[0]] = "VIB003";
        }
        foreach (object[] row in Round12RbWrapTests.ControlRows())
        {
            stage0[(string)row[0]] = (string)row[2];
        }
        foreach ((string shape, string ids) in Overrides)
        {
            Assert.True(IsMr2Row(shape), $"{shape}: override is outside the a91-/a116- rows this file covers");
            Assert.True(stage0.TryGetValue(shape, out string? stage0Ids), $"{shape}: override names no RejectRows or ControlRows row");
            Assert.NotEqual(stage0Ids, ids);
        }
    }

    // Pin the branching-tail divergence without changing the straight-line pair's parity.
    [Fact]
    public void OutPairRows_HaveExpectedFrontendSets()
    {
        var control = new Dictionary<string, string>();
        foreach (object[] row in Round12RbWrapTests.ControlRows())
        {
            control[(string)row[0]] = (string)row[2];
        }
        Assert.Equal("VIB002,VIB003", control["a116-q3-01-outvar-out-tail-cond"]);
        Assert.Equal("VIB002", control["a116-l01-outvar-then-out-same-call"]);
        Assert.Equal("VIB002", SelfIds("a116-q3-01-outvar-out-tail-cond", control["a116-q3-01-outvar-out-tail-cond"]));
        Assert.Equal("VIB002", SelfIds("a116-l01-outvar-then-out-same-call", control["a116-l01-outvar-then-out-same-call"]));
        Assert.DoesNotContain(Overrides, o => o.Shape.StartsWith("a116-l01", StringComparison.Ordinal));
    }

    // The a91-/a116- rows of Round12RbWrapTests: 47 reject + 13 control are pinned above, and 49 accepted rows run vib-self there.
    [Fact]
    public void AllMr2RowsAreCovered()
    {
        Assert.Equal(47, SelfRejectRows().Count());
        Assert.Equal(13, SelfControlRows().Count());
        Assert.Equal(49, Round12RbWrapTests.AcceptedRows().Count(row => IsMr2Row((string)row[0])));
        Assert.Equal(10, SelfRejectRows().Count(row => ((string)row[0]).StartsWith("a91-", StringComparison.Ordinal)));
        Assert.Equal(6, SelfControlRows().Count(row => ((string)row[0]).StartsWith("a91-", StringComparison.Ordinal)));
    }
}
