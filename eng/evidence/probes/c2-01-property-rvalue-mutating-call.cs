var h = new Holder(new P(1));
h.Prop.Inc();
WriteLine(h.Prop.X);
WriteLine(h.Prop.Get());
WriteLine(h.Prop.X);
WriteLine(Make().Get());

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
    public P Prop
    {
        get { return _p; }
    }
}
