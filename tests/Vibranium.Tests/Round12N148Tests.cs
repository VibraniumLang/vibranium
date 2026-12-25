using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Vibranium.Cli;
using Vibranium.Frontend.Roslyn;
using Xunit;

namespace Vibranium.Tests;

// N148: a struct method without [UnscopedRef] can't return a borrow that reaches storage through a union payload. The call side
// (StructContainsIndirectOrViewField) relies on this: it doesn't look into payloads. Relax both rules together or neither.
public sealed class Round12N148Tests
{
    private const string Node = "\npublic sealed class Node(int v) { public int V = v; public Vec<byte> Text = [(byte)'a', (byte)'b']; }\n";
    private const string Link = "\npublic sealed class Node(int v, Option<Node> next) { public int V = v; public Option<Node> Next = next; }\n";

    public static IEnumerable<object[]> PayloadRows()
    {
        yield return ["option-ref", """
            var s = new Slot(Some(new Node(1)));
            ref int r = ref s.First();
            s.Item = None;
            WriteLine(r);
            public struct Slot(Option<Node> item) { public Option<Node> Item = item; public ref int First() => ref Item.UnwrapMut().V; }
            """ + Node];
        yield return ["option-span", """
            var s = new Slot(Some(new Node(1)));
            Span<byte> d = s.Data();
            s.Item = None;
            WriteLine(d[0]);
            public struct Slot(Option<Node> item) { public Option<Node> Item = item; public Span<byte> Data() => Item.UnwrapMut().Text.AsSpan(); }
            """ + Node];
        yield return ["option-readonlyspan-pattern", """
            var s = new Slot(Some(new Node(1)));
            ReadOnlySpan<byte> t = s.View();
            s.Item = None;
            WriteLine(t);
            public struct Slot(Option<Node> item)
            {
                public Option<Node> Item = item;
                public readonly ReadOnlySpan<byte> View() { if (Item is Some<Node>(var n)) return n.Text.AsReadOnlySpan(); return ""u8; }
            }
            """ + Node];
        yield return ["option-optionref", """
            var s = new Slot(Some(new Node(1, Some(new Node(2, None)))));
            var c = s.Tail();
            s.Item = None;
            if (c is Some<Node>(var m)) WriteLine(m.V);
            public struct Slot(Option<Node> item) { public Option<Node> Item = item; public OptionRef<Node> Tail() => Item.UnwrapMut().Next.AsRef(); }
            """ + Link];
        yield return ["option-optionmut", """
            var s = new Slot(Some(new Node(1, Some(new Node(2, None)))));
            var c = s.Tail();
            s.Item = None;
            if (c is Some<Node>(var m)) WriteLine(m.V);
            public struct Slot(Option<Node> item) { public Option<Node> Item = item; public OptionMut<Node> Tail() => Item.UnwrapMut().Next.AsMut(); }
            """ + Link];
        yield return ["result-ok", """
            var s = new Slot(Ok(new Node(1)));
            ReadOnlySpan<byte> t = s.View();
            s.R = Err(3);
            WriteLine(t);
            public struct Slot(Result<Node, int> r)
            {
                public Result<Node, int> R = r;
                public readonly ReadOnlySpan<byte> View() { if (R is Ok<Node>(var n)) return n.Text.AsReadOnlySpan(); return ""u8; }
            }
            """ + Node];
        yield return ["result-err", """
            var s = new Slot(Err(new Node(1)));
            ReadOnlySpan<byte> t = s.View();
            s.R = Ok(3);
            WriteLine(t);
            public struct Slot(Result<int, Node> r)
            {
                public Result<int, Node> R = r;
                public readonly ReadOnlySpan<byte> View() { if (R is Err<Node>(var n)) return n.Text.AsReadOnlySpan(); return ""u8; }
            }
            """ + Node];
        yield return ["payload-struct-with-class", """
            var s = new Slot(Some(new Holder(new Node(1))));
            ref int r = ref s.First();
            s.Item = None;
            WriteLine(r);
            public struct Holder(Node n) { public Node N = n; }
            public struct Slot(Option<Holder> item) { public Option<Holder> Item = item; public ref int First() => ref Item.UnwrapMut().N.V; }
            """ + Node];
        yield return ["nested-struct", """
            var o = new Outer(new Slot(Some(new Node(1))));
            ref int r = ref o.First();
            o.S.Item = None;
            WriteLine(r);
            public struct Slot(Option<Node> item) { public Option<Node> Item = item; }
            public struct Outer(Slot s) { public Slot S = s; public ref int First() => ref S.Item.UnwrapMut().V; }
            """ + Node];
        yield return ["generic", """
            var s = new Slot<int>(Some(new Cell<int>(1)));
            ref int r = ref s.First();
            s.Item = None;
            WriteLine(r);
            public struct Slot<T>(Option<Cell<T>> item) where T : unmanaged { public Option<Cell<T>> Item = item; public ref T First() => ref Item.UnwrapMut().V; }
            public sealed class Cell<T>(T v) where T : unmanaged { public T V = v; }
            """];
        yield return ["option-asref-pattern", """
            var s = new Slot(Some(new Node(1)));
            ReadOnlySpan<byte> t = s.View();
            s.Item = None;
            WriteLine(t);
            public struct Slot(Option<Node> item)
            {
                public Option<Node> Item = item;
                public readonly ReadOnlySpan<byte> View() { if (Item.AsRef() is Some<Node>(var n)) return n.Text.AsReadOnlySpan(); return ""u8; }
            }
            """ + Node];
        yield return ["option-asmut-pattern", """
            var s = new Slot(Some(new Node(1)));
            ReadOnlySpan<byte> t = s.View();
            s.Item = None;
            WriteLine(t);
            public struct Slot(Option<Node> item)
            {
                public Option<Node> Item = item;
                public ReadOnlySpan<byte> View() { if (Item.AsMut() is Some<Node>(var n)) return n.Text.AsReadOnlySpan(); return ""u8; }
            }
            """ + Node];
        yield return ["option-switch", """
            var s = new Slot(Some(new Node(1)));
            ReadOnlySpan<byte> t = s.View();
            s.Item = None;
            WriteLine(t);
            public struct Slot(Option<Node> item)
            {
                public Option<Node> Item = item;
                public readonly ReadOnlySpan<byte> View() => Item switch { Some<Node>(var n) => n.Text.AsReadOnlySpan(), _ => ""u8 };
            }
            """ + Node];
        yield return ["scoped-helper", """
            var s = new Slot(Some(new Node(1)));
            ref int r = ref s.First();
            s.Item = None;
            WriteLine(r);
            public struct Slot(Option<Node> item)
            {
                public Option<Node> Item = item;
                public ref int First() => ref Get(ref Item);
                static ref int Get(scoped ref Option<Node> o) => ref o.UnwrapMut().V;
            }
            """ + Node];
        // No write after the call: see ExplicitThis for the parity difference there.
        yield return ["explicit-lifetimeof-this", """
            var s = new Slot(Some(new Node(1)));
            WriteLine(s.First());
            public struct Slot(Option<Node> item) { public Option<Node> Item = item; [return: LifetimeOf("this")] public ref int First() => ref Item.UnwrapMut().V; }
            """ + Node];
    }

