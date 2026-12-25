WriteLine(A.Run());
static class A { private struct N { public int V; } public static int Run() => K.Size<N>() + K.Size<A.N>() + new Vec<N>().Count; }
static class K { public static int Size<T>() where T : unmanaged => 1; }
