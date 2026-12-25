ReadOnlySpan<int> s = default;
for (int i = 1; i < 4; i++)
{
    WriteLine(s.Length > 0 ? s[0] : -1);
    using var l = new Lease([i * 10, i]);
    s = l.Items.AsReadOnlySpan();
}

public sealed class Lease(Vec<int> items) : IDisposable
{
    public Vec<int> Items = items;
    public void Dispose() => WriteLine(Items.Count);
}