    [Theory]
    [MemberData(nameof(PayloadRows))]
    public Task PayloadBorrow_IsRejectedInTheBody(string shape, string source)
    {
        _ = shape;
        return Round12RuleWitness.RejectAsync(source, "VIB007", exact: true);
    }

    // Valid today; a wider call-side predicate alone would turn it into VIB003.
    [Fact]
    public Task StaticLabel_StaysUntied() => Round12RuleWitness.AcceptAsync("""
        var s = new Slot(Some(new Node(1)));
        ReadOnlySpan<byte> label = s.Label();
        s.Item = None;
        WriteLine(label);
        public struct Slot(Option<Node> item) { public Option<Node> Item = item; public readonly ReadOnlySpan<byte> Label() => "slot"u8; }
        """ + Node, "slot\n");

    // The supported spelling: [UnscopedRef] ties the result to the receiver.
    private const string Unscoped = """
        public struct Slot(Option<Node> item)
        {
            public Option<Node> Item = item;
            [System.Diagnostics.CodeAnalysis.UnscopedRef] public ref int First() => ref Item.UnwrapMut().V;
        }
        """ + Node;

    [Fact]
    public Task UnscopedRef_IsTied() => Round12RuleWitness.RejectAsync("""
        var s = new Slot(Some(new Node(1)));
        ref int r = ref s.First();
        s.Item = None;
        WriteLine(r);

        """ + Unscoped, "VIB003", exact: true);

    [Fact]
    public Task UnscopedRef_IsUsable() => Round12RuleWitness.AcceptAsync("""
        var s = new Slot(Some(new Node(1)));
        s.First() = 7;
        WriteLine(s.First());
        s.Item = None;
        WriteLine(s.Item.IsSome);

        """ + Unscoped, "7\nFalse\n");

