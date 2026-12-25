Vec<int> x = [1, 2, 3];
Vec<int> y = [40, 50];
ReadOnlySpan<int> r = Pick(x.AsReadOnlySpan(), y.AsReadOnlySpan());
WriteLine(r[0]);

[return: LifetimeOf("b")]
static ReadOnlySpan<int> Pick(ReadOnlySpan<int> a, ReadOnlySpan<int> b)
{
    var t = a[1..];
    return t;
}
