Vec<int> x = [1, 2, 3];
Vec<int> y = [40, 50];
Span<int> r = Tail(x.AsSpan(), y.AsSpan());
for (int i = 0; i < 1000; i++) x.Add(i);
r[0] = 99;
WriteLine(r[0]);
WriteLine(x[1]);

[return: LifetimeOf("b")]
static Span<int> Tail(Span<int> a, Span<int> b)
{
    a = a[1..];
    return a;
}
