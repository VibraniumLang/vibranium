WriteLine(O.F(unchecked((2147483647 + 1) / 2147483647)));
public static class O
{
    public static long F(byte x) => x + 1000;
    public static long F(long x) => x;
}
