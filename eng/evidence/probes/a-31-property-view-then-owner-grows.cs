var b = new Bag([1, 2, 3]);
ReadOnlySpan<int> s = b.View;
b.Grow();
WriteLine(s[0]);

public sealed class Bag(Vec<int> items)
{
    public Vec<int> Items = items;
    public ReadOnlySpan<int> View => Items.AsReadOnlySpan();
    [Mut] public void Grow() { for (int i = 0; i < 1000; i++) Items.Add(i); }
}
