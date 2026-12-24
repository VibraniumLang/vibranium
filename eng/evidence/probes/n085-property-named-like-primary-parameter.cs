var c = new C(5);
WriteLine(c.V);
WriteLine(c.Read());
public sealed class C(int k) { public int V = k; public int k => 99; public int Read() => k; }
