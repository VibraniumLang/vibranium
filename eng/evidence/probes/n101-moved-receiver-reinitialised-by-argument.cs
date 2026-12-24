Option<Box> o = Some(new Box(8));
WriteLine(o.UnwrapOr(Re(out o)).V);
static Box Re(out Option<Box> r) { r = Some(new Box(5)); return new Box(0); }
public sealed class Box(int v) { public int V = v; }
