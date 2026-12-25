Vec<byte> x = [65, 66, 67];
Vec<byte> y = [97, 98, 99];
Vec<byte> none = [];
ReadOnlySpan<byte> r = Pick(x.AsReadOnlySpan(), y.AsReadOnlySpan());
ReadOnlySpan<byte> q = Pick(x.AsReadOnlySpan(), none.AsReadOnlySpan());
ReadOnlySpan<byte> e = Empty(x.AsReadOnlySpan(), y.AsReadOnlySpan());
x.Add(68);
WriteLine(r);
WriteLine(q);
WriteLine(e.Length);
WriteLine(x.Count);

[return: LifetimeOf("b")]
static ReadOnlySpan<byte> Pick(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b)
{
    a = a[1..];
    if (b.IsEmpty)
    {
        a = "none"u8;
        return a;
    }
    a = b;
    a = a[1..];
    return a;
}

[return: LifetimeOf("b")]
static ReadOnlySpan<byte> Empty(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b)
{
    a = default;
    return a;
}
