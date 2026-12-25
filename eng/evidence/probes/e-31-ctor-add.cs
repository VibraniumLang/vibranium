var p = new P();
WriteLine(p.Items[0] * 100 + p.Items[1] + p.N);
sealed class P
{
    public int N = 1;
    public Vec<int> Items = [1, 2];
    public P() { Items.Add(3); }
}
