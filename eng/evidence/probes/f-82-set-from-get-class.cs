var v = new P();
v.X = v.X + 3;
v.X += 4;
WriteLine(v.X);
sealed class P { int _x; public int X { get => _x; set => _x = value; } }
