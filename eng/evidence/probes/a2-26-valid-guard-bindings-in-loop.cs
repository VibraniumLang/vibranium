for (int i = 0; i < 7; i++)
{
    switch (i)
    {
        case var k when Make(k) is Some<Node>(var n) && n.V > 2:
            WriteLine(n.Items[0]);
            break;
        case 2 when Make(9) is not Some<Node>(var q):
            WriteLine("none");
            break;
        default:
            WriteLine(-i);
            break;
    }
    WriteLine(Make(i) switch
    {
        Some<Node>(var a) when Make(a.V + 1) is Some<Node>(var b) => b.V,
        Some<Node>(var r) => r.V * 100,
        NoneType => 0,
    });
}

static Option<Node> Make(int i)
{
    if (i > 4) return None;
    Vec<int> t = [i * 10, i * 10 + 1, i * 10 + 2];
    return Some(new Node(i, Move(t)));
}

public sealed class Node(int v, Vec<int> items)
{
    public int V = v;
    public Vec<int> Items = items;
}
