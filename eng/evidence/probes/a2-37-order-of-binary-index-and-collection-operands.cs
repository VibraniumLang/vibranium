int x = 3;
WriteLine(x + Inc(ref x));
WriteLine(x * (x = 2) + x);
WriteLine(-x - Inc(ref x));
WriteLine(x == Inc(ref x) ? 1 : 0);
Vec<int> v = [10, 20, 30];
int i = 0;
WriteLine(v[i++] + v[i++] * v[i]);
v[i--] = 22;
WriteLine(v[2] + i);
v[i] = Inc(ref i);
WriteLine(v[1]);
Vec<int> c = [x, x = 9, x, Inc(ref x), x];
foreach (var e in c) WriteLine(e);
ReadOnlySpan<int> s = c.AsReadOnlySpan();
WriteLine(s[Log(1)..Log(4)].Length);
WriteLine(s.Slice(Log(2), Log(3)).Length);
WriteLine(s[^Log(1)] + s[Log(0)]);
bool b = Log(1) > Log(2) || Log(3) == 3 && Log(4) > 9;
WriteLine(b);

static int Inc(ref int n) { n += 1; return n; }
static int Log(int v) { WriteLine(-v); return v; }
