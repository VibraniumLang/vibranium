// A binary search tree with owned children, as a C# user would first write it.
Option<Tree> root = None;
foreach (var k in (ReadOnlySpan<int>)[5, 2, 8, 1, 9, 3]) Insert(ref root, k);
Print(in root); WriteLine();
WriteLine(Depth(in root)); WriteLine(Has(in root, 9)); WriteLine(Has(in root, 7));
static void Insert(ref Option<Tree> at, int key)
{
    if (at.AsMut() is Some<Tree>(var t))
    {
        if (key < t.Key) Insert(ref t.Left, key); else Insert(ref t.Right, key);
        return;
    }
    at = Some(new Tree(key));
}
static void Print(in Option<Tree> at)
{
    if (at is not Some<Tree>(var t)) return;
    Print(in t.Left); Write(t.Key); Write(" "); Print(in t.Right);
}
static int Depth(in Option<Tree> at)
{
    if (at is Some<Tree>(var t)) { int l = Depth(in t.Left), r = Depth(in t.Right); return 1 + (l > r ? l : r); }
    return 0;
}
static bool Has(in Option<Tree> at, int key) => at switch
{
    Some<Tree>(var t) when t.Key == key => true,
    Some<Tree>(var t) => key < t.Key ? Has(in t.Left, key) : Has(in t.Right, key),
    NoneType => false,
};
class Tree(int key)
{
    public int Key = key;
    public Option<Tree> Left = None;
    public Option<Tree> Right = None;
}
