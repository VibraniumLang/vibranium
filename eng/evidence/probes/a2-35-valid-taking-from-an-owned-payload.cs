for (int i = 0; i < 3; i++)
{
    if (Make(i) is Some<Pair>(var p) && p.A.Take() is Some<Node>(var n)) WriteLine(n.V + p.K);
    else WriteLine("no");
    WriteLine(Get(i));
}

static int Get(int i) => Make(i) switch
{
    Some<Pair>(var p) when p.A.IsSome => p.K + 100,
    Some<Pair>(var q) => q.K,
    NoneType => -1,
};

static Option<Pair> Make(int i)
{
    if (i == 0) return None;
    if (i == 1) return Some(new Pair(Some(new Node(7)), 1));
    return Some(new Pair(None, 2));
}

public sealed class Pair(Option<Node> a, int k)
{
    public Option<Node> A = a;
    public int K = k;
}
public sealed class Node(int v) { public int V = v; }
