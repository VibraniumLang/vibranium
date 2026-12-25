var root = new Node(1);
root.Next = Some(new Node(2));
var m = root.Next.AsMut();
m.Set(Some(new Node(3)));
var old = m.Replace(Some(new Node(4)));
WriteLine(old.IsSome);
var gone = m.Take();
WriteLine(gone.IsSome);
WriteLine(root.Next.IsSome);
m = root.Next.AsMut();
m.Set(Some(new Node(5)));
m.Set(None);
m.Set(Some(new Node(6)));
if (root.Next.AsMut() is Some<Node>(var n))
{
    n.V = 60;
    n.Next = Some(new Node(7));
    n.Next.AsMut().Set(Some(new Node(8)));
}
WriteLine(Sum(in root));

static int Sum(in Node n)
{
    int s = n.V;
    if (n.Next is Some<Node>(var c)) s += Sum(in c);
    return s;
}

public sealed class Node(int v)
{
    public int V = v;
    public Option<Node> Next = None;
    public Vec<int> Data = new Vec<int>(4);
}
