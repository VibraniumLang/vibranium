Vec<int> x = [1, 2, 3, 4];
Vec<int> y = [40, 50];
ref int r = ref At(x.AsSpan(), y.AsSpan());
for (int i = 0; i < 1000; i++) x.Add(i);
r = 5;
WriteLine(r);

static ref int First(Span<int> s) => ref s[0];

[return: LifetimeOf("b")]
static ref int At(Span<int> a, Span<int> b)
{
    a = a[1..];
    return ref First(a);
}
