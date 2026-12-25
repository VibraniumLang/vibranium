WriteLine(Run(1));
WriteLine(Run(2));
WriteLine(Run(0));

static int Run(int i)
{
    if (Make(i) is Some<Option<Node>>(Some<Node>(var n))) return Take(Move(n));
    return -1;
}

static int Take(Node n) => n.V;

static Option<Option<Node>> Make(int i)
{
    if (i == 0) return None;
    Option<Node> inner = None;
    if (i == 1) inner = Some(new Node(7));
    return Some(Move(inner));
}

public sealed class Node(int v) { public int V = v; }
