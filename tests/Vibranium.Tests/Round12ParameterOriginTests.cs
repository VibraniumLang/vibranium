using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Xunit;

namespace Vibranium.Tests;

// A by-value view parameter views storage of the caller, its origin (SPEC §3.3). The origin travels with the value: a
// parameter re-pointed to something made from itself (`s = s[1..]`, a stepped cursor, a value moved out and back) keeps it,
// and one given another value takes that value's origin instead. So a result tied to something else can't return it
// (VIB007), and a second use beside a live borrow of the same origin conflicts (VIB003, or VIB002 within one call). Every
// row runs on the Analyzer, Stage-0 and vib-self; accepted rows also compare the managed run with both native compilers.
public sealed class Round12ParameterOriginTests
{
    private static readonly Dictionary<string, string> Escaping = new(StringComparer.Ordinal)
    {
        ["class-method-elided-to-this"] = """
            Vec<int> v = [11, 22, 33];
            var cut = new Cutter(1);
            ReadOnlySpan<int> r = cut.Skip(v.AsReadOnlySpan());
            WriteLine(r[0]);
            for (int i = 0; i < 1000; i++) v.Add(i);
            WriteLine(r[0]);
            WriteLine(r[1]);

            public sealed class Cutter(int n)
            {
                public int N = n;
                public ReadOnlySpan<int> Skip(ReadOnlySpan<int> s)
                {
                    s = s[N..];
                    return s;
                }
            }
            """,
        ["struct-method-elided-to-this"] = """
            var cut = new Cutter(1);
            Vec<int> v = [11, 22, 33];
            ReadOnlySpan<int> r = cut.Skip(v.AsReadOnlySpan());
            for (int i = 0; i < 1000; i++) v.Add(i);
            WriteLine(r[0]);

            public readonly struct Cutter(int n)
            {
                public readonly int N = n;
                public ReadOnlySpan<int> Skip(ReadOnlySpan<int> s)
                {
                    s = s[N..];
                    return s;
                }
            }
            """,
        ["other-parameter-named"] = """
            Vec<int> x = [1, 2, 3];
            Vec<int> y = [40, 50];
            ReadOnlySpan<int> r = Pick(x.AsReadOnlySpan(), y.AsReadOnlySpan());
            for (int i = 0; i < 1000; i++) x.Add(i);
            WriteLine(r[0]);
            WriteLine(r[1]);

            [return: LifetimeOf("b")]
            static ReadOnlySpan<int> Pick(ReadOnlySpan<int> a, ReadOnlySpan<int> b)
            {
                if (b.Length > 5) return b;
                a = a[1..];
                return a;
            }
            """,
        ["span-written-through-the-result"] = """
            Vec<int> x = [1, 2, 3];
            Vec<int> y = [40, 50];
            Span<int> r = Tail(x.AsSpan(), y.AsSpan());
            for (int i = 0; i < 1000; i++) x.Add(i);
            r[0] = 99;
            WriteLine(r[0]);
            WriteLine(x[1]);

            [return: LifetimeOf("b")]
            static Span<int> Tail(Span<int> a, Span<int> b)
            {
                a = a[1..];
                return a;
            }
            """,
        ["assigned-through-a-call"] = """
            Vec<int> x = [1, 2, 3];
            Vec<int> y = [40, 50];
            ReadOnlySpan<int> r = Pick(x.AsReadOnlySpan(), y.AsReadOnlySpan());
            for (int i = 0; i < 1000; i++) x.Add(i);
            WriteLine(r[0]);

            static ReadOnlySpan<int> Same(ReadOnlySpan<int> s) => s;

            [return: LifetimeOf("b")]
            static ReadOnlySpan<int> Pick(ReadOnlySpan<int> a, ReadOnlySpan<int> b)
            {
                a = Same(a);
                return a;
            }
            """,
        ["moved-out-and-back"] = """
            Vec<int> x = [1, 2, 3];
            Vec<int> y = [40, 50];
            Span<int> r = Pick(x.AsSpan(), y.AsSpan());
            for (int i = 0; i < 1000; i++) x.Add(i);
            WriteLine(r[0]);

            [return: LifetimeOf("b")]
            static Span<int> Pick(Span<int> a, Span<int> b)
            {
                Span<int> t = a;
                a = t[1..];
                return a;
            }
            """,
        ["trimmed-in-a-loop"] = """
            Vec<byte> v = [32, 32, 65, 66];
            var t = new Trimmer();
            ReadOnlySpan<byte> r = t.Trim(v.AsReadOnlySpan());
            WriteLine(r.Length);
            for (int i = 0; i < 4000; i++) v.Add(90);
            WriteLine((int)r[0]);
            WriteLine(t.Calls);

            public sealed class Trimmer
            {
                public int Calls = 0;
                [Mut]
                public ReadOnlySpan<byte> Trim(ReadOnlySpan<byte> s)
                {
                    Calls += 1;
                    do { s = s[1..]; } while (s.Length > 0 && s[0] == 32);
                    return s;
                }
            }
            """,
        ["optionref-cursor-stepped"] = """
            Option<Node> list = Some(new Node(1, Some(new Node(2, None))));
            Option<Node> other = Some(new Node(9, None));
            OptionRef<Node> c = Second(list.AsRef(), other.AsRef());
            list = None;
            if (c is Some<Node>(var n)) WriteLine(n.V);

            [return: LifetimeOf("b")]
            static OptionRef<Node> Second(OptionRef<Node> a, OptionRef<Node> b)
            {
                if (a is not Some<Node>(var n)) return b;
                a = n.Next.AsRef();
                return a;
            }

            public sealed class Node(int v, Option<Node> next)
            {
                public int V = v;
                public Option<Node> Next = next;
            }
            """,
        ["optionmut-cursor-stepped"] = """
            Option<Node> list = Some(new Node(1, Some(new Node(2, Some(new Node(3, None))))));
            Option<Node> other = Some(new Node(9, None));
            OptionMut<Node> c = Second(list.AsMut(), other.AsMut());
            list = None;
            c.Set(None);
            WriteLine(list.IsSome);

            [return: LifetimeOf("b")]
            static OptionMut<Node> Second(OptionMut<Node> a, OptionMut<Node> b)
            {
                if (a is not Some<Node>(var n)) return b;
                a = n.Next.AsMut();
                return a;
            }

            public sealed class Node(int v, Option<Node> next)
            {
                public int V = v;
                public Option<Node> Next = next;
            }
            """,
        ["assignment-value"] = """
            Vec<int> x = [1, 2, 3];
            var h = new Holder([5, 6]);
            ReadOnlySpan<int> r = h.Rest(x.AsReadOnlySpan());
            for (int i = 0; i < 1000; i++) x.Add(i);
            WriteLine(r[0]);
            WriteLine(h.Items[0]);

            public sealed class Holder(Vec<int> items)
            {
                public Vec<int> Items = items;
                public ReadOnlySpan<int> Rest(ReadOnlySpan<int> s) => s = s[1..];
            }
            """,
        ["generic-method"] = """
            Vec<int> x = [1, 2, 3];
            Vec<int> y = [40, 50];
            ReadOnlySpan<int> r = Pick<int>(x.AsReadOnlySpan(), y.AsReadOnlySpan());
            for (int i = 0; i < 1000; i++) x.Add(i);
            WriteLine(r[0]);

            [return: LifetimeOf("b")]
            static ReadOnlySpan<T> Pick<T>(ReadOnlySpan<T> a, ReadOnlySpan<T> b) where T : unmanaged
            {
                a = a.Slice(1);
                return a;
            }
            """,
        ["extension-receiver"] = """
            Vec<int> x = [1, 2, 3, 4];
            Vec<int> y = [40, 50];
            ReadOnlySpan<int> r = x.AsReadOnlySpan().Skip(y.AsReadOnlySpan());
            for (int i = 0; i < 1000; i++) x.Add(i);
            WriteLine(r[0]);

            public static class SpanX
            {
                [return: LifetimeOf("other")]
                public static ReadOnlySpan<int> Skip(this ReadOnlySpan<int> s, ReadOnlySpan<int> other)
                {
                    s = s[1..];
                    return s;
                }
            }
            """,
        ["conditional-expression"] = """
            Vec<int> x = [1, 2, 3, 4];
            Vec<int> y = [40, 50];
            ReadOnlySpan<int> r = Pick(x.AsReadOnlySpan(), y.AsReadOnlySpan(), x.Count);
            for (int i = 0; i < 1000; i++) x.Add(i);
            WriteLine(r[0]);

            [return: LifetimeOf("b")]
            static ReadOnlySpan<int> Pick(ReadOnlySpan<int> a, ReadOnlySpan<int> b, int k)
            {
                a = k > 3 ? a[1..] : a[2..];
                return a;
            }
            """,
        ["one-branch-takes-the-named-parameter"] = """
            Vec<int> x = [1, 2, 3, 4];
            Vec<int> y = [40, 50];
            ReadOnlySpan<int> r = Pick(x.AsReadOnlySpan(), y.AsReadOnlySpan(), x.Count);
            for (int i = 0; i < 1000; i++) x.Add(i);
            WriteLine(r[0]);

            [return: LifetimeOf("b")]
            static ReadOnlySpan<int> Pick(ReadOnlySpan<int> a, ReadOnlySpan<int> b, int k)
            {
                if (k > 3) a = a[1..];
                else a = b;
                return a;
            }
            """,
        ["copied-to-a-local"] = """
            Vec<int> x = [1, 2, 3, 4];
            Vec<int> y = [40, 50];
            ReadOnlySpan<int> r = Pick(x.AsReadOnlySpan(), y.AsReadOnlySpan(), x.Count);
            for (int i = 0; i < 1000; i++) x.Add(i);
            WriteLine(r[0]);

            [return: LifetimeOf("b")]
            static ReadOnlySpan<int> Pick(ReadOnlySpan<int> a, ReadOnlySpan<int> b, int k)
            {
                a = a[1..];
                ReadOnlySpan<int> t = a;
                t = t[..2];
                return t;
            }
            """,
        ["exchanged-with-the-named-parameter"] = """
            Vec<int> x = [1, 2, 3, 4];
            Vec<int> y = [40, 50];
            ReadOnlySpan<int> r = Pick(x.AsReadOnlySpan(), y.AsReadOnlySpan(), x.Count);
            for (int i = 0; i < 1000; i++) x.Add(i);
            WriteLine(r[0]);

            [return: LifetimeOf("b")]
            static ReadOnlySpan<int> Pick(ReadOnlySpan<int> a, ReadOnlySpan<int> b, int k)
            {
                var old = b;
                b = a;
                a = b[1..];
                b = old;
                return a;
            }
            """,
        ["ref-to-an-element"] = """
            Vec<int> x = [1, 2, 3];
            Vec<int> y = [40, 50];
            ref int r = ref First(x.AsSpan(), y.AsSpan());
            x.Add(4);
            WriteLine(r);

            [return: LifetimeOf("b")]
            static ref int First(Span<int> a, Span<int> b)
            {
                a = a[1..];
                return ref a[0];
            }
            """,
        ["ref-to-an-element-through-a-call"] = """
            Vec<int> x = [1, 2, 3, 4];
            Vec<int> y = [40, 50];
            ref int r = ref At(x.AsSpan(), y.AsSpan());
            for (int i = 0; i < 1000; i++) x.Add(i);
            r = 5;
            WriteLine(r);

            static ref int First(Span<int> s) => ref s[0];

            [return: LifetimeOf("b")]
            static ref int At(Span<int> a, Span<int> b)
            {
                a = a[1..];
                return ref First(a);
            }
            """,
        ["payload-view-through-a-copy-of-a-stepped-cursor"] = """
            Option<Node> list = Some(new Node([1, 2], Some(new Node([30, 40], None))));
            Vec<int> y = [7];
            ReadOnlySpan<int> r = Pick(list.AsRef(), y.AsReadOnlySpan());
            list = None;
            WriteLine(r[0]);

            [return: LifetimeOf("b")]
            static ReadOnlySpan<int> Pick(OptionRef<Node> a, ReadOnlySpan<int> b)
            {
                if (a is not Some<Node>(var n)) return b;
                a = n.Next.AsRef();
                OptionRef<Node> t = a;
                return Items(t);
            }

            static ReadOnlySpan<int> Items(OptionRef<Node> c) => c is Some<Node>(var m) ? m.Items.AsReadOnlySpan() : default;

            public sealed class Node(Vec<int> items, Option<Node> next)
            {
                public Vec<int> Items = items;
                public Option<Node> Next = next;
            }
            """,
        ["control-slice-in-a-local"] = """
            Vec<int> x = [1, 2, 3];
            Vec<int> y = [40, 50];
            ReadOnlySpan<int> r = Pick(x.AsReadOnlySpan(), y.AsReadOnlySpan());
            WriteLine(r[0]);

            [return: LifetimeOf("b")]
            static ReadOnlySpan<int> Pick(ReadOnlySpan<int> a, ReadOnlySpan<int> b)
            {
                var t = a[1..];
                return t;
            }
            """,
        ["control-one-branch-keeps-the-parameter"] = """
            Vec<int> x = [1, 2, 3];
            Vec<int> y = [40, 50];
            ReadOnlySpan<int> r = Pick(x.AsReadOnlySpan(), y.AsReadOnlySpan());
            WriteLine(r[0]);

            [return: LifetimeOf("b")]
            static ReadOnlySpan<int> Pick(ReadOnlySpan<int> a, ReadOnlySpan<int> b)
            {
                if (a.Length > 2) a = a[1..];
                return a;
            }
            """,
        ["control-moved-then-given-the-named-parameter"] = """
            Vec<int> x = [1, 2, 3];
            Vec<int> y = [40, 50];
            Span<int> r = Pick(x.AsSpan(), y.AsSpan());
            WriteLine(r[0]);

            [return: LifetimeOf("b")]
            static Span<int> Pick(Span<int> a, Span<int> b)
            {
                Span<int> t = Move(a);
                a = b;
                return t;
            }
            """,
    };

