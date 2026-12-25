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
