int x = 2;
x += Inc(ref x);
WriteLine(x);

static int Inc(ref int n) { n += 1; return n; }
