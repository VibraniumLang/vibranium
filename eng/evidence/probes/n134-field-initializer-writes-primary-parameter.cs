var c = new C(1);
WriteLine(c.A);
WriteLine(c.B);
public sealed class C(int x) { public int A = (x = 10); public int B => x; }
