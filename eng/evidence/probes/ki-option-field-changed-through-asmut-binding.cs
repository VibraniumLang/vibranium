Option<Outer> o = Some(new Outer(Some(new Node(1))));
Option<Node> x = Some(new Node(2));
if (o.AsMut() is Some<Outer>(var b)) { _ = b.Child.AsMut().Replace(x); WriteLine(b.Child.IsSome); }
public sealed class Node(int v) { public int V = v; }
public sealed class Outer(Option<Node> child) { public Option<Node> Child = child; }
