Option<P> o = Some(new P(1));
switch (o)
{
    case Some<P>(var p):
        p.Bump();
        WriteLine(p.X);
        break;
    case NoneType:
        WriteLine(-1);
        break;
}
WriteLine(o.Unwrap().X);
int seen = o switch
{
    Some<P>(var q) => Twice(q),
    NoneType => 0,
};
WriteLine(seen);
WriteLine(o.Unwrap().X);

static int Twice(P q)
{
    q.Bump();
    q.Bump();
    return q.X;
}

public struct P(int x)
{
    public int X = x;
    public void Bump() => X += 10;
}
