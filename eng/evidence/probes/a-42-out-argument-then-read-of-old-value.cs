var n = new Node(5);
WriteLine(Swap(out n, n.V));
WriteLine(n.V);

static int Swap(out Node n, int old)
{
    n = new Node(old + 1);
    return old;
}

public sealed class Node(int v) { public int V = v; }
