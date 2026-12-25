Vec<int> x = [1, 2, 3];
WriteLine(F(x.AsSpan()));

static int F(Span<int> a)
{
    Span<int> t = a;
    a = t;
    return Two(a, a);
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
