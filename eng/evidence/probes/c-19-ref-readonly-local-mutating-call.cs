Vec<P> v = [new P(1)];
ref readonly var r = ref v[0];
r.Inc();
WriteLine(r.X);
WriteLine(v[0].X);

public struct P(int x)
{
    public int X = x;
    public void Inc() => X += 10;
}
