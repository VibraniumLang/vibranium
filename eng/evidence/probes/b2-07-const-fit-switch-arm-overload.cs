int k = One();
WriteLine(O.F(k switch { 1 => (1 << 31) >> 31, _ => 0 }));
static int One() => 1;
public static class O
{
    public static long F(byte x) => x + 1000;
    public static long F(long x) => x;
}
