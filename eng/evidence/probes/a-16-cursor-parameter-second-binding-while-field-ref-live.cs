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
