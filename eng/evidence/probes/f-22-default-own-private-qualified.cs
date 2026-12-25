WriteLine(A.F());
WriteLine(A.G());
static class A { private const int K = 7; private const string S = "s"; public static int F(int x = A.K) => x; public static string G(string s = S) => s; }
