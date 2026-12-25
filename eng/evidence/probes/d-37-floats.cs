double r = 2.5, area = 3.141592653589793 * r * r;
WriteLine((int)(area * 1000));
WriteLine((byte)(area * 100)); WriteLine((int)(0.0 / Zero())); WriteLine((long)1e30); WriteLine((int)-1e30); WriteLine((uint)-3.7);
float f = 0.1f + 0.2f; WriteLine(f == 0.3f); WriteLine(0.1 + 0.2 == 0.3); WriteLine(7.5 % 2.0 == 1.5);
double x = 2; for (int i = 0; i < 6; i++) x = (x + 2 / x) / 2;
WriteLine((long)(x * 1_000_000_000_000));
static double Zero() => 0;
