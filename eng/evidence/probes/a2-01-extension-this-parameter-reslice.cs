Vec<int> x = [1, 2, 3, 4];
Vec<int> y = [40, 50];
ReadOnlySpan<int> r = x.AsReadOnlySpan().Skip(y.AsReadOnlySpan());
for (int i = 0; i < 1000; i++) x.Add(i);
WriteLine(r[0]);

public static class SpanX
{
    [return: LifetimeOf("other")]
    public static ReadOnlySpan<int> Skip(this ReadOnlySpan<int> s, ReadOnlySpan<int> other)
    {
        s = s[1..];
        return s;
    }
}
