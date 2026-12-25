using var r = new R(1);
WriteLine(r.Id);
Option<int> none = None;
Write(7);
WriteLine(none.Expect("gone: \u00e9\U0001F600"));
WriteLine(2);

public sealed class R(int id) : IDisposable
{
    public readonly int Id = id;
    public void Dispose() => WriteLine(-Id);
}
