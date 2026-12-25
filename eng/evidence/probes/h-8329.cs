int y = 1;
F(in y);
static void F(in int x) { G(ref x); }
static void G(ref int x) { }
