Vec<Counter> v = [new Counter(1), new Counter(2)];
foreach (var x in v)
{
    x.Inc();
    WriteLine(x.N);
}
WriteLine(v[0].N);
WriteLine(v[1].N);

public struct Counter(int n)
{
    public int N = n;
    public void Inc() => N += 10;
}
