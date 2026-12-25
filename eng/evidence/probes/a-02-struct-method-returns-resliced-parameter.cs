var cut = new Cutter(1);
ReadOnlySpan<int> r = default;
{
    Vec<int> v = [11, 22, 33];
    r = cut.Skip(v.AsReadOnlySpan());
}
Vec<int> w = [7, 8, 9];
WriteLine(r[0]);
WriteLine(r[1]);
WriteLine(w[0]);

public readonly struct Cutter(int n)
{
    public readonly int N = n;
    public ReadOnlySpan<int> Skip(ReadOnlySpan<int> s)
    {
        s = s[N..];
        return s;
    }
}
