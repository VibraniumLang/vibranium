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
