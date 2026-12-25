// Programs SPEC 3.2 and 3.3 call valid.
WriteLine(MakeVec(7).AsSpan()[1]);
if (Peek(MakeNode(7)) is Some<Node>(var n)) WriteLine(n.V);
foreach (var x in MakeVec(3)) WriteLine(x);
Vec<int> v = [1, 1];
for (int i = 2; i < 10; i++) { v.Push(0); v[i] = v[i - 1] + v[i - 2]; }
v.Push(v.Count);
WriteLine(v[9]); WriteLine(v[^1]);
WriteLine(First([1, 2, 3], [4, 5, 6, 7]));
Option<Node> list = Some(new Node(1)); list.UnwrapMut().Next = Some(new Node(2));
Append(ref list, 3);
WriteLine(list.UnwrapMut().Next.UnwrapMut().Next.UnwrapMut().V);
Span<int> sp = v.AsSpan(); foreach (var x in sp) if (x == 55) WriteLine(sp.Length);
int z = (sp = []).Length; WriteLine(z);
static Vec<int> MakeVec(int a) { Vec<int> r = [a, a + 1]; return r; }
static Node MakeNode(int a) => new Node(a);
static OptionRef<Node> Peek(in Node n) => n.Self.AsRef();
static int First(ReadOnlySpan<int> r, ReadOnlySpan<int> q) => r[(r = q).Length - 3];
static void Append(ref Option<Node> head, int v)
{
    ref var cur = ref head;
    while (cur.AsMut() is Some<Node>(var n)) cur = ref n.Next;
    cur = Some(new Node(v));
}
class Node(int v) { public int V = v; public Option<Node> Next = None; public Option<Node> Self = Wrap(v); private static Option<Node> Wrap(int v) { if (v != 7) return None; return Some(new Node(70)); } }
