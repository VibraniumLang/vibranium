var b = new Bag([1, 2, 3]);
ReadOnlySpan<int> s = b.View();
b.Grow();
WriteLine(s[0]);

public struct Bag(Vec<int> items)
{
    public readonly ReadOnlySpan<int> View() => items.AsReadOnlySpan();
    public void Grow() { for (int i = 0; i < 1000; i++) items.Add(i); }
}
