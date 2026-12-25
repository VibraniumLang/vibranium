var h = new H(Some(new Box(1)));
WriteLine(h.O.UnwrapOr(Clear(ref h)).V);
static Box Clear(ref H h) { h.O = None; return new Box(2); }
public struct H(Option<Box> o) { public Option<Box> O = o; }
public sealed class Box(int v) { public int V = v; }
