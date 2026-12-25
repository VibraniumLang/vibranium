bool c = T();
WriteLine(O.F(c ? 1 : 2));
static bool T() => true;
public static class O
{
    public static string F(byte x) => "byte";
    public static string F(long x) => "long";
}
