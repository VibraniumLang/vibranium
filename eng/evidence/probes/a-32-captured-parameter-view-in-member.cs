var b = new Bag([1, 2, 3]);
WriteLine(b.Run());

public sealed class Bag(Vec<int> items)
{
    [Mut]
    public int Run()
    {
        ReadOnlySpan<int> s = items.AsReadOnlySpan();
        for (int i = 0; i < 1000; i++) items.Add(i);
        return s[0];
    }
}
