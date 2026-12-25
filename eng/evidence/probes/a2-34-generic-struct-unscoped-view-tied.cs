using System.Diagnostics.CodeAnalysis;

var b = new Stack2<int>([1, 2, 3]);
ReadOnlySpan<int> s = b.View();
b.Push(4);
WriteLine(s[0]);

public struct Stack2<T>(Vec<T> items) where T : unmanaged
{
    public Vec<T> Items = items;
    [UnscopedRef] public readonly ReadOnlySpan<T> View() => Items.AsReadOnlySpan();
    public void Push(T x) { Items.Add(x); }
}
