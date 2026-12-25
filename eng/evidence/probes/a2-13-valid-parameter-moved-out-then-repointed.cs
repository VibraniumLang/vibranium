Vec<int> x = [1, 2, 3];
Vec<int> y = [4, 5];
WriteLine(F(x.AsSpan(), y.AsSpan()));

static int F(Span<int> a, Span<int> b)
{
    Span<int> t = Move(a);
    a = b;
    int n = a.Length;
    t[0] = 6;
    return t[0] * 10 + n;
}
