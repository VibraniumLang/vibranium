WriteLine(1);
struct P { public int X { set { } } }
static class K { public static int F(P p) => p.X; }
