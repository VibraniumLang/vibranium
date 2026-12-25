var v = new P();
v.X = v.X + 3;
v.X += 4;
WriteLine(v.X);
struct P { int _x; public int X { get => _x; [Mut] set => _x = value; } }
