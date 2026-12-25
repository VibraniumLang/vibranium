int k = 0;
for (int i = 1; i < 7; i++)
{
    if (Make(i) is Some<Node>) k += 1;
    if (Make(i) is not NoneType) k += 10;
    if (Make(i) is Some<Node>(_)) k += 100;
    if (Make(i).IsSome) k += 1000;
    k += Make(i) switch { Some<Node> => 10000, NoneType => 0 };
}
WriteLine(k);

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
