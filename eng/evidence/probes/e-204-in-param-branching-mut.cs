var h = new Holder();
F(in h, true);
static void F(in Holder o, bool big) => o.N.Add(big ? 10 : 5);
sealed class Holder { public readonly Counter N = new Counter(); }
sealed class Counter { public int V; [Mut] public void Add(int d) { V += d; } }
