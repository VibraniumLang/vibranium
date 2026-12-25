int i = 0;
ReadOnlySpan<int> s = default;
do
{
    i++;
} while (Make(i) is Ok<Node>(var n) && Show(s) && (s = n.Items.AsReadOnlySpan()).Length > 0);
WriteLine(i);

static bool Show(ReadOnlySpan<int> s)
{
    WriteLine(s.Length > 0 ? s[0] : -1);
    return true;
}

static Result<Node, int> Make(int i)
{
    if (i > 4) return Err(i);
    Vec<int> t = [i * 10, i * 10 + 1, i * 10 + 2, i * 10 + 3];
    return Ok(new Node(Move(t)));
}

public sealed class Node(Vec<int> items)
{
    public Vec<int> Items = items;
}
