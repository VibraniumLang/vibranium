WriteLine(K.Run());
static class K
{
    private sealed class N { public Q M() => new Q(); internal Q P2 => new Q(); }
    private sealed class Q { public int V = 1; }
    public static int Run() => new N().M().V + new N().P2.V;
}
