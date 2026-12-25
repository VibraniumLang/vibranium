int x;
if (true || F(out x)) WriteLine(x);
static bool F(out int x) { x = 1; return true; }
