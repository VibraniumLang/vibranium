WriteLine(K.Run());
public static class K { private struct N { public int V; } private static N Make() => new N { V = 3 }; private static Vec<N> All() => [Make()]; public static int Run() => Make().V + All().Count; }
