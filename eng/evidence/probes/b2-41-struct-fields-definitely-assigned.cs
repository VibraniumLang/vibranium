Outer o;
o.In.X = 1;
o.In.Y = 2;
o.Z = 3;
WriteLine(Sum(o));
static int Sum(Outer o) => o.In.X + o.In.Y + o.Z;
public struct Inner
{
    public int X;
    public int Y;
}
public struct Outer
{
    public Inner In;
    public int Z;
}
