byte b = 1;
WriteLine(F(ref b));
static int F(ref int x) => x;
