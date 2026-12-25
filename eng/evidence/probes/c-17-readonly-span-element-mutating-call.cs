Vec<P> v = [new P(1), new P(2)];
ReadOnlySpan<P> r = v.AsReadOnlySpan();
r[0].Inc();
WriteLine(r[0].X);
WriteLine(v[0].X);

public struct P(int x)
{
    public int X = x;
    public void Inc() => X += 10;
}
