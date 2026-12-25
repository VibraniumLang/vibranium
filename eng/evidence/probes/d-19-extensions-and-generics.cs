WriteLine(4.Squared()); WriteLine(Pick(true, 1, 2)); WriteLine(new Pair<int, bool>(3, true).First);
var st = new Stack<int>(2);
st.Push(1); st.Push(2); st.Push(3);
for (;;) { if (st.Pop().IsNone(out var top)) break; WriteLine(top); }
Vec<int> xs = [3, 1, 2];
WriteLine(xs.Largest());
static T Pick<T>(bool a, T x, T y) where T : unmanaged => a ? x : y;
static class Ext
{
    public static int Squared(this int x) => x * x;
    public static int Largest(this in Vec<int> v) { int m = v[0]; foreach (var x in v) if (x > m) m = x; return m; }
}
readonly struct Pair<A, B>(A a, B b) where A : unmanaged where B : unmanaged { public readonly A First = a; public readonly B Second = b; }
class Stack<T>(int cap) where T : unmanaged
{
    private Vec<T> _items = new Vec<T>(cap);
    [Mut] public void Push(T x) => _items.Add(x);
    [Mut] public Option<T> Pop() => _items.Pop();
}
