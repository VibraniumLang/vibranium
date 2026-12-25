Option<long> ol = Some(L(-5));
Option<byte> ob = Some((byte)250);
Option<Option<int>> nested = Some<Option<int>>(Some(7));
Option<Option<int>> nestedNone = Some<Option<int>>(None);
Result<byte, long> rb = Err(L(long.MinValue));
Result<Pair, int> rp = Ok(new Pair(1, L(2)));
Result<int, Pair> re = Err(new Pair(3, L(4)));
WriteLine(ol.Unwrap());
WriteLine(ob.Unwrap());
WriteLine(nested.Unwrap().Unwrap());
WriteLine(nestedNone.IsSome);
WriteLine(nestedNone.Unwrap().IsSome);
WriteLine(rb.IsOk);
WriteLine(rb.UnwrapOr(9));
if (rb.IsErr(out _, out var err)) WriteLine(err.Error);
WriteLine(rp.Unwrap().B);
WriteLine(re.UnwrapOr(11));
switch (re)
{
    case Ok<int>(var v): WriteLine(v); break;
    case Err<Pair>(var p): WriteLine(p.A * 10 + p.B); break;
}
Option<bool> obool = Some(false);
WriteLine(obool.IsSome);
WriteLine(obool.Unwrap());
Option<double> od = None;
WriteLine((long)od.UnwrapOr(2.5));
Option<int> taken = Some(3);
var t1 = taken.Take();
WriteLine(t1.Unwrap() * 10 + (taken.IsSome ? 1 : 0));

static long L(long v) => v;

public readonly struct Pair(byte a, long b)
{
    public readonly byte A = a;
    public readonly long B = b;
}
