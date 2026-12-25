var b = new Bag();
int y = 2;
WriteLine(b[^1].Sel(y));
public struct Item { public readonly int Sel(int x) => x + 1; }
public sealed class Bag { public int Length => 3; public Item this[int i] => new Item(); }
