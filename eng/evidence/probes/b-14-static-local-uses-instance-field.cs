WriteLine(new C().Get());
public sealed class C
{
    private int v = 4;
    public int Get()
    {
        return Inner() + v;
        static int Inner() => v;
    }
}
