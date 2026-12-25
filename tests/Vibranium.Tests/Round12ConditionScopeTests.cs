using System.Collections.Generic;
using System.Threading.Tasks;
using Xunit;

namespace Vibranium.Tests;

// A variable of a loop condition or a `when` guard has a fresh instance on every pass, so its scope ends on every
// edge that leaves it: a false or repeating condition, a failed pattern or guard, `break`.
public sealed class Round12ConditionScopeTests
{
    public static IEnumerable<object[]> OutlivedBorrows()
    {
        yield return new object[] { "do-while-view", """
            int i = 0;
            ReadOnlySpan<int> s = default;
            do
            {
                i++;
            } while (Make(i) is Some<Node>(var n) && Show(s) && (s = n.Items.AsReadOnlySpan()).Length > 0);
            WriteLine(i);

            static bool Show(ReadOnlySpan<int> s)
            {
                WriteLine(s.Length > 0 ? s[0] : -1);
                return true;
            }

            static Option<Node> Make(int i)
            {
                if (i > 4) return None;
                Vec<int> t = [i * 10, i * 10 + 1, i * 10 + 2, i * 10 + 3];
                return Some(new Node(i, Move(t)));
            }

            public sealed class Node(int v, Vec<int> items)
            {
                public int V = v;
                public Vec<int> Items = items;
            }
            """ };
        yield return new object[] { "do-while-ref", """
            int i = 0;
            int z = 0;
            ref int r = ref z;
            do
            {
                i++;
            } while (Make(i) is Some<Node>(var n) && Show(r) && (r = ref n.V) < 9);
            WriteLine(i);

            static bool Show(int x)
            {
                WriteLine(x);
                return true;
            }

            static Option<Node> Make(int i)
            {
                if (i > 4) return None;
                Vec<int> t = [i * 10, i * 10 + 1, i * 10 + 2, i * 10 + 3];
                return Some(new Node(i, Move(t)));
            }

            public sealed class Node(int v, Vec<int> items)
            {
                public int V = v;
                public Vec<int> Items = items;
            }
            """ };
        yield return new object[] { "while-false-edge", """
            ReadOnlySpan<int> s = default;
            for (int i = 1; i < 4; i++)
            {
                while (Make(i) is Some<Node>(var n) && Show(s) && (s = n.Items.AsReadOnlySpan()).Length > 9)
                {
                    WriteLine("long");
                    return;
                }
            }
            WriteLine("done");

            static bool Show(ReadOnlySpan<int> s)
            {
                WriteLine(s.Length > 0 ? s[0] : -1);
                return true;
            }

            static Option<Node> Make(int i)
            {
                if (i > 4) return None;
                Vec<int> t = [i * 10, i * 10 + 1, i * 10 + 2, i * 10 + 3];
                return Some(new Node(i, Move(t)));
            }

            public sealed class Node(int v, Vec<int> items)
            {
                public int V = v;
                public Vec<int> Items = items;
            }
            """ };
        yield return new object[] { "for-false-edge", """
            ReadOnlySpan<int> s = default;
            for (int i = 1; i < 4; i++)
            {
                for (; Make(i) is Some<Node>(var n) && Show(s) && (s = n.Items.AsReadOnlySpan()).Length > 9;)
                {
                    WriteLine("long");
                    return;
                }
            }
            WriteLine("done");

            static bool Show(ReadOnlySpan<int> s)
            {
                WriteLine(s.Length > 0 ? s[0] : -1);
                return true;
            }

            static Option<Node> Make(int i)
            {
                if (i > 4) return None;
                Vec<int> t = [i * 10, i * 10 + 1, i * 10 + 2, i * 10 + 3];
                return Some(new Node(i, Move(t)));
            }

            public sealed class Node(int v, Vec<int> items)
            {
                public int V = v;
                public Vec<int> Items = items;
            }
            """ };
        yield return new object[] { "do-while-result", """
            int i = 0;
            ReadOnlySpan<int> s = default;
            do
            {
                i++;
            } while (Make(i) is Ok<Node>(var n) && Show(s) && (s = n.Items.AsReadOnlySpan()).Length > 0);
            WriteLine(i);

            static bool Show(ReadOnlySpan<int> s)
            {
                WriteLine(s.Length > 0 ? s[0] : -1);
                return true;
            }

            static Result<Node, int> Make(int i)
            {
                if (i > 4) return Err(i);
                Vec<int> t = [i * 10, i * 10 + 1, i * 10 + 2, i * 10 + 3];
                return Ok(new Node(Move(t)));
            }

            public sealed class Node(Vec<int> items)
            {
                public Vec<int> Items = items;
            }
            """ };
        yield return new object[] { "switch-statement-guard-fails", """
            ReadOnlySpan<int> s = default;
            for (int i = 1; i < 4; i++)
            {
                switch (i)
                {
                    case var k when Make(k) is Some<Node>(var n) && Show(s) && (s = n.Items.AsReadOnlySpan()).Length > 9:
                        WriteLine("long");
                        return;
                    default:
                        break;
                }
            }
            WriteLine("done");

            static bool Show(ReadOnlySpan<int> s)
            {
                WriteLine(s.Length > 0 ? s[0] : -1);
                return true;
            }
            static Option<Node> Make(int i)
            {
                if (i > 4) return None;
                Vec<int> t = [i * 10, i * 10 + 1, i * 10 + 2];
                return Some(new Node(i, Move(t)));
            }

            public sealed class Node(int v, Vec<int> items)
            {
                public int V = v;
                public Vec<int> Items = items;
            }
            """ };
        yield return new object[] { "switch-expression-guard-fails", """
            ReadOnlySpan<int> s = default;
            for (int i = 1; i < 4; i++)
            {
                int m = i switch
                {
                    var k when Make(k) is Some<Node>(var n) && Show(s) && (s = n.Items.AsReadOnlySpan()).Length > 9 => Size(s = default),
                    _ => 2,
                };
                WriteLine(m);
            }

            static int Size(ReadOnlySpan<int> s) => s.Length;

            static bool Show(ReadOnlySpan<int> s)
            {
                WriteLine(s.Length > 0 ? s[0] : -1);
                return true;
            }
            static Option<Node> Make(int i)
            {
                if (i > 4) return None;
                Vec<int> t = [i * 10, i * 10 + 1, i * 10 + 2];
                return Some(new Node(i, Move(t)));
            }

            public sealed class Node(int v, Vec<int> items)
            {
                public int V = v;
                public Vec<int> Items = items;
            }
            """ };
        yield return new object[] { "union-statement-guard-fails", """
            ReadOnlySpan<int> s = default;
            for (int i = 1; i < 4; i++)
            {
                switch (Num(i))
                {
                    case Some<int>(var k) when Make(k) is Some<Node>(var n) && Show(s) && (s = n.Items.AsReadOnlySpan()).Length > 9:
                        WriteLine("long");
                        return;
                    default:
                        break;
                }
            }
            WriteLine("done");

            static Option<int> Num(int i)
            {
                if (i > 9) return None;
                return Some(i);
            }

            static bool Show(ReadOnlySpan<int> s)
            {
                WriteLine(s.Length > 0 ? s[0] : -1);
                return true;
            }
            static Option<Node> Make(int i)
            {
                if (i > 4) return None;
                Vec<int> t = [i * 10, i * 10 + 1, i * 10 + 2];
                return Some(new Node(i, Move(t)));
            }

            public sealed class Node(int v, Vec<int> items)
            {
                public int V = v;
                public Vec<int> Items = items;
            }
            """ };
        yield return new object[] { "union-expression-guard-fails", """
            ReadOnlySpan<int> s = default;
            for (int i = 1; i < 4; i++)
            {
                int m = Num(i) switch
                {
                    Some<int>(var k) when Make(k) is Some<Node>(var n) && Show(s) && (s = n.Items.AsReadOnlySpan()).Length > 9 => Size(s = default),
                    _ => 2,
                };
                WriteLine(m);
            }

            static int Size(ReadOnlySpan<int> s) => s.Length;

            static Option<int> Num(int i)
            {
                if (i > 9) return None;
                return Some(i);
            }

            static bool Show(ReadOnlySpan<int> s)
            {
                WriteLine(s.Length > 0 ? s[0] : -1);
                return true;
            }
            static Option<Node> Make(int i)
            {
                if (i > 4) return None;
                Vec<int> t = [i * 10, i * 10 + 1, i * 10 + 2];
                return Some(new Node(i, Move(t)));
            }

            public sealed class Node(int v, Vec<int> items)
            {
                public int V = v;
                public Vec<int> Items = items;
            }
            """ };
        yield return new object[] { "guard-on-own-payload-fails", """
            ReadOnlySpan<int> s = default;
            for (int i = 1; i < 4; i++)
            {
                switch (Make(i))
                {
                    case Some<Node>(var n) when Show(s) && (s = n.Items.AsReadOnlySpan()).Length > 9:
                        WriteLine("long");
                        return;
                    default:
                        break;
                }
            }
            WriteLine("done");

            static bool Show(ReadOnlySpan<int> s)
            {
                WriteLine(s.Length > 0 ? s[0] : -1);
                return true;
            }
            static Option<Node> Make(int i)
            {
                if (i > 4) return None;
                Vec<int> t = [i * 10, i * 10 + 1, i * 10 + 2];
                return Some(new Node(i, Move(t)));
            }

            public sealed class Node(int v, Vec<int> items)
            {
                public int V = v;
                public Vec<int> Items = items;
            }
            """ };
        yield return new object[] { "while-continue", """
            int i = 0;
            ReadOnlySpan<int> s = default;
            while (Make(++i) is Some<Node>(var n))
            {
                WriteLine(s.Length > 0 ? s[0] : -1);
                s = n.Items.AsReadOnlySpan();
                if (i > 1) continue;
                WriteLine(n.V);
            }

            static Option<Node> Make(int i)
            {
                if (i > 4) return None;
                Vec<int> t = [i * 10, i * 10 + 1, i * 10 + 2, i * 10 + 3];
                return Some(new Node(i, Move(t)));
            }

            public sealed class Node(int v, Vec<int> items)
            {
                public int V = v;
                public Vec<int> Items = items;
            }
            """ };
        yield return new object[] { "while-break", """
            ReadOnlySpan<int> s = default;
            for (int i = 1; i < 4; i++)
            {
                while (Make(i) is Some<Node>(var n))
                {
                    WriteLine(s.Length > 0 ? s[0] : -1);
                    s = n.Items.AsReadOnlySpan();
                    break;
                }
            }

            static Option<Node> Make(int i)
            {
                if (i > 4) return None;
                Vec<int> t = [i * 10, i * 10 + 1, i * 10 + 2, i * 10 + 3];
                return Some(new Node(i, Move(t)));
            }

            public sealed class Node(int v, Vec<int> items)
            {
                public int V = v;
                public Vec<int> Items = items;
            }
            """ };
        yield return new object[] { "conditional-binding-in-loop", """
            ReadOnlySpan<int> s = default;
            for (int i = 1; i < 4; i++)
            {
                WriteLine(s.Length > 0 ? s[0] : -1);
                s = Make(i) is Some<Node>(var n) ? n.Items.AsReadOnlySpan() : default;
            }

            static Option<Node> Make(int i)
            {
                Vec<int> t = [i * 10, i * 10 + 1, i * 10 + 2, i * 10 + 3];
                return Some(new Node(Move(t)));
            }

            public sealed class Node(Vec<int> items) { public Vec<int> Items = items; }
            """ };
        yield return new object[] { "union-switch-break", """
            ReadOnlySpan<int> s = default;
            for (int i = 1; i < 4; i++)
            {
                switch (Make(i))
                {
                    case Some<Node>(var n) when n.V > 0:
                        Show(s);
                        s = n.Items.AsReadOnlySpan();
                        break;
                    default:
                        break;
                }
            }

            static bool Show(ReadOnlySpan<int> s)
            {
                WriteLine(s.Length > 0 ? s[0] : -1);
                return true;
            }
            static Option<Node> Make(int i)
            {
                if (i > 4) return None;
                Vec<int> t = [i * 10, i * 10 + 1, i * 10 + 2];
                return Some(new Node(i, Move(t)));
            }

            public sealed class Node(int v, Vec<int> items)
            {
                public int V = v;
                public Vec<int> Items = items;
            }
            """ };
        yield return new object[] { "two-bindings-in-one-condition", """
            int i = 0;
            ReadOnlySpan<int> s = default;
            do
            {
                i++;
            } while (Make(i) is Some<Node>(var a) && Make(i) is Some<Node>(var b) && Show(s) && (s = b.Items.AsReadOnlySpan()).Length > a.V - i);
            WriteLine(i);

            static bool Show(ReadOnlySpan<int> s)
            {
                WriteLine(s.Length > 0 ? s[0] : -1);
                return true;
            }
            static Option<Node> Make(int i)
            {
                if (i > 4) return None;
                Vec<int> t = [i * 10, i * 10 + 1, i * 10 + 2];
                return Some(new Node(i, Move(t)));
            }

            public sealed class Node(int v, Vec<int> items)
            {
                public int V = v;
                public Vec<int> Items = items;
            }
            """ };
        yield return new object[] { "generic-body", """
            Run(0);

            static void Run<T>(T tag) where T : unmanaged
            {
                int i = 0;
                ReadOnlySpan<int> s = default;
                do
                {
                    i++;
                } while (Make(i) is Some<Node>(var n) && Show(s) && (s = n.Items.AsReadOnlySpan()).Length > 0);
                WriteLine(i);
            }

            static bool Show(ReadOnlySpan<int> s)
            {
                WriteLine(s.Length > 0 ? s[0] : -1);
                return true;
            }
            static Option<Node> Make(int i)
            {
                if (i > 4) return None;
                Vec<int> t = [i * 10, i * 10 + 1, i * 10 + 2];
                return Some(new Node(i, Move(t)));
            }

            public sealed class Node(int v, Vec<int> items)
            {
                public int V = v;
                public Vec<int> Items = items;
            }
            """ };
        yield return new object[] { "result-guard-fails", """
            ReadOnlySpan<int> s = default;
            for (int i = 1; i < 4; i++)
            {
                switch (i)
                {
                    case var k when Make(k) is Ok<Node>(var n) && Show(s) && (s = n.Items.AsReadOnlySpan()).Length > 9:
                        WriteLine("long");
                        return;
                    default:
                        break;
                }
            }
            WriteLine("done");

            static bool Show(ReadOnlySpan<int> s)
            {
                WriteLine(s.Length > 0 ? s[0] : -1);
                return true;
            }
            static Result<Node, int> Make(int i)
            {
                if (i > 4) return Err(i);
                Vec<int> t = [i * 10, i * 10 + 1, i * 10 + 2];
                return Ok(new Node(Move(t)));
            }

            public sealed class Node(Vec<int> items)
            {
                public Vec<int> Items = items;
            }
            """ };
        yield return new object[] { "do-while-out-variable", """
            int i = 0;
            ReadOnlySpan<int> s = default;
            do
            {
                i++;
            } while (Next(i, out Node n) && Show(s) && (s = n.Items.AsReadOnlySpan()).Length > 0);
            WriteLine(i);

            static bool Show(ReadOnlySpan<int> s)
            {
                WriteLine(s.Length > 0 ? s[0] : -1);
                return true;
            }
            static bool Next(int i, out Node n)
            {
                Vec<int> t = [i * 10, i * 10 + 1];
                n = new Node(Move(t));
                return i < 4;
            }

            public sealed class Node(Vec<int> items)
            {
                public Vec<int> Items = items;
            }
            """ };
    }

