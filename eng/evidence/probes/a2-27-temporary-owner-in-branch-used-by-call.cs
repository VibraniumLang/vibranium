int t = 0;
for (int i = 1; i < 6; i++)
{
    t += Sum(i > 2 ? MakeVec(i).AsReadOnlySpan() : MakeVec(i + 10).AsReadOnlySpan());
    t += Sum(i switch { 1 => MakeVec(100).AsReadOnlySpan(), 2 => MakeVec(200).AsReadOnlySpan(), _ => default });
}
WriteLine(t);

static int Sum(ReadOnlySpan<int> s)
{
    Vec<int> noise = [1000, 1001, 1002];
    int t = noise.Count - 3;
    foreach (var x in s) t += x;
    return t;
}

static Vec<int> MakeVec(int a) { Vec<int> v = [a, a + 1, a + 2]; return v; }
