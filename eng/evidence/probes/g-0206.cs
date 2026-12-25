var p = new P();
F(ref p.X);
static void F(ref int x) { }
struct P { public int X { get; set; } }
