Vec<int> v = [1];
WriteLine(1);
var p = new P();
F(ref p[0]);
static void F(ref int x) { }
struct P { public int this[int i] => 1; }
