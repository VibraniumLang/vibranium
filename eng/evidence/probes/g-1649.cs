var h = new H();
F(ref h.P.X);
static void F(ref int x) { x = 1; }
struct Q { public int X; }
sealed class H { public readonly Q P = new Q(); }
