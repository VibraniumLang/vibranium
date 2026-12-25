Vec<int> v = [11, 22, 33];
var cut = new Cutter(1);
ReadOnlySpan<int> r = cut.Skip(v.AsReadOnlySpan());
WriteLine(r[0]);
for (int i = 0; i < 1000; i++) v.Add(i);
WriteLine(r[0]);
WriteLine(r[1]);

public sealed class Cutter(int n)
{
    public int N = n;
    public ReadOnlySpan<int> Skip(ReadOnlySpan<int> s)
    {
        s = s[N..];
        return s;
    }
}
