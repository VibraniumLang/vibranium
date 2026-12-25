Vec<byte> v = [32, 32, 65, 66, 32];
Vec<byte> w = [67];
ReadOnlySpan<byte> r = Trim(v.AsReadOnlySpan(), w.AsReadOnlySpan());
w.Add(68);
WriteLine(r);
WriteLine(w.Count);
Vec<int> n = [1, 2, 3, 4];
Span<int> half = Upper(n.AsSpan());
half[0] = 30;
WriteLine(n[2]);

[return: LifetimeOf("s")]
static ReadOnlySpan<byte> Trim(ReadOnlySpan<byte> s, ReadOnlySpan<byte> unused)
{
    while (s.Length > 0 && s[0] == 32) s = s[1..];
    while (s.Length > 0 && s[^1] == 32) s = s[..^1];
    return s;
}

static Span<int> Upper(Span<int> s)
{
    int mid = s.Length / 2;
    s = s[mid..];
    return s;
}
