var v = new P();
v.Bump();
WriteLine(v.X);
struct P { int _x; public int X { get => _x; [Mut] set => _x = value; } [Mut] public void Bump() { X = X + 3; } }
