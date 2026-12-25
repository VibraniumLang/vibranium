Option<Node> list = Some(new Node(1, Some(new Node(2, None))));
WriteLine(Cut(list.AsMut()));
static int Cut(OptionMut<Node> cur)
{
    OptionMut<Node> head = cur;
    if (head is not Some<Node>(var n)) return 0;
    cur = n.Next.AsMut();
    head.Set(None);
    cur.Set(None);
    return 1;
}
public sealed class Node(int v, Option<Node> next) { public int V = v; public Option<Node> Next = next; }
