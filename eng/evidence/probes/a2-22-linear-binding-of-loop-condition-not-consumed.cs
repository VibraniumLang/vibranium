int i = 0;
while (Open(i) is Some<Lease>(var l) && i < 2)
{
    using var u = Move(l);
    WriteLine(u.Id);
    i++;
}
WriteLine(i);

static Option<Lease> Open(int i)
{
    if (i > 4) return None;
    return Some(new Lease(i));
}

public sealed class Lease(int id) : IDisposable
{
    public int Id = id;
    public void Dispose() => WriteLine(-Id);
}
