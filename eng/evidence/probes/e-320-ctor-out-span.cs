Span<int> s;
var p = new P(out s);
p = new P(out var t);
s[0] = 5;
WriteLine(s[0] + t[0]);
sealed class P
{
    public Vec<int> Items = [1, 2];
    public P(out Span<int> s) { s = Items.AsSpan(); }
}
