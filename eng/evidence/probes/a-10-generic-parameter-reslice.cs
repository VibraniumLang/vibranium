Vec<int> x = [1, 2, 3];
Vec<int> y = [40, 50];
ReadOnlySpan<int> r = Pick<int>(x.AsReadOnlySpan(), y.AsReadOnlySpan());
for (int i = 0; i < 1000; i++) x.Add(i);
WriteLine(r[0]);

[return: LifetimeOf("b")]
static ReadOnlySpan<T> Pick<T>(ReadOnlySpan<T> a, ReadOnlySpan<T> b) where T : unmanaged
{
    a = a.Slice(1);
    return a;
}
