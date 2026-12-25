int x;
bool b = false;
if (b && F(out x)) WriteLine(1);
WriteLine(x);
static bool F(out int x) { x = 1; return true; }
