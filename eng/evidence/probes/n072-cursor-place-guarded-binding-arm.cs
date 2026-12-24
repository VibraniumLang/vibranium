Option<Box> o = Some(new Box(4));
var m = o.AsMut();
WriteLine(m switch { Some<Box>(var b) when b.V > 0 => b.V, _ => 0 });
public sealed class Box(int v) { public int V = v; }
