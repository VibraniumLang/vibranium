Option<Node> list = Some(new Node([1], Some(new Node([2, 3, 4], Some(new Node([5, 6], None))))));
ReadOnlySpan<int> r = Longest(list.AsRef());
WriteLine(r.Length);
WriteLine(r[0]);

static ReadOnlySpan<int> Longest(OptionRef<Node> cur)
{
    ReadOnlySpan<int> best = default;
    while (cur is Some<Node>(var n))
    {
        if (n.Items.Count > best.Length) best = n.Items.AsReadOnlySpan();
        cur = n.Next.AsRef();
    }
    return best;
}

public sealed class Node(Vec<int> items, Option<Node> next)
{
    public Vec<int> Items = items;
    public Option<Node> Next = next;
}
