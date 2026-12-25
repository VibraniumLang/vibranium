O.I.Run();
public static class O
{
    public static string F(int x) => "outer";
    public static class I
    {
        public static string F(long x) => "inner";
        public static void Run() => WriteLine(F(1));
    }
}
