Option<Box> o = Some(new Box(4));
WriteLine(o.AsMut() switch { var c when Clear(ref o) => 1, _ => 2 });
static bool Clear(ref Option<Box> r) { r = None; return false; }
public sealed class Box(int v) { public int V = v; }
