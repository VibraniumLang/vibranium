int k = One();
int x;
int r = k switch { 1 => x = 10, _ => x = 20 };
WriteLine(x + r);
int y;
int q = k > 0 ? (y = 3) : (y = 4);
WriteLine(y + q);
static int One() => 1;
