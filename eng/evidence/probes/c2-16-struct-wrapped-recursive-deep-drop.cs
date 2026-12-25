Option<Node> head = None;
for (int i = 0; i < 400000; i++)
{
    var n = new Node(i);
    n.L.Next = head.Take();
    head = Some(n);
}
WriteLine(head.IsSome);
Result<Cell, int> chain = Err(0);
for (int i = 0; i < 400000; i++)
{
    chain = Ok(new Cell(i, chain));
}
WriteLine(chain.IsOk);

public struct Link
{
    public Option<Node> Next;
    public Vec<int> Data;
    public Link(int k)
    {
        Next = None;
        Data = new Vec<int>(1);
        Data.Push(k);
    }
}
public sealed class Node(int v)
{
    public int V = v;
    public Link L = new Link(v);
}
public sealed class Cell(int v, Result<Cell, int> next)
{
    public int V = v;
    public Result<Cell, int> Next = next;
}
