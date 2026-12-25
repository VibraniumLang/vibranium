Vec<int> x = [1, 2, 3];
Vec<int> y = [40, 50];
ReadOnlySpan<int> r = Pick(x.AsReadOnlySpan(), y.AsReadOnlySpan());
for (int i = 0; i < 1000; i++) x.Add(i);
WriteLine(r[0]);

static ReadOnlySpan<int> Same(ReadOnlySpan<int> s) => s;

[return: LifetimeOf("b")]
static ReadOnlySpan<int> Pick(ReadOnlySpan<int> a, ReadOnlySpan<int> b)
{
    a = Same(a);
    return a;
}
