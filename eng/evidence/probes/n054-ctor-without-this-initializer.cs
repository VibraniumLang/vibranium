var c = new C(1);
WriteLine(c.X);
public sealed class C(int x) { public int X = x; public C() { X = 1; } }
