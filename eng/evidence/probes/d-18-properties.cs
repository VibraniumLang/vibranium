var t = new Thermo(20);
t.Celsius = 25;
WriteLine(t.Fahrenheit);
t.Celsius += 5;
WriteLine(t.Celsius);
t[2] = 9;
WriteLine(t[2]);
var p = new Pt(1, 2);
p.X = 10; p.X++;
WriteLine(p.X + p.Y);
p += 5;
WriteLine(p.X);
class Thermo(int c)
{
    private int _c = c;
    private Vec<int> _log = [0, 0, 0];
    public int Celsius { get => _c; [Mut] set => _c = value; }
    public int Fahrenheit => _c * 9 / 5 + 32;
    [Mut] public int this[int i] { get => _log[i]; set => _log[i] = value; }
}
struct Pt(int x, int y)
{
    private int _x = x;
    public readonly int Y = y;
    public int X { readonly get => _x; set => _x = value; }
    public void operator +=(int d) => _x += d;
}
