int K = 100;
var a = new A();
WriteLine(a.V + K);
WriteLine(a.M());
struct A(int v = A.D) { public const int D = 5; private const int K = 7; public int V = v; public int M(int k = K) => k + V; }
