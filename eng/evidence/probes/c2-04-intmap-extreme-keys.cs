var m = new IntMap<long>(2);
m.Set(long.MinValue, 1);
m.Set(-1, 2);
m.Set(0, 3);
m.Set(long.MaxValue, 4);
for (long k = 1; k <= 2000; k++)
{
    m.Set(k << 32, k);
    m.Set(-(k << 32), -k);
}
WriteLine(m.Count);
WriteLine(m.Get(long.MinValue).UnwrapOr(-9));
WriteLine(m.Get(-1).UnwrapOr(-9));
WriteLine(m.Get(0).UnwrapOr(-9));
WriteLine(m.Get(long.MaxValue).UnwrapOr(-9));
WriteLine(m.Get(1000L << 32).UnwrapOr(-9));
WriteLine(m.Get(-(1999L << 32)).UnwrapOr(-9));
WriteLine(m.Get(1).IsSome);
for (long k = 1; k <= 2000; k += 2) m.Remove(k << 32);
WriteLine(m.Count);
WriteLine(m.Get(3L << 32).IsSome);
WriteLine(m.Get(4L << 32).UnwrapOr(-9));
for (long k = 1; k <= 2000; k += 2) m.Set(k << 32, k * 10);
WriteLine(m.Count);
WriteLine(m.Get(1999L << 32).UnwrapOr(-9));
long sum = 0;
for (int e = 0; e < m.EntryCount; e++)
{
    if (m.IsLive(e)) sum += m.ValueAt(e) ^ (m.KeyAt(e) >>> 7);
}
WriteLine(sum);
var flags = new IntMap<bool>(0);
flags.Set(5, true);
flags.Set(6, false);
WriteLine(flags.Get(5).Unwrap());
WriteLine(flags.Get(6).Unwrap());
WriteLine(flags.Get(7).IsSome);
var pairs = new IntMap<Pair>(1);
pairs.Set(-3, new Pair(200, long.MinValue));
WriteLine(pairs.Get(-3).Unwrap().A);
WriteLine(pairs.Get(-3).Unwrap().B);

public readonly struct Pair(byte a, long b)
{
    public readonly byte A = a;
    public readonly long B = b;
}
