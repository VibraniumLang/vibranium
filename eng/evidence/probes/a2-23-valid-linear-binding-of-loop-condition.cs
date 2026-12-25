int i = 1;
while (Open(i) is Some<Lease>(var l))
{
    using var u = Move(l);
    i++;
    if (i == 3) continue;
    WriteLine(u.Id);
}
WriteLine(i);
do
{
    i--;
} while (Open(i) is Some<Lease>(var m) && Close(Move(m)) > 2);
WriteLine(i);

static int Close(Lease l)
{
    using var u = Move(l);
    return u.Id;
}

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
