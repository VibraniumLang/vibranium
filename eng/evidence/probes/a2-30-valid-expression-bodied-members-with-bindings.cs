WriteLine(First(1));
WriteLine(First(9));
Print(2);
WriteLine(new Reader(3).Value);
WriteLine(new Reader(9).Value);
WriteLine(new Reader(2).At(1));

static int First(int i) => Factory.Make(i) is Some<Node>(var n) && n.Items.Count > 2 ? n.Items[1] : -1;
static void Print(int i) => WriteLine(Factory.Make(i) is Some<Node>(var n) ? n.V : -1);

public readonly struct Reader(int i)
{
    public int Value => Factory.Make(i) is Some<Node>(var n) ? n.V : 0;
    public int At(int k) => Factory.Make(i) switch { Some<Node>(var n) when n.V > k => n.Items[k], _ => -2 };
}

public static class Factory
{
    public static Option<Node> Make(int i)
    {
        if (i > 4) return None;
        Vec<int> t = [i * 10, i * 10 + 1, i * 10 + 2];
        return Some(new Node(i, Move(t)));
    }
}

public sealed class Node(int v, Vec<int> items)
{
    public int V = v;
    public Vec<int> Items = items;
}
