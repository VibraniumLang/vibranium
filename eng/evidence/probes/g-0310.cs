WriteLine(F<int>());
WriteLine(F<P>());
static int F<T>() where T : new() => 1;
sealed class P(int x) { public int X = x; }
