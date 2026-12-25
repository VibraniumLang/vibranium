WriteLine(B.Run());
static class A { private const int K = 7; public static int F(int x = K) => x; }
static class B { private const int K = 1; public static int Run() => A.F() * 10 + K; }
