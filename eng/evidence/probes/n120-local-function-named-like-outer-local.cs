int y = 1;
WriteLine(y + F());
static int F() { static int y() => 2; return y(); }
