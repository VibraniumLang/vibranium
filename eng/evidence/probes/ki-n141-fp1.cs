int z = 0;
Vec<int> a0 = [10, 20];
Vec<int> b0 = [30];
H h = new H(a0, b0);
ref readonly int ro = ref z;
ref H r2 = ref ChooseH(ref h, in ro);
bool f = true;
r2.B = f ? Mk((ro = ref h.A[0]) + 1) : Mk(0);
WriteLine(ro);
WriteLine(h.B[0]);
[return: LifetimeOf("s", "r")]
static ref H ChooseH(ref H s, in int r) => ref s;
static Vec<int> Mk(int x) { Vec<int> t = [x, x]; return t; }
public struct H(Vec<int> a, Vec<int> b) { public Vec<int> A = a; public Vec<int> B = b; }