    private static readonly Dictionary<string, string> Conflicting = new(StringComparer.Ordinal)
    {
        ["span-head-written-beside-the-cursor-stepped-from-it"] = """
            Vec<int> x = [1, 2, 3];
            WriteLine(Cut(x.AsSpan()));
            static int Cut(Span<int> cur)
            {
                Span<int> head = cur;
                cur = head[1..];
                head[0] = 9;
                return cur[0];
            }
            """,
        ["cursor-head-emptied-beside-the-cursor-stepped-from-it"] = """
            Option<Node> list = Some(new Node(1, Some(new Node(2, None))));
            WriteLine(Cut(list.AsMut()));
            static int Cut(OptionMut<Node> cur)
            {
                OptionMut<Node> head = cur;
                if (head is not Some<Node>(var n)) return 0;
                cur = n.Next.AsMut();
                head.Set(None);
                cur.Set(None);
                return 1;
            }
            public sealed class Node(int v, Option<Node> next) { public int V = v; public Option<Node> Next = next; }
            """,
        ["elided-result-stays-tied-at-the-call"] = """
            Vec<int> x = [1, 2, 3];
            ReadOnlySpan<int> r = Rest(x.AsReadOnlySpan());
            x.Add(4);
            WriteLine(r[0]);

            static ReadOnlySpan<int> Rest(ReadOnlySpan<int> a)
            {
                a = a[1..];
                return a;
            }
            """,
        ["stepped-cursor-read-beside-a-live-ref"] = """
            Option<Node> list = Some(new Node(1, Some(new Node(2, Some(new Node(3, None))))));
            WriteLine(Cut(list.AsMut()));

            static int Cut(OptionMut<Node> cur)
            {
                {
                    if (cur is not Some<Node>(var n)) return 0;
                    cur = n.Next.AsMut();
                }
                if (cur is not Some<Node>(var m)) return 0;
                ref Option<Node> slot = ref m.Next;
                OptionRef<Node> again = cur.AsRef();
                if (again is Some<Node>(var z) && z.Next.AsRef() is Some<Node>(var g))
                {
                    slot = None;
                    return g.V;
                }
                return 1;
            }

            public sealed class Node(int v, Option<Node> next)
            {
                public int V = v;
                public Option<Node> Next = next;
            }
            """,
        ["stepped-cursor-matched-again-beside-a-live-ref"] = """
            Option<Node> list = Some(new Node(1, Some(new Node(2, Some(new Node(3, None))))));
            WriteLine(Cut(list.AsMut()));

            static int Cut(OptionMut<Node> cur)
            {
                {
                    if (cur is not Some<Node>(var n)) return 0;
                    cur = n.Next.AsMut();
                }
                if (cur is not Some<Node>(var a)) return 0;
                if (cur is not Some<Node>(var b)) return 0;
                if (a.Next.AsRef() is Some<Node>(var g))
                {
                    b.Next = None;
                    return g.V;
                }
                return 1;
            }

            public sealed class Node(int v, Option<Node> next)
            {
                public int V = v;
                public Option<Node> Next = next;
            }
            """,
        ["stepped-cursor-set-beside-a-live-view"] = """
            Option<Node> list = Some(new Node([1, 2], Some(new Node([30, 40], None))));
            WriteLine(CutSecond(list.AsMut()));

            static int CutSecond(OptionMut<Node> cur)
            {
                {
                    if (cur is not Some<Node>(var n)) return 0;
                    cur = n.Next.AsMut();
                }
                if (cur is not Some<Node>(var m)) return 0;
                ReadOnlySpan<int> s = m.Items.AsReadOnlySpan();
                cur.Set(None);
                return s[1];
            }

            public sealed class Node(Vec<int> items, Option<Node> next)
            {
                public Vec<int> Items = items;
                public Option<Node> Next = next;
            }
            """,
        ["cursor-stepped-below-the-local-that-took-it"] = """
            Option<Node> list = Some(new Node(1, Some(new Node(2, Some(new Node(3, None))))));
            WriteLine(Cut(list.AsMut()));

            static int Cut(OptionMut<Node> cur)
            {
                OptionMut<Node> top = cur;
                {
                    if (top is not Some<Node>(var n)) return 0;
                    cur = n.Next.AsMut();
                }
                if (top.AsRef() is Some<Node>(var a) && a.Next.AsRef() is Some<Node>(var g))
                {
                    cur.Set(None);
                    return g.V;
                }
                return 1;
            }

            public sealed class Node(int v, Option<Node> next)
            {
                public int V = v;
                public Option<Node> Next = next;
            }
            """,
        ["slot-read-beside-the-cursor-stepped-into-it"] = """
            Option<Node> list = Some(new Node(1, Some(new Node(2, None))));
            WriteLine(Cut(list.AsMut()));

            static int Cut(OptionMut<Node> cur)
            {
                OptionMut<Node> head = cur;
                if (head is not Some<Node>(var n)) return 0;
                cur = n.Next.AsMut();
                if (n.Next.AsRef() is Some<Node>(var g))
                {
                    cur.Set(None);
                    return g.V;
                }
                return 1;
            }

            public sealed class Node(int v, Option<Node> next)
            {
                public int V = v;
                public Option<Node> Next = next;
            }
            """,
        ["control-local-cursor-matched-again"] = """
            Option<Node> list = Some(new Node(1, Some(new Node(2, Some(new Node(3, None))))));
            OptionMut<Node> cur = list.AsMut();
            {
                if (cur is not Some<Node>(var n)) return;
                cur = n.Next.AsMut();
            }
            if (cur is not Some<Node>(var a)) return;
            if (cur is not Some<Node>(var b)) return;
            if (a.Next.AsRef() is Some<Node>(var g))
            {
                b.Next = None;
                WriteLine(g.V);
            }

            public sealed class Node(int v, Option<Node> next)
            {
                public int V = v;
                public Option<Node> Next = next;
            }
            """,
        ["control-local-cursor-set-beside-a-live-view"] = """
            Option<Node> list = Some(new Node([1, 2], Some(new Node([30, 40], None))));
            WriteLine(CutSecond(ref list));

            static int CutSecond(ref Option<Node> head)
            {
                OptionMut<Node> cur = head.AsMut();
                {
                    if (cur is not Some<Node>(var n)) return 0;
                    cur = n.Next.AsMut();
                }
                if (cur is not Some<Node>(var m)) return 0;
                ReadOnlySpan<int> s = m.Items.AsReadOnlySpan();
                cur.Set(None);
                return s[1];
            }

            public sealed class Node(Vec<int> items, Option<Node> next)
            {
                public Vec<int> Items = items;
                public Option<Node> Next = next;
            }
            """,
    };

