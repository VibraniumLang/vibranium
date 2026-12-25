WriteLine(A.Run());
WriteLine(A.P.V + (int)A.E.X);
static class A
{
    private sealed class N { public int V = 4; private const int K = 2; public static int G() => K; }
    private enum H { Q = 5 }
    static class M { public static int T() => new N().V + (int)H.Q + N.G(); }
    public static class P { public const int V = 1; }
    internal enum E { X = 6 }
    public static int Run() => M.T() + new A.N().V;
}
