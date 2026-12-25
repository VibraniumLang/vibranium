WriteLine(K.Get(new Box()));
public static class K { public static int Get(Box b) => b.V; }
sealed class Box { public int V = 1; }
