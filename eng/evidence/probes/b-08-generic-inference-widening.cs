WriteLine(P.Pick(1, 3000000000L));
WriteLine(P.Pick(3000000000L, 1));
WriteLine(P.Pick((byte)200, (short)-5));
public static class P
{
    public static T Pick<T>(T a, T b) => b;
}
