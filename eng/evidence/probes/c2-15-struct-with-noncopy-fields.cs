var bag = new Bag(3);
WriteLine(bag.Total());
bag.Items = new Vec<int>(1);
bag.Items.Push(10);
bag.Head = Some(new Node(5));
bag.Head = Some(new Node(6));
WriteLine(bag.Total());
bag = new Bag(2);
WriteLine(bag.Total());
var other = Through(bag);
WriteLine(other.Total());
var holder = new Holder(new Bag(1));
holder.B = new Bag(4);
WriteLine(holder.B.Total());
Option<Bag> ob = Some(new Bag(2));
ob = Some(new Bag(5));
WriteLine(ob.IsSome);
var taken = ob.Take();
WriteLine(taken.IsSome);

static Bag Through(Bag b)
{
    b.Name += "!";
    return b;
}

public struct Bag
{
    public Vec<int> Items;
    public StringBuf Name;
    public Option<Node> Head;
    public Bag(int n)
    {
        Items = new Vec<int>(n);
        for (int i = 0; i < n; i++) Items.Push(i);
        Name = new StringBuf(n);
        Name += "bag";
        Head = n > 1 ? Some(new Node(n)) : None;
    }
    public readonly int Total() => Items.Count * 100 + Name.Length * 10 + (Head.IsSome ? 1 : 0);
}
public sealed class Node(int v)
{
    public int V = v;
    public Vec<long> Data = new Vec<long>(2);
}
public sealed class Holder(Bag b)
{
    public Bag B = b;
}
