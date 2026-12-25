for (int k = 0; k < 3; k++)
{
    WriteLine(Pick(k));
}
Vec<int> v = [1, 2, 3, 4];
WriteLine(Find(v, 3));
WriteLine(Find(v, 9));

static int Pick(int k)
{
    switch (k)
    {
        case 0:
        {
            using var a = new R(10);
            return a.Id;
        }
        case 1:
        {
            using var b = new R(11);
            if (b.Id > 0) break;
            return -2;
        }
        default:
        {
            using var c = new R(12);
            WriteLine(c.Id);
            break;
        }
    }
    return -1;
}

static int Find(in Vec<int> v, int x)
{
    using var guard = new R(50);
    foreach (var e in v)
    {
        using var step = new R(60 + e);
        if (e == x) return e;
    }
    return 0;
}

public sealed class R(int id) : IDisposable
{
    public readonly int Id = id;
    public void Dispose() => WriteLine(-Id);
}
