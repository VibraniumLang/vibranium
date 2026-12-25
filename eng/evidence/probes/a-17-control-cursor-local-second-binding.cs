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
