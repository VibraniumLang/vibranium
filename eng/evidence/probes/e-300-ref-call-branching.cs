var h = new Holder(new Counter(1));
bool big = h.N.V > 3;
Same(ref h).N.Add(big ? 10 : 5);
WriteLine(h.N.V);
static ref Holder Same(ref Holder x) => ref x;
public sealed class Holder(Counter n) { public readonly Counter N = n; }
public sealed class Counter(int v) { public int V = v; [Mut] public void Add(int d) { V += d; } }
