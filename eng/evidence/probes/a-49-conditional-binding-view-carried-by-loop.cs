ReadOnlySpan<int> s = default;
for (int i = 1; i < 4; i++)
{
    WriteLine(s.Length > 0 ? s[0] : -1);
    s = Make(i) is Some<Node>(var n) ? n.Items.AsReadOnlySpan() : default;
}

static Option<Node> Make(int i)
{
    Vec<int> t = [i * 10, i * 10 + 1, i * 10 + 2, i * 10 + 3];
    return Some(new Node(Move(t)));
}

public sealed class Node(Vec<int> items) { public Vec<int> Items = items; }
