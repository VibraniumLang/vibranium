var opt = new StrMap<Option<long>>(1);
opt.Set("some", Some(-7L));
opt.Set("none", None);
WriteLine(opt.Get("some").Unwrap().Unwrap());
WriteLine(opt.Get("none").Unwrap().IsSome);
WriteLine(opt.Get("missing").IsSome);
var prev = opt.Set("some", Some(long.MinValue));
WriteLine(prev.Unwrap().Unwrap());
WriteLine(opt.Get("some").Unwrap().Unwrap());
var pairs = new StrMap<Pair>(0);
for (int i = 0; i < 300; i++)
{
    var k = new StringBuf(4);
    k.Append(i);
    pairs.Set(k.AsUtf8(), new Pair((byte)i, -i * 1000000000L));
}
WriteLine(pairs.Get("299").Unwrap().A);
WriteLine(pairs.Get("299").Unwrap().B);
WriteLine(pairs.Get("0").Unwrap().B);
var bools = new StrMap<bool>(0);
bools.Set("t", true);
bools.Set("f", false);
WriteLine(bools.Get("t").Unwrap());
WriteLine(bools.Get("f").Unwrap());
WriteLine(bools.Remove("t").Unwrap());
WriteLine(bools.Get("t").IsSome);

public readonly struct Pair(byte a, long b)
{
    public readonly byte A = a;
    public readonly long B = b;
}
