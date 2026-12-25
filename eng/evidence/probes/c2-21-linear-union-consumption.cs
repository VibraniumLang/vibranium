for (int k = 0; k < 3; k++)
{
    switch (OpenOpt(k))
    {
        case Some<R>(var r):
        {
            using var g = r;
            WriteLine(g.Id);
            break;
        }
        case NoneType:
            WriteLine(0);
            break;
    }
}
WriteLine(UseResult(true));
WriteLine(UseResult(false));
var handed = Forward(OpenRes(true));
WriteLine(handed);

static Option<R> OpenOpt(int k) => k == 1 ? None : Some(new R(10 + k));
static Result<R, int> OpenRes(bool ok) => ok ? Ok(new R(50)) : Err(-3);
static int UseResult(bool ok)
{
    if (OpenRes(ok).IsErr(out var res, out var err)) return err.Error;
    using var held = res;
    return held.Id;
}
static int Forward(Result<R, int> r)
{
    switch (Move(r))
    {
        case Ok<R>(var x):
        {
            using var y = x;
            return y.Id + 1;
        }
        case Err<int>(var e):
            return e;
    }
    return -100;
}

public sealed class R(int id) : IDisposable
{
    public readonly int Id = id;
    public void Dispose() => WriteLine(-Id);
}
