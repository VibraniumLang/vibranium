WriteLine(O.F(-(0x80000000)));
WriteLine(O.F(-0x80000000));
WriteLine(O.F(-(2147483648L)));
public static class O
{
    public static string F(int x) => "int";
    public static string F(long x) => "long";
}
