WriteLine(O.F(-(2147483648)));
WriteLine(O.F(-2147483648));
public static class O
{
    public static string F(int x) => "int";
    public static string F(long x) => "long";
}
