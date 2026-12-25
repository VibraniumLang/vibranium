int x = 2;
x += Next(3);
WriteLine(x);
Vec<int> v = [10, 20, 30];
int i = 0;
v[i++] += i;
WriteLine(v[0]);
v[Log(1)] -= Log(2);
WriteLine(v[1]);
var h = new Cell(5);
h.V += h.V * Next(2);
WriteLine(h.V);
int a = 1;
int b = 2;
a = b = a + b;
WriteLine(a * 10 + b);
v[v[0] - 11 + 1] = v[2] = 4;
WriteLine(v[1] + v[2]);

static int Next(int n) => n + 1;
static int Log(int v) { WriteLine(-v); return v; }

public sealed class Cell(int v) { public int V = v; }
