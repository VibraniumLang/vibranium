int t = 0;
for (int i = 1; i < 4; i++)
{
    foreach (var x in Make(i) is Some<Node>(var n) ? n.Items.AsReadOnlySpan() : default)
    {
        Vec<int> noise = [1000, 1001, 1002, 1003];
        t += x + noise.Count;
    }
}
WriteLine(t);

static Option<Node> Make(int i)
{
    Vec<int> t = [i * 10, i * 10 + 1, i * 10 + 2, i * 10 + 3];
    return Some(new Node(Move(t)));
}

public sealed class Node(Vec<int> items) { public Vec<int> Items = items; }
