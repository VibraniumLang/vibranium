var h = new Holder(new Counter(1));
h.N.Bump();
WriteLine(h.N.V);

public sealed class Holder(Counter n) { public readonly Counter N = n; }
public sealed class Counter(int v)
{
    public int V = v;
    [Mut] public void Bump() { V += 1; }
}
