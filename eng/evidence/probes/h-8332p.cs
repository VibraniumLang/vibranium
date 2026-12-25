var p = new P();
F(in p);
static void F(in P p) { p.X = 1; }
struct P { public int X; }
