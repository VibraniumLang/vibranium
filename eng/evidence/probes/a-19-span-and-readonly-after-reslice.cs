Vec<int> x = [1, 2, 3, 4];
WriteLine(F(x.AsSpan()));

static int F(Span<int> a)
{
    a = a[1..];
    return Sum(a, a);
}

static int Sum(Span<int> p, ReadOnlySpan<int> q)
{
    int s = 0;
    for (int i = 0; i < p.Length; i++)
    {
        int before = q[i];
        p[i] = 5;
        s += before + q[i];
    }
    return s;
}
