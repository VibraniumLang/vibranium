var v = new Vec<int>();
WriteLine(v.Capacity);
for (int i = 0; i < 9; i++)
{
    v.Push(i);
    Write(v.Capacity);
    Write(" ");
}
WriteLine();
Vec<int> lit = [1, 2, 3];
WriteLine(lit.Capacity);
lit.Push(4);
WriteLine(lit.Capacity);
var r = new Vec<long>(3);
r.Push(1);
r.Reserve(10);
WriteLine(r.Capacity);
r.Reserve(2);
WriteLine(r.Capacity);
r.Extend([5, 6, 7]);
WriteLine(r.Count);
WriteLine(r.Capacity);
r.Resize(30, 9);
WriteLine(r.Capacity);
WriteLine(r[29]);
r.Truncate(1);
WriteLine(r.Capacity);
r.Clear();
WriteLine(r.Count);
var p = r.Pop();
WriteLine(p.IsSome);
Vec<byte> empty = [];
WriteLine(empty.Capacity);
var z = new Vec<int>(0);
z.Push(1);
WriteLine(z.Capacity);
