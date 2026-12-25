var b1 = new Box<StringBuf>(Text(3));
var b2 = new Box<Vec<int>>(Nums(5));
var b3 = new Box<Node>(new Node(4));
WriteLine(b1.Value.Length + b2.Value.Count + b3.Value.V);
b1 = new Box<StringBuf>(Text(6));
WriteLine(b1.Value.Length);
var w = Wrap(Text(2));
WriteLine(w.IsSome);
var pass = Pass(Nums(7));
WriteLine(pass.Count);
var both = new Duo<StringBuf, Vec<int>>(Text(1), Nums(2));
WriteLine(both.A.Length * 10 + both.B.Count);
var moved = Keep(both);
WriteLine(moved);
Result<StringBuf, int> res = MakeRes(true);
WriteLine(res.IsOk);
res = MakeRes(false);
WriteLine(res.IsOk);
WriteLine(CountAll(Nums(3), Nums(4)));

static StringBuf Text(int n)
{
    var s = new StringBuf(n);
    for (int i = 0; i < n; i++) s += "t";
    return s;
}
static Vec<int> Nums(int n)
{
    var v = new Vec<int>(n);
    for (int i = 0; i < n; i++) v.Push(i);
    return v;
}
static Option<T> Wrap<T>(T x) => Some(x);
static T Pass<T>(T x) => x;
static int Keep<A, B>(Duo<A, B> d) => 1;
static Result<StringBuf, int> MakeRes(bool ok) => ok ? Ok(Text(4)) : Err(3);
static int CountAll<T>(Vec<T> a, Vec<T> b) where T : unmanaged => a.Count + b.Count;

public sealed class Box<T>(T value)
{
    public T Value = value;
}
public struct Duo<A, B>(A a, B b)
{
    public A A = a;
    public B B = b;
}
public sealed class Node(int v)
{
    public int V = v;
    public Vec<long> Data = new Vec<long>(4);
}
