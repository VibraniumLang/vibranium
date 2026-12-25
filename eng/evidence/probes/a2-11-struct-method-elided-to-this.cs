var cut = new Cutter(1);
Vec<int> v = [11, 22, 33];
ReadOnlySpan<int> r = cut.Skip(v.AsReadOnlySpan());
for (int i = 0; i < 1000; i++) v.Add(i);
WriteLine(r[0]);

public readonly struct Cutter(int n)
{
    public readonly int N = n;
    public ReadOnlySpan<int> Skip(ReadOnlySpan<int> s)
    {
        s = s[N..];
        return s;
    }
}
