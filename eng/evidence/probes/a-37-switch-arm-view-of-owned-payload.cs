ReadOnlySpan<int> s = Make(1) switch
{
    Some<Node>(var n) => n.Items.AsReadOnlySpan(),
    NoneType => default,
};
WriteLine(s[0]);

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