    private static readonly Dictionary<string, string> Overlapping = new(StringComparer.Ordinal)
    {
        ["same-span-twice-after-moving-back"] = """
            Vec<int> x = [1, 2, 3];
            WriteLine(F(x.AsSpan()));

            static int F(Span<int> a)
            {
                Span<int> t = a;
                a = t;
                return Two(a, a);
            }

            static int Two(Span<int> p, Span<int> q)
            {
                int s = 0;
                for (int i = 0; i < p.Length; i++)
                {
                    p[i] = 5;
                    q[i] = 7;
                    s += p[i];
                }
                return s;
            }
            """,
        ["span-and-read-only-span-after-a-slice"] = """
            Vec<int> x = [1, 2, 3, 4];
            WriteLine(F(x.AsSpan()));

            static int F(Span<int> a)
            {
                a = a[1..];
                return Sum(a, a);
            }

            static int Sum(Span<int> p, ReadOnlySpan<int> q)
            {
                int s = 0;
                for (int i = 0; i < p.Length; i++)
                {
                    int before = q[i];
                    p[i] = 5;
                    s += before + q[i];
                }
                return s;
            }
            """,
        ["same-span-twice-after-an-exchange"] = """
            Vec<int> x = [1, 2, 3];
            Vec<int> y = [4, 5, 6];
            WriteLine(F(x.AsSpan(), y.AsSpan()));

            static int F(Span<int> a, Span<int> b)
            {
                a = b;
                b = a;
                return Two(b, b);
            }

            static int Two(Span<int> p, Span<int> q)
            {
                int s = 0;
                for (int i = 0; i < p.Length; i++)
                {
                    p[i] = 5;
                    q[i] = 7;
                    s += p[i];
                }
                return s;
            }
            """,
    };