    // Wrapper fields and by-value unwrapping: the payload read is a move out of `this`.
    [Theory]
    [InlineData("Some<Node>", "Some(new Node(1))", "W.Value")]
    [InlineData("Ok<Node>", "Ok(new Node(1))", "W.Value")]
    [InlineData("Err<Node>", "Err(new Node(1))", "W.Error")]
    [InlineData("Option<Node>", "Some(new Node(1))", "W.Unwrap()")]
    public Task WrapperPayload_IsRejected(string type, string value, string payload) => AssertIdsAsync($$"""
        var s = new Slot({{value}});
        WriteLine(s.View());
        public struct Slot({{type}} w) { public {{type}} W = w; public readonly ReadOnlySpan<byte> View() => {{payload}}.Text.AsReadOnlySpan(); }
        """ + Node, ["VIB005", "VIB007"], ["VIB005", "VIB007"]);

    // Binding the option or its payload by value moves it out of `this` (VIB005); the returned view then borrows a local
    // or a temporary (VIB007).
    [Theory]
    [InlineData("if (Item is Some<Node> w) return w.Value.Text.AsReadOnlySpan();")]
    [InlineData("if (Item is var o) return o.Unwrap().Text.AsReadOnlySpan();")]
    public Task BoundPayload_IsRejected(string body) => AssertIdsAsync($$"""
        var s = new Slot(Some(new Node(1)));
        WriteLine(s.View());
        public struct Slot(Option<Node> item) { public Option<Node> Item = item; public readonly ReadOnlySpan<byte> View() { {{body}} return ""u8; } }
        """ + Node, ["VIB005", "VIB007"], ["VIB005", "VIB007"]);

    // `n` owns the moved payload and leaves scope before the return, while the returned view borrows it: VIB003 too.
    [Fact]
    public Task GuardBoundPayload_IsRejected() => AssertIdsAsync("""
        var s = new Slot(Some(new Node(1)));
        WriteLine(s.View());
        public struct Slot(Option<Node> item) { public Option<Node> Item = item; public readonly ReadOnlySpan<byte> View() { if (!Item.IsNone(out var n)) return n.Text.AsReadOnlySpan(); return ""u8; } }
        """ + Node, ["VIB003", "VIB005", "VIB007"], ["VIB003", "VIB005", "VIB007"]);

    // The `this` rule rejects, not a local or temporary owner. vib-self's message names no owner.
    [Fact]
    public void PayloadBorrow_Stage0NamesThis()
    {
        string temp = Directory.CreateTempSubdirectory("vibranium-n148-").FullName;
        try
        {
            string path = Path.Combine(temp, "Program.cs");
            File.WriteAllText(path, (string)PayloadRows().First()[1]);
            var compilation = VibraniumCompilerDriver.CreateCompilationFromPath(path, "Round12N148", includeStd: true);
            Assert.Contains(VibraniumFrontend.CompileAndCheck(compilation).Diagnostics,
                d => d.Id == "VIB007" && d.Message.Contains("'this'", StringComparison.Ordinal));
        }
        finally { Directory.Delete(temp, recursive: true); }
    }

    // Here VIB001 is the only rule that stops the escape: VIB007 doesn't see the loan behind a ref local at `return ref`.
    [Fact]
    public Task PayloadBorrowThroughRefLocal_IsRejected() => Round12RuleWitness.RejectAsync("""
        var s = new Slot(Some(new Node(1)));
        ref int r = ref s.First();
        s.Item = None;
        WriteLine(r);
        public struct Slot(Option<Node> item)
        {
            public Option<Node> Item = item;
            public ref int First() { ref Node n = ref Item.UnwrapMut(); return ref n.V; }
        }
        """ + Node, "VIB001", exact: true);

    // Known false reject: a valid program (it would print 5).
    [Fact]
    public Task ReturnOfRefLocal_KnownFalseReject() => Round12RuleWitness.RejectAsync("""
        int x = 1;
        Same(ref x) = 5;
        WriteLine(x);
        static ref int Same(ref int p) { ref int r = ref p; return ref r; }
        """, "VIB001", exact: true);

    // Stage-0 ignores [LifetimeOf("this")] on a struct whose fields reach no class, Vec or view; vib-self ties the result.
    [Fact]
    public Task ExplicitThis_KnownParityDifference() => AssertIdsAsync("""
        var t = new Tag(1);
        ReadOnlySpan<byte> k = t.Kind();
        t.Bump();
        WriteLine(k);
        public struct Tag(int n)
        {
            public int N = n;
            public void Bump() { N = N + 1; }
            [return: LifetimeOf("this")] public readonly ReadOnlySpan<byte> Kind() => "leaf"u8;
        }
        """, [], ["VIB003"]);

    private static async Task AssertIdsAsync(string source, string[] roslyn, string[] self)
    {
        var result = await Round12RuleWitness.CheckAllAsync(source);
        Assert.Equal(roslyn, result.Stage0);
        Assert.Equal(roslyn, result.Analyzer);
        Assert.True(result.Self.SequenceEqual(self), $"vib-self reported [{string.Join(",", result.Self)}]\n{result.SelfOutput}");
    }
}
