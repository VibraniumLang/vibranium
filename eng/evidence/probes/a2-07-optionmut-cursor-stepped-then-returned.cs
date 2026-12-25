Option<Node> list = Some(new Node(1, Some(new Node(2, Some(new Node(3, None))))));
Option<Node> other = Some(new Node(9, None));
OptionMut<Node> c = Second(list.AsMut(), other.AsMut());
list = None;
c.Set(None);
WriteLine(list.IsSome);

[return: LifetimeOf("b")]
static OptionMut<Node> Second(OptionMut<Node> a, OptionMut<Node> b)
{
    if (a is not Some<Node>(var n)) return b;
    a = n.Next.AsMut();
    return a;
}

public sealed class Node(int v, Option<Node> next)
{
    public int V = v;
    public Option<Node> Next = next;
}
