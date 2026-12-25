int i = 0;
int z = 0;
ref int r = ref z;
do
{
    i++;
} while (Make(i) is Some<Node>(var n) && Show(r) && (r = ref n.V) < 9);
WriteLine(i);

static bool Show(int x)
{
    WriteLine(x);
    return true;
}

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
