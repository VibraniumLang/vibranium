var c = new C();
WriteLine(c.B);
WriteLine(c.D);
public sealed class C
{
    public bool B = F(1, false) && F(2, true);
    public bool D = F(3, true) || F(4, false);
    static bool F(int k, bool v) { WriteLine(k); return v; }
}
