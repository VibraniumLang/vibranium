int z = 5;
ref int r = ref z;
switch (Make(3))
{
    case Some<Node>(var n):
        r = ref n.V;
        break;
    case NoneType:
        break;
}
Vec<int> noise = [77, 78, 79, 80];
WriteLine(r);
WriteLine(noise[0]);

static Option<Node> Make(int i)
{
    if (i > 4) return None;
    Vec<int> t = [i * 10, i * 10 + 1, i * 10 + 2, i * 10 + 3];
    return Some(new Node(i, Move(t)));
}

public sealed class Node(int v, Vec<int> items)
{
    public int V = v;
    public Vec<int> Items = items;
}
