var b = new Bag([1, 2, 3]);
ref Vec<int> r = ref b.Get();
r.Add(4);
WriteLine(b.Items.Count);

public struct Bag(Vec<int> items)
{
    public Vec<int> Items = items;
    public ref Vec<int> Get() => ref Items;
}
