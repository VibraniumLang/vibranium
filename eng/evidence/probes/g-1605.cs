WriteLine(1);
struct P { public int X; public void F() { G(ref this); } static void G(ref P p) { } }
