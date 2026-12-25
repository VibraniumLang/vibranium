int x = 1;
WriteLine(Both(x, out x));
WriteLine(x);
Vec<int> v = [1, 2];
WriteLine(Both(v[1], out v[1]));
WriteLine(v[1]);

static int Both(int old, out int n) { n = old + 5; return old; }
