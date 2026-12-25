var c = new C(new Color());
WriteLine(c.Get());
public sealed class Color { public static int M(int x) => 1; public int M(long y) => 2; }
public sealed class C(Color Color) { public int Get() => Color.M(1); }
