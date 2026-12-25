Option<Node> list = Some(new Node(1, Some(new Node(2, None))));
Option<Node> other = Some(new Node(9, None));
OptionRef<Node> c = Second(list.AsRef(), other.AsRef());
list = None;
if (c is Some<Node>(var n)) WriteLine(n.V);

[return: LifetimeOf("b")]
static OptionRef<Node> Second(OptionRef<Node> a, OptionRef<Node> b)
{
    if (a is not Some<Node>(var n)) return b;
    a = n.Next.AsRef();
    return a;
}

public sealed class Node(int v, Option<Node> next)
{
    public int V = v;
    public Option<Node> Next = next;
}
