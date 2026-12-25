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
    if (a is not Some<Node>(var m)) return b;
    ReadOnlySpan<int> s = m.Items.AsReadOnlySpan();
    s = s[1..];
    return s;
}

public sealed class Node(Vec<int> items, Option<Node> next)
{
    public Vec<int> Items = items;
    public Option<Node> Next = next;
}
