Vec<int> x = [1, 2, 3];
var h = new Holder([5, 6]);
ReadOnlySpan<int> r = h.Rest(x.AsReadOnlySpan());
for (int i = 0; i < 1000; i++) x.Add(i);
WriteLine(r[0]);
WriteLine(h.Items[0]);

public sealed class Holder(Vec<int> items)
{
    public Vec<int> Items = items;
    public ReadOnlySpan<int> Rest(ReadOnlySpan<int> s) => s = s[1..];
}
