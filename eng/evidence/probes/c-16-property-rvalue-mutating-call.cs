var h = new Holder(new P(1));
h.Prop.Inc();
WriteLine(h.Prop.X);
WriteLine(Make().Get());
var p = Make();
p.Inc();
WriteLine(p.X);
var h2 = new AutoHolder(new P(2));
h2.Auto.Inc();
WriteLine(h2.Auto.X);

static P Make() => new P(5);

public struct P(int x)
{
    public int X = x;
    public void Inc() => X += 10;
    public int Get()
    {
        Inc();
        return X;
    }
}
public sealed class Holder(P p)
{
    private P _p = p;
    public P Prop => _p;
}
public sealed class AutoHolder(P p)
{
    public P Auto { get; } = p;
}