    [Theory]
    [MemberData(nameof(OutlivedBorrows))]
    public async Task ViewIntoEndedScope_Reject(string shape, string source)
    {
        Assert.NotEmpty(shape);
        await Round12RuleWitness.RejectAsync(source, "VIB003", exact: true);
    }

    public static IEnumerable<object[]> LostResources()
    {
        yield return new object[] { "while-false-edge", """
            int i = 0;
            while (Open(i) is Some<Lease>(var l) && i < 2)
            {
                using var u = Move(l);
                WriteLine(u.Id);
                i++;
            }
            WriteLine(i);

            static Option<Lease> Open(int i)
            {
                if (i > 4) return None;
                return Some(new Lease(i));
            }

            public sealed class Lease(int id) : IDisposable
            {
                public int Id = id;
                public void Dispose() => WriteLine(-Id);
            }
            """ };
        yield return new object[] { "for-false-edge", """
            int i = 0;
            for (; Open(i) is Some<Lease>(var l) && i < 2; i++)
            {
                using var u = Move(l);
                WriteLine(u.Id);
            }
            WriteLine(i);

            static Option<Lease> Open(int i)
            {
                if (i > 4) return None;
                return Some(new Lease(i));
            }

            public sealed class Lease(int id) : IDisposable
            {
                public int Id = id;
                public void Dispose() => WriteLine(-Id);
            }
            """ };
        yield return new object[] { "guard-fails-holding-a-resource", """
            for (int i = 1; i < 4; i++)
            {
                switch (i)
                {
                    case var k when Open(k) is Some<Lease>(var l) && k > 9:
                    {
                        using var u = Move(l);
                        WriteLine(u.Id);
                        return;
                    }
                    default:
                        break;
                }
            }
            WriteLine("done");

            static Option<Lease> Open(int i)
            {
                if (i > 4) return None;
                return Some(new Lease(i));
            }

            public sealed class Lease(int id) : IDisposable
            {
                public int Id = id;
                public void Dispose() => WriteLine(-Id);
            }
            """ };
        yield return new object[] { "do-while-never-consumed", """
            int k = 0;
            do
            {
                k++;
            } while (Open(k) is Some<Lease>(var l) && k < 3);
            WriteLine(k);

            static Option<Lease> Open(int i)
            {
                if (i > 4) return None;
                return Some(new Lease(i));
            }

            public sealed class Lease(int id) : IDisposable
            {
                public int Id = id;
                public void Dispose() => WriteLine(-Id);
            }
            """ };
    }

