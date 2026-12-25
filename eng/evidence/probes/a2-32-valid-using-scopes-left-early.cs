for (int i = 1; i < 6; i++)
{
    using var a = new Lease(i);
    if (i == 2) continue;
    using (var b = new Lease(i * 10))
    {
        if (i == 3) continue;
        if (i == 5) break;
        WriteLine(i * 100);
    }
    if (i == 4)
    {
        using var c = new Lease(44);
        WriteLine(Early(i));
    }
}

static int Early(int i)
{
    using var a = new Lease(1000);
    while (true)
    {
        using var b = new Lease(1001);
        if (i > 3) return i;
    }
}

public sealed class Lease(int id) : IDisposable
{
    public int Id = id;
    public void Dispose() => WriteLine(-Id);
}
