if (Peek(MakeHolder(7)) is not Some<Node>(var n)) return;
Vec<int> noise = [77, 78, 79, 80];
WriteLine(n.V);
WriteLine(noise.Count);

static OptionRef<Node> Peek(in Holder h) => h.N.AsRef();
static Holder MakeHolder(int v) => new Holder(Some(new Node(v)));

public struct Holder(Option<Node> n) { public Option<Node> N = n; }
public sealed class Node(int v) { public int V = v; }
