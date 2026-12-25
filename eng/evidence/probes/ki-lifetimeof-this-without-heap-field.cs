var t = new Tag(1);
ReadOnlySpan<byte> k = t.Kind();
t.Bump();
WriteLine(k);
public struct Tag(int n)
{
    public int N = n;
    public void Bump() { N = N + 1; }
    [return: LifetimeOf("this")] public readonly ReadOnlySpan<byte> Kind() => "leaf"u8;
}
