Option<Node> head = None;
for (int i = 0; i < 1000000; i++)
{
    head = Some(new Node(i, head.Take()));
}
WriteLine(head.Unwrap().V);
var root = new Tree(0);
WriteLine(Build(ref root, 300000));

static long Build(ref Tree root, int depth)
{
    long count = 1;
    Option<Tree> chain = None;
    for (int i = depth; i > 0; i--)
    {
        var t = new Tree(i);
        t.Left = chain.Take();
        t.Right = Some(new Tree(-i));
        chain = Some(t);
        count += 2;
    }
    root.Left = chain;
    return count;
}

public sealed class Node(int v, Option<Node> next)
{
    public int V = v;
    public Option<Node> Next = next;
}
public sealed class Tree(int v)
{
    public int V = v;
    public Option<Tree> Left = None;
    public Option<Tree> Right = None;
}
