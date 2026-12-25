var c = new C();
WriteLine(c.S());
WriteLine(c.V);
public sealed class C
{
    public int V = 1;
    public static int S() => 4;
}
