WriteLine(K.Make().V);
WriteLine(K.Get(new Box()) + new H().Q().X + Q.Sum([1, 2]));
static class K { public static Box Make() => new Box(); public static int Get(Box b) => b.V; }
sealed class Box { public int V = 1; }
struct H { public Pt P; public Pt Q() => P; }
struct Pt { public int X; }
public static class Q { internal static Box B() => new Box(); static Pt Z() => new Pt(); public static int Sum(ReadOnlySpan<int> s) => s.Length + B().V + Z().X; }
