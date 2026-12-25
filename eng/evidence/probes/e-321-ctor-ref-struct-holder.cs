var h = new H();
WriteLine(h.S[0]);
ref struct H
{
    public Vec<int> Items = [1, 2];
    public ReadOnlySpan<int> S;
    public H() { S = Items.AsReadOnlySpan(); }
}
