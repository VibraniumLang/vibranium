var h = new H();
WriteLine(h.P.X);
public struct H { public Pt P => new Pt(); }
struct Pt { public int X; }
