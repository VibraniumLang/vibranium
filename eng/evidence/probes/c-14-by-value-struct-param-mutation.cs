var a = new Big(1);
WriteLine(Bump(a));
WriteLine(a.A);
WriteLine(a.H);
var s = new Small(5);
WriteLine(BumpSmall(s));
WriteLine(s.V);
WriteLine(Chain(a));
WriteLine(a.A);
var holder = new Holder(new Big(7));
WriteLine(Bump(holder.B));
WriteLine(holder.B.A);

static int Bump(Big b)
{
    b.A += 100;
    b.H = 42;
    b.Inc();
    return b.A + b.H;
}
static int BumpSmall(Small s)
{
    s.V *= 3;
    return s.V;
}
static int Chain(Big b)
{
    b.A = 1000;
    return Bump(b) + b.A;
}

public struct Big(int a)
{
    public int A = a;
    public long B = 2;
    public long C = 3;
    public long D = 4;
    public long E = 5;
    public long F = 6;
    public long G = 7;
    public int H = 8;
    public void Inc() => A += 1;
}
public struct Small(int v)
{
    public int V = v;
}
public sealed class Holder(Big b)
{
    public Big B = b;
}
