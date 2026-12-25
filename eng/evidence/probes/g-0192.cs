var a = new A();
F(ref a.X);
static void F(ref int x) { }
sealed class A { public readonly int X = 1; }
