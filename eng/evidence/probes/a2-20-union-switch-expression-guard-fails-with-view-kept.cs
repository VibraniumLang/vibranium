ReadOnlySpan<int> s = default;
for (int i = 1; i < 4; i++)
{
    int m = Num(i) switch
    {
        Some<int>(var k) when Make(k) is Some<Node>(var n) && Show(s) && (s = n.Items.AsReadOnlySpan()).Length > 9 => Size(s = default),
        _ => 2,
    };
    WriteLine(m);
}

static int Size(ReadOnlySpan<int> s) => s.Length;

static Option<int> Num(int i)
{
    if (i > 9) return None;
    return Some(i);
}

static bool Show(ReadOnlySpan<int> s)
{
    WriteLine(s.Length > 0 ? s[0] : -1);
    return true;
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
