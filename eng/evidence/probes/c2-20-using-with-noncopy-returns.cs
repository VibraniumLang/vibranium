var v = Collect(3);
WriteLine(v.Count);
var w = Collect(0);
WriteLine(w.Count);
WriteLine(Label(true).Length);
WriteLine(Label(false).Length);

static Vec<int> Collect(int n)
{
    using var r = new R(n);
    var acc = new Vec<int>(2);
    var scratch = new StringBuf(4);
    for (int i = 0; i < n; i++)
    {
        using var inner = new R(100 + i);
        acc.Push(inner.Id);
        scratch += "s";
        if (i == 1) return acc;
    }
    return acc;
}

static StringBuf Label(bool early)
{
    var a = new StringBuf(2);
    a += "aa";
    using var r = new R(7);
    var b = new StringBuf(2);
    b += "bbb";
    if (early) return a;
    return b;
}

public sealed class R(int id) : IDisposable
{
    public readonly int Id = id;
    public void Dispose() => WriteLine(-Id);
}
