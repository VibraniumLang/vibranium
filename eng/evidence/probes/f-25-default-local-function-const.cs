const int K = 7;
WriteLine(F());
WriteLine(B.Run());
static int F(int x = K) => x;
static class B { private const int K = 1; public static int Run() => K; }
