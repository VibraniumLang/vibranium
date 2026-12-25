WriteLine(First(1));
WriteLine(First(9));
WriteLine(new Cell().X);

static int First(int i) => Make(i) is Some<Node>(var n) && n.Items.Count > 2 ? n.Items[1] : -1;

static Option<Node> Make(int i)
{
    if (i > 4) return None;
    Vec<int> t = [i * 10, i * 10 + 1, i * 10 + 2, i * 10 + 3];
    return Some(new Node(Move(t)));
}

public sealed class Node(Vec<int> items) { public Vec<int> Items = items; }
public sealed class Cell
{
    public int X = Mk() is Some<Node>(var n) ? n.Items.Count : 0;
    static Option<Node> Mk() => Some(new Node([1, 2, 3]));
}
