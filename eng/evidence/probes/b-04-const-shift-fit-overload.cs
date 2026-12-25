WriteLine(O.F((1 << 31) >> 31));
public static class O
{
    public static long F(byte x) => x + 1000;
    public static long F(long x) => x;
}