    private static readonly Dictionary<string, (string Source, string Output)> Accepted = new(StringComparer.Ordinal)
    {
        ["trimmed-and-returned-to-its-own-parameter"] = ("""
            Vec<byte> v = [32, 32, 65, 66, 32];
            Vec<byte> w = [67];
            ReadOnlySpan<byte> r = Trim(v.AsReadOnlySpan(), w.AsReadOnlySpan());
            w.Add(68);
            WriteLine(r);
            WriteLine(w.Count);
            Vec<int> n = [1, 2, 3, 4];
            Span<int> half = Upper(n.AsSpan());
            half[0] = 30;
            WriteLine(n[2]);

            [return: LifetimeOf("s")]
            static ReadOnlySpan<byte> Trim(ReadOnlySpan<byte> s, ReadOnlySpan<byte> unused)
            {
                while (s.Length > 0 && s[0] == 32) s = s[1..];
                while (s.Length > 0 && s[^1] == 32) s = s[..^1];
                return s;
            }

            static Span<int> Upper(Span<int> s)
            {
                int mid = s.Length / 2;
                s = s[mid..];
                return s;
            }
            """, "AB\n2\n30\n"),
        ["given-the-named-parameter-or-static-data"] = ("""
            Vec<byte> x = [65, 66, 67];
            Vec<byte> y = [97, 98, 99];
            Vec<byte> none = [];
            ReadOnlySpan<byte> r = Pick(x.AsReadOnlySpan(), y.AsReadOnlySpan());
            ReadOnlySpan<byte> q = Pick(x.AsReadOnlySpan(), none.AsReadOnlySpan());
            ReadOnlySpan<byte> e = Empty(x.AsReadOnlySpan(), y.AsReadOnlySpan());
            x.Add(68);
            WriteLine(r);
            WriteLine(q);
            WriteLine(e.Length);
            WriteLine(x.Count);

            [return: LifetimeOf("b")]
            static ReadOnlySpan<byte> Pick(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b)
            {
                a = a[1..];
                if (b.IsEmpty)
                {
                    a = "none"u8;
                    return a;
                }
                a = b;
                a = a[1..];
                return a;
            }

            [return: LifetimeOf("b")]
            static ReadOnlySpan<byte> Empty(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b)
            {
                a = default;
                return a;
            }
            """, "bc\nnone\n0\n4\n"),
        ["slice-returned-after-taking-the-named-parameter"] = ("""
            Vec<int> x = [1, 2, 3];
            Vec<int> y = [40, 50];
            ReadOnlySpan<int> r = Pick(x.AsReadOnlySpan(), y.AsReadOnlySpan());
            x.Add(4);
            WriteLine(r[0]);

            [return: LifetimeOf("b")]
            static ReadOnlySpan<int> Pick(ReadOnlySpan<int> a, ReadOnlySpan<int> b)
            {
                a = b;
                return a[1..];
            }
            """, "50\n"),
        ["slice-of-static-data-returned-from-a-method"] = ("""
            Vec<byte> v = [65];
            var t = new Tag();
            ReadOnlySpan<byte> r = t.Name(v.AsReadOnlySpan());
            v.Add(66);
            WriteLine(r);

            public sealed class Tag
            {
                public int Calls = 0;
                public ReadOnlySpan<byte> Name(ReadOnlySpan<byte> s)
                {
                    s = "ab"u8;
                    return s[1..];
                }
            }
            """, "b\n"),
        ["slice-of-static-data-used-after-taking-another"] = ("""
            Vec<byte> x = [65];
            Vec<byte> y = [1];
            WriteLine(F(x.AsReadOnlySpan(), y.AsReadOnlySpan()));

            static int F(ReadOnlySpan<byte> s, ReadOnlySpan<byte> q)
            {
                s = "xyz"u8;
                ReadOnlySpan<byte> t = s[1..];
                s = q;
                return t[0] + s[0];
            }
            """, "122\n"),
        ["moved-out-then-given-another"] = ("""
            Vec<int> x = [1, 2, 3];
            Vec<int> y = [4, 5];
            WriteLine(F(x.AsSpan(), y.AsSpan()));

            static int F(Span<int> a, Span<int> b)
            {
                Span<int> t = Move(a);
                a = b;
                int n = a.Length;
                t[0] = 6;
                return t[0] * 10 + n;
            }
            """, "62\n"),
        ["exchanged-through-a-local"] = ("""
            Vec<int> x = [1, 2];
            Vec<int> y = [3, 4];
            WriteLine(F(x.AsSpan(), y.AsSpan()));
            WriteLine(x[0]);
            WriteLine(y[0]);

            static int F(Span<int> a, Span<int> b)
            {
                Span<int> t = a;
                a = b;
                b = t;
                a[0] = 7;
                b[0] = 8;
                return a[0] * 10 + b[0];
            }
            """, "78\n8\n7\n"),
        ["cursor-stepped-while-its-head-is-read"] = ("""
            Option<Node> list = Some(new Node(1, Some(new Node(2, None))));
            WriteLine(Cut(list.AsMut()));

            static int Cut(OptionMut<Node> cur)
            {
                OptionMut<Node> head = cur;
                if (head is not Some<Node>(var n)) return 0;
                cur = n.Next.AsMut();
                int first = n.V;
                cur.Set(None);
                return first;
            }

            public sealed class Node(int v, Option<Node> next)
            {
                public int V = v;
                public Option<Node> Next = next;
            }
            """, "1\n"),
        ["cursor-stepped-while-its-head-is-written"] = ("""
            Option<Node> list = Some(new Node(1, Some(new Node(2, Some(new Node(3, None))))));
            WriteLine(Cut(list.AsMut()));
            WriteLine(Digits(list.AsRef()));

            static int Cut(OptionMut<Node> cur)
            {
                while (cur is Some<Node>(var k) && k.V < 2) cur = k.Next.AsMut();
                OptionMut<Node> head = cur;
                if (head is not Some<Node>(var n)) return 0;
                cur = n.Next.AsMut();
                n.V = 5;
                cur.Set(None);
                return n.V;
            }

            static int Digits(OptionRef<Node> cur)
            {
                int d = 0;
                while (cur is Some<Node>(var n))
                {
                    d = d * 10 + n.V;
                    cur = n.Next.AsRef();
                }
                return d;
            }

            public sealed class Node(int v, Option<Node> next)
            {
                public int V = v;
                public Option<Node> Next = next;
            }
            """, "5\n15\n"),
        ["moved-into-a-call-then-given-another"] = ("""
            Option<Node> a = Some(new Node(1, None));
            Option<Node> b = Some(new Node(2, None));
            WriteLine(Use(a.AsMut(), b.AsMut()));

            static int Use(OptionMut<Node> cur, OptionMut<Node> other)
            {
                OptionMut<Node> kept = Same(cur);
                cur = other;
                cur.Set(None);
                return kept is Some<Node>(var n) ? n.V : 0;
            }

            static OptionMut<Node> Same(OptionMut<Node> c) => c;

            public sealed class Node(int v, Option<Node> next)
            {
                public int V = v;
                public Option<Node> Next = next;
            }
            """, "1\n"),
        ["cursors-stepped-over-a-list"] = ("""
            Option<Node> list = None;
            for (int i = 1; i < 5; i++) Append(list.AsMut(), i);
            WriteLine(Count(list.AsRef()));
            if (Last(list.AsRef()) is Some<Node>(var l)) WriteLine(l.V);
            RemoveSecond(list.AsMut());
            WriteLine(Count(list.AsRef()));
            if (Skip(list.AsRef()) is Some<Node>(var k)) WriteLine(k.V);

            static void Append(OptionMut<Node> cur, int v)
            {
                while (cur is Some<Node>(var n)) cur = n.Next.AsMut();
                cur.Set(Some(new Node(v, None)));
            }

            static int Count(OptionRef<Node> cur)
            {
                int k = 0;
                while (cur is Some<Node>(var n))
                {
                    k++;
                    cur = n.Next.AsRef();
                }
                return k;
            }

            static OptionRef<Node> Last(OptionRef<Node> cur)
            {
                while (cur is Some<Node>(var n) && n.Next.IsSome) cur = n.Next.AsRef();
                return cur;
            }

            static OptionRef<Node> Skip(OptionRef<Node> cur)
            {
                if (cur is not Some<Node>(var n)) return cur;
                cur = n.Next.AsRef();
                return cur;
            }

            static void RemoveSecond(OptionMut<Node> cur)
            {
                {
                    if (cur is not Some<Node>(var n)) return;
                    cur = n.Next.AsMut();
                }
                Option<Node> rest = None;
                if (cur is Some<Node>(var m)) rest = m.Next.Take();
                cur.Set(Move(rest));
            }

            public sealed class Node(int v, Option<Node> next)
            {
                public int V = v;
                public Option<Node> Next = next;
            }
            """, "4\n4\n3\n3\n"),
        ["spans-advanced-in-place"] = ("""
            Vec<int> v = [5, 3, 9, 1, 7, 2];
            Sort(v.AsSpan());
            foreach (var x in v) WriteLine(x);
            Vec<byte> t = [49, 50, 44, 51, 44, 52, 53];
            WriteLine(Total(t.AsReadOnlySpan()));

            static void Sort(Span<int> s)
            {
                while (s.Length > 1)
                {
                    int p = Partition(s);
                    Sort(s[..p]);
                    s = s[(p + 1)..];
                }
            }

            static int Partition(Span<int> s)
            {
                int last = s[^1];
                int k = 0;
                for (int i = 0; i < s.Length - 1; i++)
                {
                    if (s[i] < last)
                    {
                        int a = s[i];
                        s[i] = s[k];
                        s[k] = a;
                        k++;
                    }
                }
                s[^1] = s[k];
                s[k] = last;
                return k;
            }

            static int Total(ReadOnlySpan<byte> s)
            {
                int total = 0;
                while (!s.IsEmpty)
                {
                    int n = 0;
                    while (n < s.Length && s[n] != 44) n++;
                    ReadOnlySpan<byte> head = s[..n];
                    s = n < s.Length ? s[(n + 1)..] : default;
                    total += Number(head);
                }
                return total;
            }

            static int Number(ReadOnlySpan<byte> s)
            {
                int n = 0;
                do
                {
                    n = n * 10 + s[0] - 48;
                    s = s[1..];
                } while (s.Length > 0);
                return n;
            }
            """, "1\n2\n3\n5\n7\n9\n60\n"),
    };

