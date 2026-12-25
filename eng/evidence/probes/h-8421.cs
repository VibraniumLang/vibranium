WriteLine(new P().G());
struct P { public int X; public int G() { return F(); static int F() => X; } }
