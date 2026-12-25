int i = 0;
do
{
    i++;
} while (Open(i) is Some<Lease>(var l) && Close(Move(l)) < 2);
WriteLine(i);
int k = 0;
while (Open(k) is Some<Lease>(var m) && k < 2)
{
    m.Dispose();
    k++;
}
WriteLine(k);

static int Close(Lease l)
{
    int id = l.Id;
    l.Dispose();
    return id;
}

static Option<Lease> Open(int i)
{
    if (i > 4) return None;
    return Some(new Lease(i));
}

public sealed class Lease(int id) : IDisposable
{
    public int Id = id;
    public void Dispose() => WriteLine(Id);
}
