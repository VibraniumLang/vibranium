int x = 1;
WriteLine(F(A(), ref x, B()));
WriteLine(x);
int y = 0;
WriteLine(G(y++, y++, y));
WriteLine(Sub(P(3), P(1)));
bool t = P(1) > 0 || P(2) > 0;
WriteLine(t);
bool u = P(0) > 0 && P(4) > 0;
WriteLine(u);
int cond = P(1) > 0 ? P(10) : P(20);
WriteLine(cond);

static int A()
{
    WriteLine("A");
    return 10;
}
static int B()
{
    WriteLine("B");
    return 20;
}
static int F(int a, ref int x, int b)
{
    x += a + b;
    return x;
}
static int G(int a, int b, int c) => a * 100 + b * 10 + c;
static int Sub(int a, int b) => a - b;
static int P(int v)
{
    WriteLine(v);
    return v;
}
