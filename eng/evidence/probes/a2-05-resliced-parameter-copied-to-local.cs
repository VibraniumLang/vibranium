Vec<int> x = [1, 2, 3, 4];
Vec<int> y = [40, 50];
ReadOnlySpan<int> r = Pick(x.AsReadOnlySpan(), y.AsReadOnlySpan(), x.Count);
for (int i = 0; i < 1000; i++) x.Add(i);
WriteLine(r[0]);

[return: LifetimeOf("b")]
static ReadOnlySpan<int> Pick(ReadOnlySpan<int> a, ReadOnlySpan<int> b, int k)
{
    a = a[1..];
    ReadOnlySpan<int> t = a;
    t = t[..2];
    return t;
}
