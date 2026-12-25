WriteLine(A.Run());
static class A
{
    private static class N
    {
        public const int K = 7;
        public static int F() => K;
        public sealed class Box { public int V = 1; }
    }
    private enum E { X, Y }
    public static class M { public static int G() => N.F() + A.N.K + (int)E.Y; }
    public static int Run() { A.N.Box b = new A.N.Box(); return M.G() + b.V; }
}
