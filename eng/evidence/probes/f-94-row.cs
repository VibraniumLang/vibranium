var v = new P();
WriteLine(v.get_Y());
v.Bump();
WriteLine(v.X);
struct P
{
    int _x;
    public int X { get => _x; [Mut] private set => _x = value; }
    [Mut] public void Bump() { X = 3; }
    public int get_Y() => 2;
}
