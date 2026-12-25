var v = new P();
v.Item = 3;
WriteLine(v[0]);
struct P { int _x; public int this[int i] { get => _x; [Mut] set => _x = value; } }
