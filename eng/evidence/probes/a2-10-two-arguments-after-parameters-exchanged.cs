Vec<int> x = [1, 2, 3];
Vec<int> y = [4, 5, 6];
WriteLine(F(x.AsSpan(), y.AsSpan()));

static int F(Span<int> a, Span<int> b)
{
    a = b;
    b = a;
    return Two(b, b);
}

static int Two(Span<int> p, Span<int> q)
{
    int s = 0;
    for (int i = 0; i < p.Length; i++)
    {
        p[i] = 5;
        q[i] = 7;
        s += p[i];
    }
    return s;
}
