Vec<bool> flags = [true, false, true];
flags.Push(false);
flags.Push(true);
int n = 0;
foreach (var f in flags) if (f) n++;
WriteLine(n);
WriteLine(flags[4]);
Vec<Pair> pairs = [new Pair(1, 2), new Pair(3, 4)];
pairs.Push(new Pair(250, long.MinValue));
WriteLine(pairs[2].A);
WriteLine(pairs[2].B);
WriteLine(pairs[1].B);
Vec<char> cs = ['x', '\uFFFF'];
WriteLine((int)cs[1]);
Vec<double> ds = [0.5, 1.5];
ds.Resize(5, 2.25);
WriteLine((long)(ds[4] * 4));
ReadOnlySpan<bool> rb = [false, true];
WriteLine(rb[1]);
Vec<sbyte> sb = [-1, -128];
WriteLine(sb[0] + sb[1]);
Option<Pair> op = Some(pairs[0]);
WriteLine(op.Unwrap().B);

public readonly struct Pair(byte a, long b)
{
    public readonly byte A = a;
    public readonly long B = b;
}
