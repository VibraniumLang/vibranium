var p = new P();
WriteLine(p.X);
struct P { int v; public int X { set { v = value; } } }
