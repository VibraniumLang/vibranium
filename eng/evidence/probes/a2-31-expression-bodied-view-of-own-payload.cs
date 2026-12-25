ReadOnlySpan<int> s = View(1);
Vec<int> noise = [77, 78, 79];
WriteLine(s[0]);
WriteLine(noise[0]);

static ReadOnlySpan<int> View(int i) => Make(i) is Some<Node>(var n) ? n.Items.AsReadOnlySpan() : default;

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