    [Theory]
    [MemberData(nameof(LostResources))]
    public async Task LinearBindingOfEndedScope_Reject(string shape, string source)
    {
        Assert.NotEmpty(shape);
        await Round12RuleWitness.RejectAsync(source, "VIB006", exact: true);
    }

    public static IEnumerable<object[]> Controls()
    {
        yield return new object[] { "loop-condition-bindings", """
            int i = 0;
            do
            {
                i++;
            } while (Make(i) is Some<Node>(var n) && n.Items[0] < 1000 && Sum(n.Items.AsReadOnlySpan()) > 0);
            WriteLine(i);
            for (int k = 1; Make(k) is Some<Node>(var m) && m.V < 3; k++) WriteLine(m.Items.Count);

            static int Sum(ReadOnlySpan<int> s)
            {
                int t = 0;
                foreach (var x in s) t += x;
                return t;
            }

            static Option<Node> Make(int i)
            {
                if (i > 4) return None;
                Vec<int> t = [i * 10, i * 10 + 1, i * 10 + 2, i * 10 + 3];
                return Some(new Node(i, Move(t)));
            }

            public sealed class Node(int v, Vec<int> items)
            {
                public int V = v;
                public Vec<int> Items = items;
            }
            """, "5\n4\n4\n" };
        yield return new object[] { "linear-bindings", """
            int i = 1;
            while (Open(i) is Some<Lease>(var l))
            {
                using var u = Move(l);
                i++;
                if (i == 3) continue;
                WriteLine(u.Id);
            }
            WriteLine(i);
            do
            {
                i--;
            } while (Open(i) is Some<Lease>(var m) && Close(Move(m)) > 2);
            WriteLine(i);

            static int Close(Lease l)
            {
                using var u = Move(l);
                return u.Id;
            }

            static Option<Lease> Open(int i)
            {
                if (i > 4) return None;
                return Some(new Lease(i));
            }

            public sealed class Lease(int id) : IDisposable
            {
                public int Id = id;
                public void Dispose() => WriteLine(-Id);
            }
            """, "1\n-1\n-2\n3\n-3\n4\n-4\n5\n-4\n-3\n-2\n2\n" };
        yield return new object[] { "binding-moved-in-body", """
            Option<Node> list = None;
            for (int i = 1; i < 6; i++) list = Some(new Node(i, list.Take()));
            Option<Node> kept = None;
            while (Pop(ref list) is Some<Node>(var n))
            {
                if (n.V == 4) continue;
                if (n.V == 1) break;
                n.Next = kept.Take();
                kept = Some(Move(n));
            }
            int t = 0;
            while (kept.Take() is Some<Node>(var m))
            {
                t = t * 10 + m.V;
                kept = m.Next.Take();
            }
            WriteLine(t);
            WriteLine(list.IsSome);

            static Option<Node> Pop(ref Option<Node> l)
            {
                if (l.Take() is not Some<Node>(var n)) return None;
                l = n.Next.Take();
                return Some(Move(n));
            }

            public sealed class Node(int v, Option<Node> next)
            {
                public int V = v;
                public Option<Node> Next = next;
            }
            """, "235\nFalse\n" };
        yield return new object[] { "negated-nested-and-stepped", """
            for (int i = 1; Make(i) is Some<Node>(var n) && n.V < 20; i += n.V)
            {
                if (n.V == 2) continue;
                WriteLine(n.V);
            }
            int k = 0;
            do
            {
                k++;
            } while (!(Make(k) is Some<Node>(var p) && p.V > 2));
            WriteLine(k);
            while (Make(k) is not NoneType) k++;
            WriteLine(k);
            while (!(Make(k) is Some<Node>(var q)) || q.V > 9) k--;
            WriteLine(k);
            int j = 0;
            do
            {
                j++;
            } while (Make(j) is Some<Node>(var u) && Sum(u.Items.AsReadOnlySpan()[1..]) < 50);
            WriteLine(j);
            WriteLine(Find(6));
            WriteLine(Find(12));
            WriteLine(Find(99));

            static int Find(int want)
            {
                for (int a = 1; Make(a) is Some<Node>(var x); a++)
                {
                    for (int b = 1; Make(b) is Some<Node>(var y) && y.V <= x.V; b++)
                    {
                        if (x.V * y.V == want) return x.V * 10 + y.V;
                    }
                }
                return -1;
            }

            static int Sum(ReadOnlySpan<int> s)
            {
                int t = 0;
                foreach (var x in s) t += x;
                return t;
            }

            static Option<Node> Make(int i)
            {
                if (i > 4) return None;
                Vec<int> t = [i * 10, i * 10 + 1, i * 10 + 2];
                return Some(new Node(i, Move(t)));
            }

            public sealed class Node(int v, Vec<int> items)
            {
                public int V = v;
                public Vec<int> Items = items;
            }
            """, "1\n4\n3\n5\n4\n3\n32\n43\n-1\n" };
        yield return new object[] { "guard-bindings-in-loop", """
            for (int i = 0; i < 7; i++)
            {
                switch (i)
                {
                    case var k when Make(k) is Some<Node>(var n) && n.V > 2:
                        WriteLine(n.Items[0]);
                        break;
                    case 2 when Make(9) is not Some<Node>(var q):
                        WriteLine("none");
                        break;
                    default:
                        WriteLine(-i);
                        break;
                }
                WriteLine(Make(i) switch
                {
                    Some<Node>(var a) when Make(a.V + 1) is Some<Node>(var b) => b.V,
                    Some<Node>(var r) => r.V * 100,
                    NoneType => 0,
                });
            }

            static Option<Node> Make(int i)
            {
                if (i > 4) return None;
                Vec<int> t = [i * 10, i * 10 + 1, i * 10 + 2];
                return Some(new Node(i, Move(t)));
            }

            public sealed class Node(int v, Vec<int> items)
            {
                public int V = v;
                public Vec<int> Items = items;
            }
            """, "0\n1\n-1\n2\nnone\n3\n30\n4\n40\n400\n-5\n0\n-6\n0\n" };
        yield return new object[] { "expression-bodied-members", """
            WriteLine(First(1));
            WriteLine(First(9));
            Print(2);
            WriteLine(new Reader(3).Value);
            WriteLine(new Reader(9).Value);
            WriteLine(new Reader(2).At(1));

            static int First(int i) => Factory.Make(i) is Some<Node>(var n) && n.Items.Count > 2 ? n.Items[1] : -1;
            static void Print(int i) => WriteLine(Factory.Make(i) is Some<Node>(var n) ? n.V : -1);

            public readonly struct Reader(int i)
            {
                public int Value => Factory.Make(i) is Some<Node>(var n) ? n.V : 0;
                public int At(int k) => Factory.Make(i) switch { Some<Node>(var n) when n.V > k => n.Items[k], _ => -2 };
            }

            public static class Factory
            {
                public static Option<Node> Make(int i)
                {
                    if (i > 4) return None;
                    Vec<int> t = [i * 10, i * 10 + 1, i * 10 + 2];
                    return Some(new Node(i, Move(t)));
                }
            }

            public sealed class Node(int v, Vec<int> items)
            {
                public int V = v;
                public Vec<int> Items = items;
            }
            """, "11\n-1\n2\n3\n0\n21\n" };
        yield return new object[] { "guards-over-an-owned-payload", """
            for (int i = 0; i < 3; i++)
            {
                if (Make(i) is Some<Pair>(var p) && p.A.Take() is Some<Node>(var n)) WriteLine(n.V + p.K);
                else WriteLine("no");
                WriteLine(Get(i));
            }

            static int Get(int i) => Make(i) switch
            {
                Some<Pair>(var p) when p.A.IsSome => p.K + 100,
                Some<Pair>(var q) => q.K,
                NoneType => -1,
            };

            static Option<Pair> Make(int i)
            {
                if (i == 0) return None;
                if (i == 1) return Some(new Pair(Some(new Node(7)), 1));
                return Some(new Pair(None, 2));
            }

            public sealed class Pair(Option<Node> a, int k)
            {
                public Option<Node> A = a;
                public int K = k;
            }
            public sealed class Node(int v) { public int V = v; }
            """, "no\n-1\n8\n101\nno\n2\n" };
        yield return new object[] { "cursor-bindings-rebound", """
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
            """, "4\n4\n3\n3\n" };
        yield return new object[] { "spans-advanced-in-loops", """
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
            """, "1\n2\n3\n5\n7\n9\n60\n" };
        yield return new object[] { "view-used-within-the-pass", """
            ReadOnlySpan<int> s = default;
            int i = 1;
            while (Make(i) is Some<Node>(var n) && (s = n.Items.AsReadOnlySpan()).Length > 0)
            {
                WriteLine(s[0]);
                i++;
            }
            WriteLine(i);

            static Option<Node> Make(int i)
            {
                if (i > 4) return None;
                Vec<int> t = [i * 10, i * 10 + 1, i * 10 + 2];
                return Some(new Node(i, Move(t)));
            }

            public sealed class Node(int v, Vec<int> items)
            {
                public int V = v;
                public Vec<int> Items = items;
            }
            """, "10\n20\n30\n40\n5\n" };
        yield return new object[] { "view-replaced-after-the-loop", """
            ReadOnlySpan<int> s = default;
            for (int i = 1; i < 4; i++)
            {
                while (Make(i) is Some<Node>(var n) && (s = n.Items.AsReadOnlySpan()).Length > 9) return;
                s = default;
                WriteLine(s.Length);
            }

            static Option<Node> Make(int i)
            {
                if (i > 4) return None;
                Vec<int> t = [i * 10, i * 10 + 1, i * 10 + 2];
                return Some(new Node(i, Move(t)));
            }

            public sealed class Node(int v, Vec<int> items)
            {
                public int V = v;
                public Vec<int> Items = items;
            }
            """, "0\n0\n0\n" };
        yield return new object[] { "union-switch-break-and-continue", """
            int total = 0;
            for (int i = 1; i < 7; i++)
            {
                switch (Make(i))
                {
                    case Some<Node>(var n) when Make(i + 1) is Some<Node>(var o) && o.V > 2:
                        total += n.V + o.Items[0];
                        break;
                    case Some<Node>(var m):
                        total += m.V;
                        continue;
                    default:
                        total += 100;
                        break;
                }
                total += 1000;
            }
            WriteLine(total);

            static Option<Node> Make(int i)
            {
                if (i > 4) return None;
                Vec<int> t = [i * 10, i * 10 + 1, i * 10 + 2];
                return Some(new Node(i, Move(t)));
            }

            public sealed class Node(int v, Vec<int> items)
            {
                public int V = v;
                public Vec<int> Items = items;
            }
            """, "4280\n" };
        yield return new object[] { "short-circuit-value-bindings", """
            for (int i = 1; i < 5; i++)
            {
                bool both = Make(i) is Some<Node>(var a) && Make(i + 1) is Some<Node>(var b) && a.V < b.V;
                WriteLine(both);
            }

            static Option<Node> Make(int i)
            {
                if (i > 4) return None;
                Vec<int> t = [i * 10, i * 10 + 1, i * 10 + 2];
                return Some(new Node(i, Move(t)));
            }

            public sealed class Node(int v, Vec<int> items)
            {
                public int V = v;
                public Vec<int> Items = items;
            }
            """, "True\nTrue\nTrue\nFalse\n" };
        yield return new object[] { "view-that-outlives-the-false-edge", """
            Vec<int> t = [1, 2, 3];
            Option<Node> o = Some(new Node(Move(t)));
            ReadOnlySpan<int> s = default;
            while (o is Some<Node>(var n) && (s = n.Items.AsReadOnlySpan()).Length > 9)
            {
                return;
            }
            WriteLine(s.Length);

            public sealed class Node(Vec<int> items) { public Vec<int> Items = items; }
            """, "3\n" };
    }

    [Theory]
    [MemberData(nameof(Controls))]
    public async Task ScopedBindings_Accept(string shape, string source, string expected)
    {
        Assert.NotEmpty(shape);
        await Round12RuleWitness.AcceptAsync(source, expected);
    }
}
