P p;
p.X = 1;
WriteLine(F(p));
struct P { public int X; public int Y; }
static int F(P p) => p.X;
