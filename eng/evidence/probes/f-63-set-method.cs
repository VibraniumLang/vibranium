var v = new P();
v.X = 3;
struct P { int _x; [Mut] public void set_X(int a) { _x = a; } }
