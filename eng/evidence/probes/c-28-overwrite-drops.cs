var sb = new StringBuf(2);
for (int i = 0; i < 20; i++)
{
    sb = Grow(sb, i);
}
WriteLine(sb.Length);
sb = Pick(sb, true);
WriteLine(sb.Length);
sb = Pick(sb, false);
WriteLine(sb.Length);
var n = new Node(1);
n = new Node(2);
n.Next = Some(new Node(3));
n.Next = Some(new Node(4));
n.Next = None;
n.Next = Some(new Node(5));
WriteLine(n.V);
WriteLine(n.Next.IsSome);
Option<Vec<int>> slot = Some(new Vec<int>(4));
slot = Some(new Vec<int>(8));
var old = slot.Replace(Some(new Vec<int>(1)));
WriteLine(old.IsSome);
var taken = slot.Take();
WriteLine(taken.IsSome);
WriteLine(slot.IsSome);

static StringBuf Grow(StringBuf s, int i)
{
    s.Append(i);
    return s;
}
static StringBuf Pick(StringBuf s, bool keep) => keep ? s : new StringBuf(1);

public sealed class Node(int v)
{
    public int V = v;
    public Option<Node> Next = None;
}
