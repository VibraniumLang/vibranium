Vec<byte> v = [32, 32, 65, 66];
var t = new Trimmer();
ReadOnlySpan<byte> r = t.Trim(v.AsReadOnlySpan());
WriteLine(r.Length);
for (int i = 0; i < 4000; i++) v.Add(90);
WriteLine((int)r[0]);
WriteLine(t.Calls);

public sealed class Trimmer
{
    public int Calls = 0;
    [Mut]
    public ReadOnlySpan<byte> Trim(ReadOnlySpan<byte> s)
    {
        Calls += 1;
        do { s = s[1..]; } while (s.Length > 0 && s[0] == 32);
        return s;
    }
}
