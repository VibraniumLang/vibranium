Option<Box> o = Some(new Box(3));
if (o.AsMut() is Some<Box>(var b)) { b = new Box(7); WriteLine(b.V); }
WriteLine(o.Unwrap().V);
public sealed class Box(int v) { public int V = v; }
