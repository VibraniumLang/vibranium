WriteLine(new C().F());
public sealed class C
{
    private int x = 5;
    public int F()
    {
        int a = x;
        {
            int x = 2;
            a += x;
        }
        return a;
    }
}
