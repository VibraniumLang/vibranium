WriteLine(K.Make().V);
public static class K { public static Box Make() => new Box(); }
sealed class Box { public int V = 1; }
