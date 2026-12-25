var p0 = new Pair(None, 0);
var p = new Pair(Some(new Box(new Pair(None, 2))), 1);
ref readonly Pair ro = ref p0;
ref Pair r2 = ref ChooseP(ref p, in ro);
r2.V = (r2.X.AsRef() is Some<Box>(var bx) && (ro = ref bx.P).V == 2) ? 5 : 6;
WriteLine(ro.V);
WriteLine(p.V);
[return: LifetimeOf("s", "r")]
static ref Pair ChooseP(ref Pair s, in Pair r) => ref s;
public struct Pair(Option<Box> x, int v) { public Option<Box> X = x; public int V = v; }
public sealed class Box(Pair p) { public Pair P = p; }
