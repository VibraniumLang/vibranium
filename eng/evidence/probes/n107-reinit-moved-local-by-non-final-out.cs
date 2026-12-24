Vec<int> v = [1];
var w = Move(v);
F(out v, 2);
WriteLine(v.Count + w.Count);
static void F(out Vec<int> x, int k) { x = [k]; }
