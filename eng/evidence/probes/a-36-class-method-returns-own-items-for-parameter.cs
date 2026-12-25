Vec<int> x = [9];
var b = new Bag([1, 2, 3]);
ReadOnlySpan<int> s = b.Pick(x.AsReadOnlySpan());
b.Grow();
WriteLine(s[0]);

public sealed class Bag(Vec<int> items)
{
    public Vec<int> Items = items;
    [return: LifetimeOf("p")]
    public ReadOnlySpan<int> Pick(ReadOnlySpan<int> p)
    {
        ReadOnlySpan<int> mine = Items.AsReadOnlySpan();
        mine = mine[1..];
        return mine;
    }
    [Mut] public void Grow() { for (int i = 0; i < 1000; i++) Items.Add(i); }
}
