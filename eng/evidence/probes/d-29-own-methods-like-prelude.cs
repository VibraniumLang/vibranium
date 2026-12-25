// The same names as methods of a class, called without a qualifier.
var r = new Robot(1);
r.Move(5); r.Walk();
WriteLine(r.X);
WriteLine(r.Ok());
class Robot(int x)
{
    public int X = x;
    [Mut] public void Move(int d) => X += d;
    [Mut] public void Walk() { Move(10); Write(X); }
    public void Write(int n) => Prelude.WriteLine(n * 1000);
    public bool Ok() => X > 0 && None() == 0;
    private int None() => 0;
}
