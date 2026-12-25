for (int i = 1; Make(i) is Some<Node>(var n) && n.V < 20; i += n.V)
{
    if (n.V == 2) continue;
    WriteLine(n.V);
}
int k = 0;
do
{
    k++;
} while (!(Make(k) is Some<Node>(var p) && p.V > 2));
WriteLine(k);
while (Make(k) is not NoneType) k++;
WriteLine(k);
while (!(Make(k) is Some<Node>(var q)) || q.V > 9) k--;
WriteLine(k);
int j = 0;
do
{
    j++;
} while (Make(j) is Some<Node>(var u) && Sum(u.Items.AsReadOnlySpan()[1..]) < 50);
WriteLine(j);
WriteLine(Find(6));
WriteLine(Find(12));
WriteLine(Find(99));

static int Find(int want)
{
    for (int a = 1; Make(a) is Some<Node>(var x); a++)
    {
        for (int b = 1; Make(b) is Some<Node>(var y) && y.V <= x.V; b++)
        {
            if (x.V * y.V == want) return x.V * 10 + y.V;
        }
    }
    return -1;
}

static int Sum(ReadOnlySpan<int> s)
{
    int t = 0;
    foreach (var x in s) t += x;
    return t;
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
