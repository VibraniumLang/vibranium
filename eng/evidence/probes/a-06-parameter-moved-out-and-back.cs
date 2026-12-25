Vec<int> x = [1, 2, 3];
Vec<int> y = [40, 50];
Span<int> r = Pick(x.AsSpan(), y.AsSpan());
for (int i = 0; i < 1000; i++) x.Add(i);
WriteLine(r[0]);

[return: LifetimeOf("b")]
static Span<int> Pick(Span<int> a, Span<int> b)
{
    Span<int> t = a;
    a = t[1..];
    return a;
}
