WriteLine(O.F(1));
WriteLine(O.F(1L));
public static class O
{
    public static string F<T>(T x) => "generic";
    public static string F(long x) => "long";
}
