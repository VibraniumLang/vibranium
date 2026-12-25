var h = new H(new Pt());
WriteLine(h.V);
public struct H(Pt p) { public int V = p.X; }
struct Pt { public int X; }
