Vec<int> v = [1, 2, 3];
Span<int> g = v.AsSpan();
ReadOnlySpan<int> keep = g;
int s = Pair(g, ref g[0]);
WriteLine(s + keep[0]);
static int Pair(Span<int> a, ref int b) { b += 1; return a[0] * 10 + b; }
