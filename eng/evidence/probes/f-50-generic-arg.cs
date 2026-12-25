WriteLine(K.Size<A.N>());
static class A { private struct N { public int V; } }
static class K { public static int Size<T>() where T : unmanaged => 1; }
