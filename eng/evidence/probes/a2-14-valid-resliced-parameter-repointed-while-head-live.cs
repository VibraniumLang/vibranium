Vec<int> x = [1, 2, 3];
Vec<int> y = [4, 5];
WriteLine(F(x.AsSpan(), y.AsSpan()));
WriteLine(x[1]);

static int F(Span<int> s, Span<int> b)
{
    s = s[1..];
    Span<int> head = s[..1];
    s = b;
    int k = s[0];
    head[0] = k;
    return k;
}
