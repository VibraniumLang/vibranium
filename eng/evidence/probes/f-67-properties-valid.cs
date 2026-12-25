var v = new P(1);
v.X = 3;
v.X += 4;
v[1] = v.X * 2;
S.Y = v[1];
S.Y -= 1;
WriteLine(v.X + S.Y + S.Z + v.W);
Vec<int> l = [1, 2, 3];
WriteLine(l.Count + v.get_Q());
WriteLine(l[^1] + v[^1] + v[1]);
var c = new C(2);
c.R = c.Sum + 1;
WriteLine(c.R + c.Sum);
struct P(int s) { int _x = s; int _y = s; public int X { get => _x; [Mut] set => _x = value; } public int Length => 5; public int this[int i] { get => _y + i; [Mut] set => _y = value; } public int W => X + 1; public int get_Q() => 9; }
static class S { static int s = 0; public static int Y { get => s; set => s = value; } public static int Z => Y * 2; }
sealed class C(int a) { int r = a; public int R { get { return r; } [Mut] set { r = value; } } public int Sum => r + 1; }
