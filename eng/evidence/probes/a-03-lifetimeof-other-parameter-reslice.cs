Vec<int> x = [1, 2, 3];
Vec<int> y = [40, 50];
ReadOnlySpan<int> r = Pick(x.AsReadOnlySpan(), y.AsReadOnlySpan());
for (int i = 0; i < 1000; i++) x.Add(i);
WriteLine(r[0]);
WriteLine(r[1]);

[return: LifetimeOf("b")]
static ReadOnlySpan<int> Pick(ReadOnlySpan<int> a, ReadOnlySpan<int> b)
{
    if (b.Length > 5) return b;
    a = a[1..];
    return a;
}
