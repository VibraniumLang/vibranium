using (var outer = new R(0))
{
    for (int i = 1; i <= 4; i++)
    {
        using var a = new R(i * 10);
        if (i == 2) continue;
        using var b = new R(i * 10 + 1);
        if (i == 3) break;
        WriteLine(i);
    }
    WriteLine(Early(true));
    WriteLine(Early(false));
    WriteLine(Nested(3));
}
WriteLine(-1);

static int Early(bool stop)
{
    using var a = new R(100);
    if (stop)
    {
        using var b = new R(101);
        return a.Id + b.Id;
    }
    using var c = new R(102);
    return c.Id;
}

static int Nested(int n)
{
    int total = 0;
    while (true)
    {
        using var w = new R(200 + n);
        n--;
        if (n == 0) return total;
        total += w.Id;
    }
}

public sealed class R(int id) : IDisposable
{
    public readonly int Id = id;
    public void Dispose() => WriteLine(-Id - 1000);
}
