var c = new C();
WriteLine(c.F());
WriteLine(c.G());
public sealed class C
{
    private int x = 5;
    public int G() => x;
    public int F()
    {
        int y = 0;
        {
            y = x;
        }
        int x = 2;
        return x + y;
    }
}
