var a = new A();
a.P.X = 1;
WriteLine(a.P.X);
struct Q { public int X; }
sealed class A { Q q = new Q(); public Q P => q; }
