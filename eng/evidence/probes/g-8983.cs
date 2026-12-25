var p = new P(2);
WriteLine(p.Y);
struct P(int x) { public int X = x; public int Y = 1; public P() { X = 1; } }
