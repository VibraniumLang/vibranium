Vec<Q> v = [new Q()];
foreach (var q in v) F(ref q.X);
static void F(ref int x) { x = 1; }
struct Q { public int X; }
