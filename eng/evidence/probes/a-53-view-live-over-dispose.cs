var l = new Lease([1, 2, 3]);
ReadOnlySpan<int> s = l.Items.AsReadOnlySpan();
l.Dispose();
Vec<int> noise = [77, 78, 79];
WriteLine(s[0]);
WriteLine(noise[0]);

public sealed class Lease(Vec<int> items) : IDisposable
{
    public Vec<int> Items = items;
    public void Dispose() => WriteLine(Items.Count);
}
