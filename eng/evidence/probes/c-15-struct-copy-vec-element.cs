Vec<P> v = [new P(1), new P(2), new P(3)];
var e = v[0];
e.X = 9;
WriteLine(v[0].X);
ref var r = ref v[1];
r.X = 7;
WriteLine(v[1].X);
v[2].Inc();
WriteLine(v[2].X);
var s = new P(4);
v.Push(s);
s.X = 40;
WriteLine(v[3].X);
var last = v[^1];
last.Inc();
WriteLine(v[^1].X);
Span<P> span = v.AsSpan();
span[0].Inc();
var c0 = span[0];
c0.Inc();
WriteLine(span[0].X);
WriteLine(v[0].X);

public struct P(int x)
{
    public int X = x;
    public void Inc() => X += 100;
}
