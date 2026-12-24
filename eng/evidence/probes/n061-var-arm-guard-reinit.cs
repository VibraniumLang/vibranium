Option<Box> b = Some(new Box(3));
WriteLine(b switch { var x when Reinit(out b) => x.AsRef() is Some<Box>(var n) ? n.V : 0, _ => -1 });
static bool Reinit(out Option<Box> o) { o = Some(new Box(42)); return true; }
public sealed class Box(int v) { public int V = v; }
