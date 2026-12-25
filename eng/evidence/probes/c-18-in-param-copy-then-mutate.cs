var a = new P(1);
WriteLine(ReadTwice(in a, Copy(a)));
WriteLine(a.X);
var b = a;
b.Inc();
WriteLine(a.X);
WriteLine(b.X);
P c;
c = b;
b.Inc();
WriteLine(c.X);
WriteLine(b.X);

static P Copy(P p)
{
    p.Inc();
    return p;
}
static int ReadTwice(in P p, P q) => p.X * 1000 + q.X;

public struct P(int x)
{
    public int X = x;
    public void Inc() => X += 10;
}
