int i = 0;
do
{
    i++;
} while (Make(i) is Some<Node>(var n) && n.Items[0] < 1000 && Sum(n.Items.AsReadOnlySpan()) > 0);
WriteLine(i);
for (int k = 1; Make(k) is Some<Node>(var m) && m.V < 3; k++) WriteLine(m.Items.Count);

static int Sum(ReadOnlySpan<int> s)
{
    int t = 0;
    foreach (var x in s) t += x;
    return t;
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
