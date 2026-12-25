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
