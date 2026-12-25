F(true, out int x);
WriteLine(x);
static void F(bool b, out int x) { if (b) return; x = 1; }
