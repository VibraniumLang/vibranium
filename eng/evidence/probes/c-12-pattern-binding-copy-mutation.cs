Option<P> o = Some(new P(1, 2));
if (o is Some<P>(var p))
{
    p.X = 9;
    p.Bump();
    WriteLine(p.X);
    WriteLine(p.Y);
}
WriteLine(o.Unwrap().X);
WriteLine(o.Unwrap().Y);
Result<P, int> r = Ok(new P(3, 4));
if (!r.IsErr(out var ok, out _))
{
    ok.X = 30;
    WriteLine(ok.X);
}
WriteLine(r.Unwrap().X);

public struct P(int x, int y)
{
    public int X = x;
    public int Y = y;
    public void Bump() => Y += 100;
}
