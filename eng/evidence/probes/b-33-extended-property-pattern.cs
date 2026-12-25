var o = new Outer(new Inner(3));
WriteLine(o is { In.X: 3 });
WriteLine(o is { In.X: 4 });
WriteLine(o is { In: { X: 3 } });
public struct Inner
{
    public int X;
    public Inner(int x) { X = x; }
}
public struct Outer
{
    public Inner In;
    public Outer(Inner i) { In = i; }
}
