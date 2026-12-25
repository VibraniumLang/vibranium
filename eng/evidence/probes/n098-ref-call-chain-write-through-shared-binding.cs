Option<Node> o = Some(new Node(1));
if (o is Some<Node>(var n)) { At(ref At(ref n.V)) = 5; }
WriteLine(o.Unwrap().V);
static ref int At(ref int x) => ref x;
public sealed class Node(int v) { public int V = v; }
