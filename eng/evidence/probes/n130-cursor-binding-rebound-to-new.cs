Option<Box> o = Some(new Box(1));
var m = o.AsMut();
if (m is Some<Box>(var b))
{
    b = new Box(7);
    WriteLine(b.V);
}
WriteLine(o is Some<Box>(var z) ? z.V : -1);
public sealed class Box(int v) { public int V = v; }
