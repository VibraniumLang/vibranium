var p = new P(1);
WriteLine(p.X);
sealed class P { public int X = 1; private P(int x) { } }
