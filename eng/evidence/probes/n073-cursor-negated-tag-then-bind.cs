int k = 6;
Option<Box> o = Some(new Box(9));
WriteLine(o.AsMut() switch { not Some<Box> when k > 5 => 1, Some<Box>(var c) => c.V + 1, _ => 0 });
public sealed class Box(int v) { public int V = v; }
