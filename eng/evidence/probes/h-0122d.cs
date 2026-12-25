var p = new P();
WriteLine(p.X);
sealed class P { public int X = 1; private P() { } }
