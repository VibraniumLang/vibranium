var s = new Shape(new Point(3));
WriteLine(s.Left());
public readonly struct Point(int x) { public readonly int X = x; }
public sealed class Shape(Point Point)
{
    readonly Point at = Point;
    public Point Point => at;
    public int Left() => Point.X;
}