    public static TheoryData<string> EscapingNames => new(Escaping.Keys);
    public static TheoryData<string> ConflictingNames => new(Conflicting.Keys);
    public static TheoryData<string> OverlappingNames => new(Overlapping.Keys);
    public static TheoryData<string> AcceptedNames => new(Accepted.Keys);

    [Theory]
    [MemberData(nameof(EscapingNames))]
    public Task ReturnedOriginOfAnotherParameter_IsExactlyVib007(string name) =>
        Round12RuleWitness.RejectAsync(Escaping[name], "VIB007", exact: true);

    [Theory]
    [MemberData(nameof(ConflictingNames))]
    public Task UseBesideALiveBorrowOfTheOrigin_IsExactlyVib003(string name) =>
        Round12RuleWitness.RejectAsync(Conflicting[name], "VIB003", exact: true);

    [Theory]
    [MemberData(nameof(OverlappingNames))]
    public Task ArgumentsWithTheSameOrigin_AreExactlyVib002(string name) =>
        Round12RuleWitness.RejectAsync(Overlapping[name], "VIB002", exact: true);

    [Theory]
    [MemberData(nameof(AcceptedNames))]
    public async Task ValidNeighbour_RunsAlikeManagedAndNative(string name)
    {
        var (source, output) = Accepted[name];
        await Round12RuleWitness.AcceptAsync(source, output);
    }
}
