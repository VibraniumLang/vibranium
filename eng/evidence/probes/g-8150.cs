int x = 1;
WriteLine(F(ref x));
static ref int F(ref int x) { return x; }
