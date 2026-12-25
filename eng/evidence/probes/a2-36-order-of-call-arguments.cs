int x = 1;
WriteLine(Three(x, Inc(ref x), x));
WriteLine(Three(x++, x, ++x));
WriteLine(Three(x, x = 7, x));
WriteLine(Three((int)(long)x, Inc(ref x), x + x));
WriteLine(Three(a: Log(4), b: Log(5), c: Log(6)));
WriteLine(Wide(x, Inc(ref x)));
WriteLine(Wide(x + 0, Inc(ref x)));
WriteLine(new P(x, x = 2, x).Sum());
WriteLine(Pass(x > 1 ? x : 0, x = 5, x > 4 ? x : 0));

static int Three(int a, int b, int c) => a * 100 + b * 10 + c;
static int Pass(int a, int b, int c) => a * 100 + b * 10 + c;
static int Wide(in long a, int b) => (int)a * 100 + b;
static int Inc(ref int n) { n += 1; return n; }
static int Log(int v) { WriteLine(-v); return v; }

public readonly struct P(int a, int b, int c)
{
    public readonly int A = a;
    public readonly int B = b;
    public readonly int C = c;
    public int Sum() => A * 100 + B * 10 + C;
}
