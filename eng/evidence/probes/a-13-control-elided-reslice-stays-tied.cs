Vec<int> x = [1, 2, 3];
ReadOnlySpan<int> r = Rest(x.AsReadOnlySpan());
x.Add(4);
WriteLine(r[0]);

static ReadOnlySpan<int> Rest(ReadOnlySpan<int> a)
{
    a = a[1..];
    return a;
}
