Option<Node> list = None;
for (int i = 1; i < 5; i++) Append(list.AsMut(), i);
WriteLine(Count(list.AsRef()));
if (Last(list.AsRef()) is Some<Node>(var l)) WriteLine(l.V);
RemoveSecond(list.AsMut());
WriteLine(Count(list.AsRef()));
if (Skip(list.AsRef()) is Some<Node>(var k)) WriteLine(k.V);

static void Append(OptionMut<Node> cur, int v)
{
    while (cur is Some<Node>(var n)) cur = n.Next.AsMut();
    cur.Set(Some(new Node(v, None)));
}

static int Count(OptionRef<Node> cur)
{
    int k = 0;
    while (cur is Some<Node>(var n))
    {
        k++;
        cur = n.Next.AsRef();
    }
    return k;
}

static OptionRef<Node> Last(OptionRef<Node> cur)
{
    while (cur is Some<Node>(var n) && n.Next.IsSome) cur = n.Next.AsRef();
    return cur;
}

static OptionRef<Node> Skip(OptionRef<Node> cur)
{
    if (cur is not Some<Node>(var n)) return cur;
    cur = n.Next.AsRef();
    return cur;
}

static void RemoveSecond(OptionMut<Node> cur)
{
    {
        if (cur is not Some<Node>(var n)) return;
        cur = n.Next.AsMut();
    }
    Option<Node> rest = None;
    if (cur is Some<Node>(var m)) rest = m.Next.Take();
    cur.Set(Move(rest));
}

public sealed class Node(int v, Option<Node> next)
{
    public int V = v;
    public Option<Node> Next = next;
}
