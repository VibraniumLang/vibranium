int K = 3;
WriteLine(A.F() + K);
static class A { private const int K = 7; public static int F(int x = K) => x; }
