Vec<int> v = [10, 20, 30];
v[Idx(1)] = Val(5);
WriteLine(v[1]);
Span<int> s = v.AsSpan();
s[Idx(2)] = Val(6);
WriteLine(s[2]);
v[Idx(3)] = Val(7);
WriteLine(99);

static int Idx(int i)
{
    WriteLine("idx");
    return i;
}
static int Val(int x)
{
    WriteLine("val");
    return x;
}
