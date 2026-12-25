var v = new P();
v.X = 3;
v.X += 4;
v.X++;
v[1] = v.X * 2;
S.Y = v[1];
S.Y -= 1;
WriteLine(v.X + S.Y + S.Z + v.W);
Vec<int> l = [1, 2, 3];
WriteLine(l.Count + v.get_Q());
var c = new C();
c.N = 5;
c.R = c.N + 1;
WriteLine(c.N + c.R + c.Sum);
struct P { int _x; int _y; public int X { get => _x; [Mut] set => _x = value; } public int this[int i] { get => _y + i; [Mut] set => _y = value; } public int W => X + 1; public int get_Q() => 9; }
static class S { static int s; public static int Y { get => s; set => s = value; } public static int Z => Y * 2; }
sealed class C { public int N { get; set; } int r; public int R { get { return r; } [Mut] set { r = value; } } public int Sum => N + R; }
