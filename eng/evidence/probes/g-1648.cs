var h = new H();
h.P.X = 2;
WriteLine(h.P.X);
struct Q { public int X; }
sealed class H { public readonly Q P = new Q(); }
