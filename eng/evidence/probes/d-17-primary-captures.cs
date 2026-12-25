var c = new Counter(5);
WriteLine(c.Next()); WriteLine(c.Next());
var s = new Scale(3);
WriteLine(s.Apply(7));
Vec<int> items = [1, 2, 3];
var h = new Holder(items);
WriteLine(h.Sum());
h.Put(4);
WriteLine(h.Sum());
class Counter(int start)
{
    public int Seen = 0;
    public int Next() => start + 1;
}
readonly struct Scale(int factor) { public int Apply(int x) => x * factor; }
class Holder(Vec<int> items)
{
    public int Sum() { int t = 0; foreach (var x in items) t += x; return t; }
    [Mut] public void Put(int x) => items.Add(x);
}
